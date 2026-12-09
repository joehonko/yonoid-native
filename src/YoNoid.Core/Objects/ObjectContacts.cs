using YoNoid.Core.Content;
using YoNoid.Core.Player;

namespace YoNoid.Core.Objects;

/// <summary>
/// Bank 1 entry 2, run after the player's update: the level timer, then the contacts between the player and the
/// objects (standing on them, being pushed or hurt, picking items up) and between the yo-yo and the enemies.
/// </summary>
public sealed partial class ObjectSystem
{
    // $0008-$000B / $000F: the contact box of the player or the yo-yo (right, left, bottom / top, ...).
    private byte _boxRight, _boxLeft, _boxTop, _feet;

    /// <summary>
    /// The timer and the contacts. <paramref name="contactsOverride"/> replaces the contact checks (replay tests feed
    /// recorded events through it while parts are unported).
    /// </summary>
    public void ContactsAndTimer(Action? contactsOverride = null)
    {
        LastBoxes.Checked = LastBoxes.YoyoChecked = false;
        if ((_player.Flags & PlayerFlags.HitKnockback) != 0)
        {
            if ((_player.Flags & PlayerFlags.TimedOut) != 0) BlinkTimeOut();
            return;
        }
        if (_level.Mode != GameMode.Ending && (_player.PowerUps & (Powers.Flash | Powers.Tremor | Powers.Helper | Powers.Fast)) == 0 && TimerTicks()) return;
        _player.RiddenSlot = 0;
        if (contactsOverride != null)
        {
            contactsOverride();
            return;
        }
        BuildBoxes();
        PlayerContacts();   // may stop early; the yo-yo check runs either way
        YoyoContacts();
    }

    /// <summary>After running out of time, the timer's digits blink (two 8-byte rows of the ROM, swapped every 8 frames).</summary>
    private void BlinkTimeOut()
    {
        var row = (_level.FrameCounter & 8) != 0 ? _content.Objects.TimerBlinkA : _content.Objects.TimerBlinkB;
        for (int i = 0; i < 8; i++) World.TimerTiles[1 + i] = row[i];
        World.StatusRequests |= 0x20;
    }

    /// <summary>
    /// The level timer: one second every 64 frames, three digits drawn with two tiles each ($30-$39 top, $40-$49
    /// bottom). At 0 the player is hurt with the time-out bit set (the contact checks are skipped that frame). When
    /// the first two digits are 0 a warning sound plays. Returns true when time ran out. The timer rule (N13, decision
    /// 0012) can halve its speed (a second every 128 frames, on the same counter) or stop it.
    /// </summary>
    private bool TimerTicks()
    {
        byte every = Rules.Timer switch { Game.TimerRule.Slow => 0x7F, _ => 0x3F };
        if ((--World.TimerTick & every) != 0 || Rules.Timer == Game.TimerRule.Off) return false;
        var t = World.TimerTiles;
        for (int digit = 2; ; digit--)
        {
            if (t[1 + digit] != 0x30)
            {
                t[1 + digit]--;
                t[5 + digit]--;
                break;
            }
            if (digit == 0)
            {
                _player.Flags |= PlayerFlags.TimedOut;
                HurtPlayer?.Invoke();
                return true;
            }
            t[1 + digit] = 0x39;
            t[5 + digit] = 0x49;
        }
        if (t[2] + t[1] == 0x60)
        {
            Sound(0x00);
            Sound(0x11);
        }
        World.StatusRequests |= 0x20;
        return false;
    }

    /// <summary>Contact boxes of the visible, not harmless enemies and items; then the player's box.</summary>
    private void BuildBoxes()
    {
        for (int s = FirstEnemySlot; s < 16; s++)
        {
            if ((O[s].Attributes & 0x20) != 0 || !O[s].IsInsideScreen)
            {
                O[s].BoxRight = 0;
                continue;
            }
            byte kind = O[s].Kind;
            int half = KindOf(kind).HalfWidth, x = O[s].X;
            O[s].BoxLeft = x - half < 0 ? (byte)1 : (byte)(x - half);
            int top = O[s].Y - KindOf(kind).Height;
            O[s].BoxTop = top < 0 ? (byte)0 : (byte)top;
            int right = x + half;
            O[s].BoxRight = right >= 0x100 || right == 0 ? (byte)0xFF : (byte)right;   // (a sum of 0 also counts as the screen edge)
        }
        _boxLeft = (byte)(_player.ScreenX - 0x0B);
        _boxRight = (byte)(_boxLeft + 0x16);
        if ((_player.ObjectFlags & 0x80) != 0)
        {
            _boxTop = 0;
            _feet = 1;
        }
        else
        {
            _feet = _player.ScreenY;
            _boxTop = _player.ScreenY < 0x1D ? (byte)0 : (byte)(_player.ScreenY - 0x1D);
        }
        RecordBoxes();
    }

    /// <summary>The boxes the last contact check used (presentation only, see <see cref="ContactBoxes"/>).</summary>
    public ContactBoxes LastBoxes { get; } = new();

    private void RecordBoxes()
    {
        var b = LastBoxes;
        b.Checked = true;
        b.Serial++;
        (b.PlayerLeft, b.PlayerRight, b.PlayerTop, b.PlayerBottom) = (_boxLeft, _boxRight, _boxTop, _feet);
        for (int s = 0; s < 16; s++)
        {
            b.Has[s] = s >= FirstEnemySlot && O[s].BoxRight != 0;
            if (!b.Has[s]) continue;
            (b.Left[s], b.Right[s], b.Top[s], b.Bottom[s]) = (O[s].BoxLeft, O[s].BoxRight, O[s].BoxTop, O[s].Y);
        }
    }

    private bool Touches(int s, byte right, byte left, byte top, byte bottom)
    {
        byte r = O[s].BoxRight;
        return r != 0 && r >= left && right >= O[s].BoxLeft && O[s].Y >= top && O[s].BoxTop < bottom;
    }

    /// <summary>The player against each enemy and item; the original stops at the first hurt, defeat or pick-up.</summary>
    private void PlayerContacts()
    {
        for (int s = FirstEnemySlot; s < 16; s++)
        {
            if (!Touches(s, _boxRight, _boxLeft, _boxTop, _feet)) continue;
            if (O[s].Script == 0xFF)
            {
                // Touching a path emitter that waits for contact starts it.
                if ((O[s].Heading & 0x80) != 0 && O[s].Speed == 1)
                {
                    O[s].Heading &= 0x7F;
                    O[s].Accumulator = 0;
                }
                continue;
            }
            byte kind = O[s].Kind;
            if (_player.Speed >= 0x54 || (_player.PowerUps & Powers.Fast) != 0)
            {
                // Powered up: running into an enemy defeats it.
                if ((KindOf(kind).Properties & 0x20) == 0)
                {
                    Defeat(s, withScore: true);
                    return;
                }
                if ((KindOf(kind).Rules & KindRules.StoodOnWhenPowered) == 0 && O[s].Toughness != 0)
                {
                    if (O[s].Toughness >= 0xE0) PickUp(s);
                    return;
                }
                StandOn(s);
                continue;
            }
            if (StandOn(s)) return;
            byte t = O[s].Toughness;
            if (t == 0 || (t < 0x80 && t >= 0x70))
            {
                // Harmless: hurts only when the player is squeezed against the left edge.
                if (_player.ScreenX != 0x0C) continue;
            }
            else if (t >= 0xE0)
            {
                PickUp(s);
                return;
            }
            if ((KindOf(kind).Rules & KindRules.NeverHurts) != 0) continue;
            if (_player.BlinkTimer != 0) continue;
            bool stompable = (World.ItemFlags & 0x80) != 0 ? _player.IsInAir : (World.ItemFlags & 0x40) != 0;
            if (stompable && (byte)(O[s].BoxTop + 6) >= _player.ScreenY)
            {
                Defeat(s, withScore: true);
                return;
            }
            HurtBy(s);
            return;
        }
        return;
    }

    /// <summary>
    /// Standing on an object: when the feet are within 8 px below its top, not rising, and over its top. The player is
    /// put on it and his feet probes report solid ground. Otherwise the side push. Returns true where the original ends
    /// the contact checks (a crush).
    /// </summary>
    private bool StandOn(int s)
    {
        byte kind = O[s].Kind;
        if ((KindOf(kind).Rules & KindRules.NotStandable) != 0) return false;
        if ((O[s].Toughness & 0x80) != 0 || (_player.ObjectFlags & 0x80) != 0) return false;
        byte depth = (byte)(_feet - O[s].BoxTop);
        if (depth < 9 && _player.Jumping == 0)
        {
            int half = KindOf(kind).TopHalfWidth;
            int left = Math.Max(0, O[s].X - half), right = Math.Min(0xFF, O[s].X + half);
            int reachRight = Math.Min(0xFF, _player.ScreenX + _content.Objects.StandReachRight);
            int reachLeft = Math.Max(0, _player.ScreenX - _content.Objects.StandReachLeft);
            if (reachRight >= left && reachLeft < right)
            {
                _player.ScreenY = (byte)(_feet - (byte)(depth - 2));
                _probes.Results[1] = _probes.Results[2] = (byte)(_level.SolidBefore - 1);
                _player.AirCounter = 0;
                _probes.Cancel(1);
                _probes.Cancel(2);
                _player.RiddenSlot = (byte)s;
                return false;
            }
        }
        return SidePush(s, kind);
    }

    /// <summary>
    /// Bumping into an object's side pushes the player 2 px back and stops the walk. A deeper overlap against kind
    /// $61 with a wall behind crushes him. Returns true for a crush.
    /// </summary>
    private bool SidePush(int s, byte kind)
    {
        if ((KindOf(kind).Properties & 0x40) != 0) return false;
        int gap;
        if (O[s].X >= _player.ScreenX)
        {
            gap = (byte)(_boxRight - O[s].BoxLeft);
            if (gap < 8)
            {
                _player.Speed = 0;
                _player.ScreenX -= 2;
                return false;
            }
        }
        else
        {
            gap = (byte)(O[s].BoxRight - _boxLeft);
            if (gap < 8)
            {
                _player.Speed = 0;
                _player.ScreenX += 2;
                return false;
            }
        }
        if ((KindOf(kind).Rules & KindRules.NoCrushPush) != 0) return false;
        if ((byte)(_player.ScreenY - 0x14) < O[s].Y) return false;
        for (int foot = 1; foot <= 2; foot++)
        {
            byte tile = _probes.Results[foot];
            if (tile < _level.SolidFrom || tile >= _level.SolidBefore) continue;
            if (_player.BlinkTimer != 0 || (KindOf(kind).Rules & KindRules.Crusher) == 0 || O[s].ScriptPos >= 5 || _player.IsInAir) return false;
            if ((_level.CameraMode & CameraModes.Demo) != 0)
            {
                _level.Mode = GameMode.Title;
                _level.SubMode = 0;
                return false;
            }
            Crush();
            return true;
        }
        _player.Jumping = 0;
        return false;
    }

    /// <summary>Game mode 6: the player is crushed.</summary>
    private void Crush()
    {
        if ((_level.CameraMode & CameraModes.Demo) != 0)
        {
            _level.Mode = GameMode.Title;
            _level.SubMode = 0;
            return;
        }
        _level.Mode = GameMode.KnockedDown;
        _level.SubMode = 0;
        _player.Jumping = 0;
        Sound(7);
    }

    private void HurtBy(int s)
    {
        if ((_level.CameraMode & CameraModes.Demo) != 0)
        {
            _level.Mode = GameMode.Title;
            _level.SubMode = 0;
            return;
        }
        byte kind = O[s].Kind;
        if ((KindOf(kind).Rules & KindRules.Crusher) != 0)
        {
            Crush();
            return;
        }
        if ((KindOf(kind).Rules & KindRules.GivesHalo) != 0)
        {
            _player.PowerUps = Powers.Halo;
            World.PowerTime = 0x10;
            O[s].Clear();
            Sound(0x0E);
            return;
        }
        HurtPlayer?.Invoke();
    }

    /// <summary>An enemy is defeated: it switches to its defeat script, becomes harmless, and (optionally) scores.</summary>
    private void Defeat(int s, bool withScore)
    {
        O[s].ScriptPos = 0;
        O[s].Stun = 0;
        O[s].WaitTimer = 0;
        byte kind = O[s].Kind;
        byte points = KindOf(kind).Score;
        O[s].Script = (byte)KindOf(kind).DefeatScript;
        if ((ScriptRulesOf(O[s].Script) & ScriptRules.DefeatQuietly) != 0) return;
        O[s].Attributes |= 0x20;
        if (withScore) AddScore(points);
        Sound(8);
    }

    /// <summary>The yo-yo against the enemies (slots 7-15): it bounces back (or vanishes for two kinds); the enemy loses a hit and shows a spark, or is defeated.</summary>
    private void YoyoContacts()
    {
        const int Yoyo = 2;
        if ((O[Yoyo].Attributes & 0x80) == 0 || !O[Yoyo].IsShown) return;
        int size = (_player.PowerUps & Powers.LongString) != 0 ? 1 : 0;
        int w = _content.Objects.YoyoBoxWidth[size], h = _content.Objects.YoyoBoxHeight[size];
        byte right = (byte)Math.Min(0xFF, O[Yoyo].X + w), left = (byte)Math.Max(0, O[Yoyo].X - w);
        byte bottom = (byte)Math.Min(0xFF, O[Yoyo].Y + h), top = (byte)Math.Max(0, O[Yoyo].Y - h);
        LastBoxes.YoyoChecked = true;
        (LastBoxes.YoyoLeft, LastBoxes.YoyoRight, LastBoxes.YoyoTop, LastBoxes.YoyoBottom) = (left, right, top, bottom);
        for (int s = FirstEnemySlot; s < 16; s++)
        {
            if (O[s].Script == 0xFF || (O[s].Attributes & 0x20) != 0) continue;
            byte t = O[s].Toughness;
            if (t == 0) continue;
            if ((t & 0x80) != 0 && (KindOf(O[s].Kind).Rules & KindRules.YoyoBreaks) == 0) continue;
            if (!Touches(s, right, left, top, bottom)) continue;

            if ((O[Yoyo].Attributes & 0x40) == 0) O[Yoyo].Attributes <<= 1;
            if (t is 0x6F or 0x7F) O[Yoyo].Clear();
            else if ((_player.PowerUps & Powers.LongString) == 0) O.Yoyo.State |= 0x80;

            if ((KindOf(O[s].Kind).Rules & KindRules.YoyoBreaks) != 0)
            {
                O[s].Toughness = 0;
                Defeat(s, withScore: true);
                continue;
            }
            t = O[s].Toughness;
            if (t == 0 || t is 0x6F or 0x7F || t >= 0xE0) continue;
            if ((_player.PowerUps & Powers.LongString) != 0)
            {
                Defeat(s, withScore: true);
                continue;
            }
            t = --O[s].Toughness;
            if (t == 0 || t == 0x70)
            {
                Defeat(s, withScore: true);
                continue;
            }
            Spark(s, carry: t >= 0x70);
        }
    }

    /// <summary>
    /// A hit spark above the enemy, in the first free of slots 4-6 (or the one with the lowest script byte). The
    /// height subtraction keeps the original's carry from the slot search, which can make it 1 px higher.
    /// </summary>
    private void Spark(int s, bool carry)
    {
        int n = -1;
        for (int y = 4; y < 7; y++)
            if (O[y].IsEmpty)
            {
                n = y;
                if (y > 4) carry = false;
                break;
            }
        if (n < 0)
        {
            byte low = 0x0F;
            n = 4;
            for (int y = 4; y < 7; y++)
                if (O[y].Script < low)
                {
                    low = O[y].Script;
                    n = y;
                }
            carry = true;
        }
        O[n].Show();
        O[n].Frame = _content.Common.SparkPicture;
        O[n].X = O[s].X;
        int a = O[s].Y - 0x0F - (carry ? 0 : 1);
        carry = a >= 0;
        a = (byte)a - KindOf(O[s].Kind).Height - (carry ? 0 : 1);
        O[n].Y = (byte)a;
        O[n].Entry = O[3].Entry;
        O[n].ScriptPos = 0x10;
    }

    /// <summary>
    /// Adds points: <paramref name="points"/> $FF = 1000 (digit 4), 0 = 1 at digit 5, otherwise BCD-like nibbles at
    /// digits 4 and 3. Digits are tiles $30-$39 (top) and $40-$49 (bottom). Then checks the next extra life.
    /// </summary>
    private void AddScore(byte points)
    {
        if ((_level.CameraMode & CameraModes.Demo) != 0) return;   // the demo never scores
        var t = World.StatusTiles;
        const int Top = StatusBar.ScoreTop, Bottom = StatusBar.ScoreBottom;
        int x, carry;
        if (points == 0xFF)
        {
            carry = 1;
            x = 4;
        }
        else
        {
            x = points == 0 ? 5 : 4;
            int value = points == 0 ? 1 : points;
            carry = value >> 4;
            int d = (value & 0x0F) + t[Top + x];
            if (d >= 0x3A)
            {
                d -= 10;
                carry++;
            }
            t[Top + x] = (byte)d;
            t[Bottom + x] = (byte)(d + 0x10);
            World.StatusRequests |= 0x40;
        }
        while (--x != 0)
        {
            int d = (byte)(carry + t[Top + x]);
            t[Top + x] = (byte)d;
            int b = (byte)(d + 0x10);
            t[Bottom + x] = (byte)b;
            if (b < 0x4A) break;
            t[Bottom + x] = (byte)(b - 10);
            t[Top + x] = (byte)(b - 10 - 0x10);
            carry = 1;
        }
        // An extra life when the score's thousands digit reaches the target, which then moves on by 2 (wrapping after 8).
        const int Thousands = StatusBar.ScoreThousands, Target = StatusBar.ExtraLifeTarget;
        if (t[Thousands] != t[Target]) return;
        if (t[Thousands] >= 0x38) t[Target] = 0x30;
        else t[Target] += 2;
        ExtraLife();
    }

    private void ExtraLife()
    {
        var t = World.StatusTiles;
        const int Ones = StatusBar.LivesOnes, OnesBottom = StatusBar.LivesOnesBottom;
        t[Ones]++;
        t[OnesBottom]++;
        if (t[Ones] >= 0x3A)
        {
            t[Ones] = 0x30;
            t[OnesBottom] = 0x40;
            t[Ones - 1]++;
            t[OnesBottom - 1]++;
        }
        World.StatusRequests |= 0x10;
        Sound(0x0B);
    }

    /// <summary>Items ($06B0 = $E0-$FF): the item disappears and its effect runs. Only one per frame (the original returns).</summary>
    private void PickUp(int s)
    {
        byte type = O[s].Toughness;
        O[s].Clear();
        switch (type)
        {
            case 0xFF: AddScrolls(5); break;
            case 0xFE: AddScrolls(1); break;
            case 0xFD: SelectMagic(Powers.Flash, 0x18); break;
            case 0xFC: SelectMagic(Powers.Magic40, 0x10); break;
            case 0xFB: SelectMagic(Powers.Tremor, 0x14); break;
            case 0xFA: ExtraLife(); break;
            case 0xF9: World.WorldFlags = 8; break;
            case 0xF8:
                World.ItemFlags |= 8;
                Sound(0x0A);
                break;
            case 0xF7: SelectMagic(Powers.LongString, 0x1C); break;
            case 0xF6:
                _player.PowerUps = Powers.Halo;
                World.PowerTime = 0x10;
                Sound(0x0E);
                break;
            case 0xF5:
                World.StunLength = 0;
                O[3].Clear();
                _player.Flags |= PlayerFlags.NoSpawns;
                _player.PowerUps = Powers.Fast;
                World.PowerTime = 0x0C;
                break;
            case 0xF4:
                _player.PowerUps = Powers.Helper;
                World.PowerTime = 0x80;
                break;
            case 0xF3:
                World.PowerTime = 0x14;
                World.ItemFlags |= 0x40;
                Sound(0x0A);
                break;
            case 0xF1:
                // Level end (the marker at the end of the level).
                _level.Mode = GameMode.LevelClear;
                _level.SubMode = 0xF0;
                World.WorldFlags = 0xFF;
                break;
            case 0xF0:
                _level.Mode = GameMode.LevelClear;
                _level.SubMode = 0;
                World.PowerTime = 0;
                break;
            case 0xEF:
                _level.Mode = GameMode.Contest;
                _level.SubMode = 0;
                break;
            case 0xEE:
                if ((World.ItemCounter & 0x70) == 0x70) break;
                SetItemCounter((byte)(World.ItemCounter + 0x10));
                break;
            case 0xED:
                if ((World.ItemCounter & 7) == 7) break;
                SetItemCounter((byte)(World.ItemCounter + 1));
                break;
            case 0xEC: SetItemCounter((byte)(World.ItemCounter | 0x80)); break;
            case 0xEB: SetItemCounter((byte)(World.ItemCounter | 0x08)); break;
            default:
                throw new NotSupportedException($"Item type ${type:X2} is not ported yet (not seen in level 1).");
        }
    }

    private void SetItemCounter(byte value)
    {
        World.ItemCounter = value;
        if (value != 0) Sound(0x0A);
    }

    /// <summary>Scrolls (up to 20), each raising the meter; the item's count is also added as points.</summary>
    private void AddScrolls(int count)
    {
        AddScore((byte)count);
        for (; count > 0; count--)
        {
            World.Scrolls++;
            if (World.Scrolls >= 0x15)
            {
                World.Scrolls = 0x14;
                break;
            }
            RaiseMeter(World.Scrolls);
        }
        Sound(0x0A);
    }

    /// <summary>The scroll meter: the first of its tiles still at an empty/half value ($2D/$2E) moves on by one (second row from 11 scrolls).</summary>
    private void RaiseMeter(int scrolls)
    {
        var t = World.StatusTiles;
        int row = scrolls < 0x0B ? StatusBar.MeterFirstRow : StatusBar.MeterSecondRow;
        int x = 1;
        while (t[row + x] == 0x2F) x++;
        if (t[row + x] is 0x2E or 0x2D) t[row + x]++;
        World.StatusRequests |= 0x80;
    }

    private void SelectMagic(Powers magic, byte icon)
    {
        World.Magic = magic;
        World.MagicIcon[1] = icon;
        World.MagicIcon[2] = (byte)(icon + 1);
        World.MagicIcon[4] = (byte)(icon + 2);
        World.MagicIcon[5] = (byte)(icon + 3);
        AddScore(5);
        World.StatusRequests |= 8;
        Sound(0x0A);
    }

    /// <summary>
    /// The last routine of the play frame: the highest pending status bar request is served (its bit cleared and its
    /// redraw job started); one per frame, and only when the video queue has room (the caller checks). Returns the
    /// job number, or -1.
    /// </summary>
    public int ServeStatusRequest()
    {
        byte r = World.StatusRequests;
        if (r == 0) return -1;
        int bit = 0;
        while ((r & (0x80 >> bit)) == 0) bit++;
        World.StatusRequests &= (byte)~(0x80 >> bit);
        byte job = _content.Scenes.StatusJobs[bit];
        World.StatusJobs.Add(job);
        return job;
    }

    /// <summary>
    /// Part of level 1's handler (fixed bank), run near the end of every play frame: the player's 32 px level column,
    /// and the furthest column reached (kinds with property bit 3 only appear at the furthest).
    /// </summary>
    public void TrackColumns()
    {
        int page, at;
        if ((_level.CameraMode & CameraModes.Vertical) == 0)
        {
            page = _level.Page;
            at = _player.ScreenX + _level.FineX;
            if (at > 0xFF) page++;
        }
        else
        {
            // Vertical screens: the page and the 32 px row (a sum of 240 or more also counts as the next page).
            page = _level.PageY;
            at = _player.ScreenY + _level.FineY;
            if (at > 0xFF || at >= 0xF0) page++;
        }
        World.PlayerPage = (byte)page;
        World.PlayerColumnInPage = (byte)((at & 0xFF) >> 5);
        World.CameraColumn = (byte)((page << 3) + World.PlayerColumnInPage);
    }

    /// <summary>The furthest-column update at the end of the level handler (runs even during the knockback).</summary>
    public void TrackFurthestColumn()
    {
        if ((_level.CameraMode & CameraModes.SecondEdges) == 0)
        {
            if (World.FurthestColumn == 0) World.FurthestColumn = World.CameraColumn;
            if (World.FurthestColumn < World.CameraColumn) World.FurthestColumn = World.CameraColumn;
            return;
        }
        if ((World.FurthestColumn & 0x80) != 0) World.FurthestColumn = World.CameraColumn;
        if (World.CameraColumn < World.FurthestColumn) World.FurthestColumn = World.CameraColumn;
    }
}

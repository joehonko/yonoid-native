using YoNoid.Core.Content;
using YoNoid.Core.Player;
namespace YoNoid.Core.Objects;

/// <summary>
/// The object script interpreter (bank 1). Each object runs a script from the ROM: a list of one-byte commands,
/// some followed by argument bytes. Commands run one after another in the same frame until one of them "yields";
/// the position reached is kept in the object's $0650 for the next frame. The top three bits of a command pick its
/// group; group $40 holds 32 single commands. The scripts themselves are read from the user's ROM.
/// </summary>
public sealed partial class ObjectSystem
{
    /// <summary>$000A: the command being run.</summary>
    private byte _op;

    /// <summary>Runs the object's script from its saved position; returns the new position.</summary>
    private byte RunScript(int s)
    {
        byte[] at = ScriptBytes(O[s].Script);
        byte y = O[s].ScriptPos;
        byte Arg() => at[y++];

        while (true)
        {
            _op = Arg();
            int low = _op & 0x1F;
            switch (_op & 0xE0)
            {
                case 0x00:   // travel in direction n
                    SetDirection(s, (byte)low);
                    continue;
                case 0x20:   // speed n
                    O[s].Speed = (byte)low;
                    continue;
                case 0x60:   // direction n, mirrored when the player is to the left
                    SetDirection(s, Mirrored(s, TowardPlayer(s)));
                    continue;
                case 0x80:   // direction n, mirrored when the object is in the right half of the screen
                    SetDirection(s, Mirrored(s, TowardCentre(s)));
                    continue;
                case 0xA0:
                    if (_op == 0xAF)
                    {
                        // Restart the level's sway (level 1's handler reads these).
                        _level.SwayRestart = 1;
                        _level.SwayCounter = 0;
                        return y;
                    }
                    if ((O[s].Attributes & 8) != 0) return (byte)(y - 1);   // wait until the fall ends
                    StartJump(s, (byte)low, Arg());
                    continue;
                case 0xE0:   // jump without waiting
                    StartJump(s, (byte)low, Arg());
                    continue;
                case 0xC0:   // no effect
                    continue;
            }

            // Group $40.
            switch (low)
            {
                case 0x00:   // wait while moving n pixels, then yield
                    O[s].Attributes &= 0xBF;
                    O[s].JumpOrWait = Arg();
                    return y;
                case 0x01:   // wait n frames
                    O[s].Attributes |= 0x40;
                    O[s].JumpOrWait = Arg();
                    return y;
                case 0x02:   // yield
                    return y;
                case 0x03:   // restart the script
                    return 0;
                case 0x04:
                    SetDirection(s, TowardCentre(s));
                    continue;
                case 0x05:   // turn round
                    O[s].Frame ^= 2;
                    {
                        int d = O[s].Heading + 0x0C;
                        if (d >= 0x18) d -= 0x18;
                        O[s].Heading = (byte)d;
                    }
                    continue;
                case 0x06:
                    if (O[s].Heading != 0) TurnTowardsLevel(s, O[s].Heading);
                    continue;
                case 0x07:
                    {
                        byte a = (byte)(0x18 - O[s].Heading);
                        if (a != 0x18) TurnTowardsLevel(s, a);
                    }
                    continue;
                case 0x08:   // jump by a relative offset, then yield
                    {
                        byte here = y;
                        return (byte)(at[y] + here);
                    }
                case 0x09:
                    O[s].Frame &= ~1;
                    continue;
                case 0x0A:
                    O[s].Frame |= 1;
                    continue;
                case 0x0B:   // become another kind
                    {
                        byte kind = Arg();
                        O[s].Kind = kind;
                        O[s].Toughness = KindOf(kind).Toughness;
                        O[s].AnimTimer = KindOf(kind).Animation;
                    }
                    continue;
                case 0x0C:
                    O[s].Attributes |= Arg();
                    continue;
                case 0x0D:
                    O[s].Attributes &= (byte)~Arg();
                    continue;
                case 0x0E:
                    O[s].Toughness = Arg();
                    continue;
                case 0x0F:
                    return StartPath(s, at, y);
                case 0x10:
                    y = DropObject(s, at, y);
                    continue;
                case 0x11:   // disappear
                    O[s].Clear();
                    return y;
                case 0x12:   // picture p (in the object's picture page: new content's pictures are $100 and up, decision 0007)
                    O[s].Frame = O[s].Frame & ~0xFF | Arg();
                    continue;
                case 0x13:
                    {
                        byte a = (byte)(0x18 - O[s].Heading);
                        if (a != 0x18) TurnTowardsLevel(s, a);
                    }
                    return y;
                case 0x14:
                    if (O[s].Heading != 0) TurnTowardsLevel(s, O[s].Heading);
                    return y;
                case 0x15:
                    O[s].Frame |= 2;
                    continue;
                case 0x16:
                    O[s].Frame &= ~2;
                    continue;
                case 0x17:   // start the kind's own script again
                    O[s].Script = (byte)KindOf(O[s].Kind).StartScript;
                    O[s].WaitTimer = 1;
                    O[s].JumpOrWait = 0;
                    O[s].ScriptPos = 0;
                    return 0;
                case 0x18:
                    SetDirection(s, TowardPlayer(s));
                    continue;
                case 0x19:   // show, and head diagonally up away from the player (towards him with power-up bit 0)
                    O[s].Show();
                    {
                        bool playerRight = _player.ScreenX >= AimX(s);
                        if ((_player.PowerUps & Powers.Fast) != 0) playerRight = !playerRight;
                        SetDirection(s, playerRight ? (byte)0x0A : (byte)0x0E);
                    }
                    continue;
                case 0x1A:   // give the first visible object running script m the script n
                    {
                        byte match = Arg();
                        bool found = false;
                        for (int t = FirstEnemySlot; t < 16 && !found; t++)
                            if (O[t].IsShown && O[t].Script == match)
                            {
                                O[t].Script = Arg();
                                O[t].ScriptPos = 0;
                                O[t].JumpOrWait = 0;
                                O[t].WaitTimer = 0;
                                found = true;
                            }
                        if (!found) y++;
                    }
                    continue;
                case 0x1B:   // move by dx, dy
                    O[s].X += Arg();
                    O[s].Y += Arg();
                    continue;
                case 0x1C:   // set world flags (on screen only; the argument is consumed either way)
                    if (O[s].IsShown) World.WorldFlags |= at[y];
                    y++;
                    continue;
                case 0x1D:
                    World.WorldFlags &= (byte)~Arg();
                    continue;
                case 0x1E:
                    SetDirection(s, Aim(s));
                    continue;
                case 0x1F:
                    Sound(Arg());
                    continue;
            }
        }
    }

    /// <summary>A script's bytes (rom-notes N7, "script commands").</summary>
    private byte[] ScriptBytes(int script) =>
        _content.Scripts[script]?.Bytes ?? throw new InvalidOperationException($"Script ${script:X2} is not in the content.");

    /// <summary>A path by number (path mode, $4F; the original doubles the number in a byte, so $80 and up repeat 0-$7F).</summary>
    private PathDef PathDefOf(int path) =>
        _content.Paths[path & 0x7F] ?? throw new InvalidOperationException($"Path ${path:X2} is not in the content.");

    private void SetDirection(int s, byte d)
    {
        O[s].Heading = d;
        FaceByDirection(s);
    }

    /// <summary>The command's direction n, or 24 - n when <paramref name="side"/> is not "left" (6); 24 - n = 0 means aim at the player.</summary>
    private byte Mirrored(int s, byte side)
    {
        int n = _op & 0x1F;
        if (side == 0x06) return (byte)n;
        byte d = (byte)(0x18 - n);
        return d != 0 ? d : Aim(s);
    }

    /// <summary>Right (18) when the object is left of the screen's centre, else left (6); an object waiting outside the screen heads in.</summary>
    private byte TowardCentre(int s)
    {
        // (quirk, rom-notes N6: a waiting object is aimed by its flags byte XOR $80, not by a position)
        byte f = O[s].ClassicFlags;
        int a = WideEdges ? AimX(s) : (f & 0x40) != 0 ? f ^ 0x80 : O[s].X;
        return a < 0x80 ? (byte)0x12 : (byte)0x06;
    }

    /// <summary>Right (18) when the object is left of the player, else left (6).</summary>
    private byte TowardPlayer(int s)
    {
        // (quirk, rom-notes N6: a waiting object is aimed by its flags byte XOR $80, not by a position)
        byte f = O[s].ClassicFlags;
        int a = WideEdges ? AimX(s) : (f & 0x40) != 0 ? f ^ 0x80 : O[s].X;
        return a < _player.ScreenX ? (byte)0x12 : (byte)0x06;
    }

    /// <summary>
    /// The X an object turns and aims by: its screen byte, or with wide gameplay its true screen position, which counts
    /// a waiting object beside the screen (decision 0010: the N6 quirk fixed, the user's choice).
    /// </summary>
    private int AimX(int s) => WideEdges ? O[s].ScreenX : O[s].X;

    /// <summary>
    /// One step of a turn towards level flight: directions below 13 count down, others up; 23 (or a value of 23
    /// passed in) stays. <paramref name="a"/> is the value tested, which for the mirrored commands is 24 - direction.
    /// </summary>
    private void TurnTowardsLevel(int s, byte a)
    {
        if (a == 0x17) return;
        if (a >= 0x0D) O[s].Heading++;
        else O[s].Heading--;
    }

    /// <summary>The direction (16 of the 24) that points from the object to the player's middle, from a small ROM table.</summary>
    private byte Aim(int s)
    {
        int y = 0;
        int dx = AimX(s) - _player.ScreenX;
        if (dx < 0) { dx = WideEdges ? ~dx : (byte)~(byte)dx; y += 8; }
        int dy = (byte)(O[s].Y + 8) - _player.ScreenY;
        if (dy < 0) { dy = (byte)~(byte)dy; y += 4; }
        if (dx >= dy)
        {
            do { dx >>= 1; dy >>= 1; } while (dy != 0);
            if (dx < 2) y++;
        }
        else
        {
            y += 2;
            do { dy >>= 1; dx >>= 1; } while (dx != 0);
            if (dy < 2) y++;
        }
        return _content.Objects.AimDirections[y];
    }

    /// <summary>Jump of strength n with the given start speed (bit 7 = rising); the wait counter holds the strength.</summary>
    private void StartJump(int s, byte strength, byte speed)
    {
        O[s].Attributes |= 4;
        O[s].WaitTimer = strength;
        O[s].JumpOrWait = (byte)(speed | 0x80);
    }

    /// <summary>
    /// Command $4F: become a path emitter using one of the two path slots (none free: the object disappears).
    /// Arguments: path number, delay (below $80: frames x 2; $FF: wait for contact; else a countdown), where to emit.
    /// </summary>
    private byte StartPath(int s, byte[] at, byte y)
    {
        O[s].JumpOrWait = 0;
        if (World.PathA.IsFree)
            World.PathA = PathPointer.Start(PathDefOf(at[y++]));
        else if (World.PathB.IsFree)
        {
            O[s].JumpOrWait++;
            World.PathB = PathPointer.Start(PathDefOf(at[y++]));
        }
        else
        {
            O[s].Clear();
            return y;
        }
        byte v = at[y++];
        if ((v & 0x80) == 0)
        {
            O[s].Accumulator = (byte)(v << 1);
            O[s].Speed = 0;
        }
        else if (v == 0xFF) O[s].Speed = 1;
        else
        {
            O[s].Speed = v;
            O[s].Accumulator = (byte)(v & 0x7F);
        }
        O[s].AnimTimer = at[y++];
        O[s].Script = 0xFF;
        O[s].Heading = 0x81;
        return y;
    }

    /// <summary>
    /// Command $50: creates an object at an offset from this one (dx, dy, kind; kind $FF = the drop for this kind,
    /// e.g. the item an enemy leaves). Nothing happens near the bottom of the screen, without a free slot, or when the
    /// offset would cross a screen edge. Returns the position after the three argument bytes.
    /// </summary>
    private byte DropObject(int s, byte[] at, byte y)
    {
        byte parentKind = O[s].Kind;
        var parent = KindOf(parentKind);
        if ((parent.Rules & KindRules.DropsLow) == 0 && O[s].Y >= 0xD8) return (byte)(y + 3);
        int c = FindFreeSlot();
        if (c == 0) return (byte)(y + 3);
        byte dx = at[y], dy = at[(byte)(y + 1)];
        byte kind = at[(byte)(y + 2)];
        y += 3;
        if (dx == 0x77)
            O[c].X = (byte)(_level.FrameCounter << 1);
        else
        {
            if ((parent.Rules & KindRules.MirroredDrop) != 0 && O[s].Frame >= 0x8A) dx = (byte)~dx;
            int x = O[s].X + dx;
            O[c].X = (byte)x;
            if (CrossesEdge(x, dx)) return y;
        }
        int ny = O[s].Y + dy;
        O[c].Y = (byte)ny;
        if (CrossesEdge(ny, dy)) return y;
        O[c].CopyPresence(O[s]);
        O[c].Entry = _op;
        if (kind == 0xFF)
        {
            if ((parent.Rules & KindRules.RandomDrop) != 0) kind = _content.Objects.RandomDrops[(_player.ScreenX + _level.FrameCounter + 1) & 3];
            else if (parent.DropKind is int drop) kind = (byte)drop;
        }
        O[c].Kind = kind;
        Initialise(c, kind);
        return y;
    }

    /// <summary>An 8-bit position plus a signed offset that wrapped past 0 or 255.</summary>
    private static bool CrossesEdge(int sum, byte offset) => (offset & 0x80) == 0 ? sum > 0xFF : sum <= 0xFF;
}

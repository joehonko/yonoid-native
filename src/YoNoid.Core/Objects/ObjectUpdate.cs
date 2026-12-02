using YoNoid.Core.Content;
using YoNoid.Core.Player;

namespace YoNoid.Core.Objects;

/// <summary>
/// Bank 1 entry 1: the per-frame update of the enemy and item slots (7-15). Each object runs its script (paused
/// while its wait counter is not 0), reacts to the player coming near, walks along its direction of travel (24
/// directions), falls or jumps, turns at walls, animates, and queues one collision probe (below its feet on even
/// frames, ahead of it on odd frames; read back in the next frame).
/// </summary>
public sealed partial class ObjectSystem
{
    /// <summary>$000B: the attribute byte as the ground check left it, read by the jump arc in the same frame.</summary>
    private byte _attr;

    /// <summary>$000C: the movement accumulator after this frame's speed was added.</summary>
    private byte _acc;

    public void UpdateObjects(Buttons held)
    {
        _held = held;
        if ((_player.PowerUps & (Powers.Flash | Powers.Tremor | Powers.Helper)) != 0)
        {
            if ((_player.PowerUps & (Powers.Flash | Powers.Tremor)) != 0 && World.PowerTime == 0x10) TurnEnemiesIntoPoints();
            return;
        }
        if ((_player.Flags & PlayerFlags.HitKnockback) != 0) return;

        for (int s = FirstEnemySlot; s < 16; s++)
        {
            if (O[s].IsEmpty)
            {
                O[s].Stun = 0;
                continue;
            }
            if (O[s].Stun != 0)
            {
                Stunned(s);
                continue;
            }
            if (O[s].Script == 0) continue;
            if (O[s].Script == 0xFF)
            {
                if (!FollowPath(s)) return;   // the original leaves the whole loop here
                continue;
            }
            if ((ScriptRulesOf(O[s].Script) & ScriptRules.NoReaction) == 0) ReactToPlayer(s);
            _attr = O[s].Attributes;
            Ground(s);
            if (O[s].WaitTimer == 0)
            {
                O[s].ScriptPos = RunScript(s);
                if (O[s].Script == 0xFF) continue;
            }
            Motion(s);
            FollowPartner(s);
            QueueProbe(s);
        }
    }

    /// <summary>
    /// The magic power's strike (power-up bits $A0 with 16 frames left): every object that can be hit turns into a
    /// points picture with the points script.
    /// </summary>
    private void TurnEnemiesIntoPoints()
    {
        for (int s = FirstEnemySlot; s < 16; s++)
        {
            if ((KindOf(O[s].Kind).Properties & 0x20) != 0) continue;
            if ((_player.PowerUps & Powers.Flash) == 0 && (O[s].Attributes & 0x8C) != 0) continue;
            O[s].Frame = _content.Common.PointsPicture;
            O[s].ScriptPos = 0x10;
            O[s].Script = _content.Common.MagicVictimScript;
            O[s].Speed = 0;
            O[s].Toughness = 0;
            O[s].Heading = 0;
            O[s].AnimTimer = 0xFF;
            O[s].JumpOrWait = 0xFF;
            O[s].WaitTimer = 0xFF;
            O[s].Attributes = 0xC0;
            O[s].Kind = _content.Common.MagicVictimKind;
        }
    }

    /// <summary>A stunned object (hit by the yo-yo): shakes, then blinks, and is visible again for its last 5 frames.</summary>
    private void Stunned(int s)
    {
        if (OddFrame) O[s].Stun--;
        QueueProbe(s);
        byte t = O[s].Stun;
        if (t < 6)
        {
            O[s].Drawn = true;
            return;
        }
        if (KindOf(O[s].Kind).Animation != 0xFF) O[s].Frame &= ~1;
        if (t >= 0x36)
        {
            O[s].Drawn = !O[s].Drawn;
            return;
        }
        if (t >= 0x32) O[s].Drawn = true;
        _step = 1;
        if ((t & 1) != 0) MoveRight(s);
        else MoveLeft(s);
    }

    /// <summary>
    /// Some kinds switch script when the player comes near (kind table "nearby"): when he faces the object (bit 7
    /// clear), when he is within the kind's distances (bit 7 set, bit 6 clear), or both (bits 7 and 6 set).
    /// </summary>
    private void ReactToPlayer(int s)
    {
        if (!O[s].IsVisible) return;
        byte kind = O[s].Kind;
        byte t = KindOf(kind).Nearby;
        if (t == 0) return;
        if ((t & 0x3F) == O[s].Script) return;
        if ((O[s].Attributes & 0x2C) != 0) return;
        bool react = (t & 0x80) == 0 ? PlayerFaces(s)
            : (t & 0x40) == 0 ? PlayerClose(s, kind)
            : PlayerFaces(s) && PlayerClose(s, kind);
        if (react) SwitchScript(s, (byte)(t & 0x3F));
    }

    /// <summary>The direction the player last held points at the object.</summary>
    private bool PlayerFaces(int s) => _player.ScreenX >= O[s].X ? _player.HeldDirection == Direction.Left : _player.HeldDirection == Direction.Right;

    private bool PlayerClose(int s, byte kind)
    {
        int dx = Math.Abs(_player.ScreenX - O[s].X), dy = Math.Abs(_player.ScreenY - O[s].Y);
        return dx < KindOf(kind).NearbyX && dy < KindOf(kind).NearbyY;
    }

    private void SwitchScript(int s, byte script)
    {
        O[s].Script = script;
        O[s].WaitTimer = 0;
        O[s].ScriptPos = 0;
    }

    /// <summary>
    /// A kind marked $FF (or $FE, on even frames) in the "nearby Y" table switches to the script in the "nearby X"
    /// table when it runs into something. Returns true when it did (or the slot is empty).
    /// </summary>
    private bool SwitchWhenBlocked(int s)
    {
        if (O[s].IsEmpty) return true;
        byte kind = O[s].Kind;
        byte rule = KindOf(kind).NearbyY;
        if (rule != 0xFF && (rule != 0xFE || OddFrame)) return false;
        byte script = KindOf(kind).NearbyX;
        if (script == O[s].Script || (O[s].Attributes & 0x28) != 0) return false;
        SwitchScript(s, script);
        return true;
    }

    /// <summary>
    /// The object's probe from last frame: on odd frames it was below the feet, on even frames ahead. A solid tile
    /// ahead turns the object round; solid ground below ends a fall or jump; no ground below starts a fall (nudged by
    /// half its width in its direction of travel).
    /// </summary>
    private void Ground(int s)
    {
        if ((O[s].Attributes & 2) == 0)
        {
            byte tile = _probes.Results[s];
            if (tile >= _level.SolidFrom && tile < _level.SolidBefore)
            {
                OnSolid(s);
                return;
            }
            if (!OddFrame) return;
        }
        byte a = O[s].Attributes;
        if ((a & 0x80) != 0) return;
        if ((a & 1) != 0)
        {
            TurnAround(s);
            return;
        }
        if ((a & 8) != 0) return;
        a |= 8;
        O[s].Attributes = a;
        _attr = a;
        if ((a & 4) != 0) return;
        if (!O[s].IsPlainWaitingAbove && !O[s].IsShown) return;
        _step = (byte)(KindOf(O[s].Kind).HalfWidth >> 1);
        byte d = O[s].Heading;
        if (d == 0) return;
        if (d < 0x0C) MoveLeft(s);
        else MoveRight(s);
    }

    private void OnSolid(int s)
    {
        if (SwitchWhenBlocked(s)) return;
        if (!OddFrame)
        {
            TurnAround(s);
            return;
        }
        byte a = O[s].Attributes;
        if ((a & 0x80) != 0)
        {
            TurnAround(s);
            return;
        }
        if ((a & 8) == 0) return;
        if ((a & 4) != 0) O[s].WaitTimer = 0;
        a &= 0xF3;
        O[s].Attributes = a;
        _attr = a;
    }

    private void TurnAround(int s)
    {
        O[s].Accumulator = 7;
        if (O[s].Speed == 0) return;
        int d = O[s].Heading + 0x0C;
        if (d >= 0x18) d -= 0x18;
        O[s].Heading = (byte)d;
        FaceByDirection(s);
    }

    /// <summary>Pictures from $20 up face the way the object travels (bit 1 = facing right).</summary>
    private void FaceByDirection(int s)
    {
        if (O[s].Frame < 0x20) return;
        if (O[s].Heading < 0x0D) O[s].Frame &= ~2;
        else O[s].Frame |= 2;
    }

    private void Motion(int s)
    {
        JumpArc(s);
        Animate(s);
        CountWait(s);
        if ((O[s].Attributes & 0x0C) == 8)
        {
            FallStraight(s);
            return;
        }
        if (O[s].IsPlainWaitingAbove && (O[s].Attributes & 0x80) == 0) return;
        byte v = (byte)(O[s].Accumulator + O[s].Speed);
        O[s].Accumulator = v;
        _acc = v;
        if ((v & 0x1F) < 8) return;
        _step = (byte)((v & 0x1F) >> 3);
        WaitWhileMoving(s);
        O[s].Accumulator &= 0xE7;
        MoveInDirection(s, O[s].Heading);
    }

    /// <summary>A jump (attribute bit 2): rises while bit 7 of the jump speed is set, slowed by the jump strength; then falls, up to 3 px per frame.</summary>
    private void JumpArc(int s)
    {
        if ((_attr & 4) == 0) return;
        int pull = O[s].WaitTimer >> 1;
        if ((O[s].WaitTimer & 1) != 0 && OddFrame) pull++;
        int t = O[s].JumpOrWait;
        if ((t & 0x80) != 0)
        {
            t = (t & 0x7F) - pull;
            if (t < 0)
            {
                O[s].JumpOrWait = 0;
                return;
            }
            _step = (byte)(t >> 3);
            MoveUp(s);
            O[s].JumpOrWait = (byte)(t | 0x80);
            return;
        }
        t += pull;
        if (t >= 0x18) t = 0x18;
        O[s].JumpOrWait = (byte)t;
        _step = (byte)(t >> 3);
        MoveDown(s);
    }

    /// <summary>Animation: faces the player (attribute bit 4), then flips between two pictures, or cycles four, every few frames.</summary>
    private void Animate(int s)
    {
        if ((O[s].Attributes & 0x10) != 0)
            O[s].Frame = AimX(s) >= _player.ScreenX ? O[s].Frame & ~2 : O[s].Frame | 2;
        byte t = O[s].AnimTimer;
        if (t == 0)
        {
            byte a = KindOf(O[s].Kind).Animation;
            if ((a & 0x80) == 0) O[s].Frame ^= 1;
            else if ((O[s].Frame & 3) == 3) O[s].Frame &= ~3;
            else O[s].Frame++;
            O[s].AnimTimer = (byte)(a & 0x7F);
            return;
        }
        if (t == 0xFF) return;
        if ((KindOf(O[s].Kind).Rules & KindRules.AnimatesWhileFalling) != 0 || (O[s].Attributes & 8) == 0) O[s].AnimTimer--;
    }

    /// <summary>The wait counter: reloaded from the wait length when it runs out; counts frames with attribute bit 6.</summary>
    private void CountWait(int s)
    {
        if ((O[s].Attributes & 4) != 0) return;
        if (O[s].WaitTimer == 0) O[s].WaitTimer = O[s].JumpOrWait;
        if ((O[s].Attributes & 0x40) == 0) return;
        if (O[s].WaitTimer != 0xFF) O[s].WaitTimer--;
    }

    /// <summary>Without attribute bit 6 the wait counts pixels moved instead of frames.</summary>
    private void WaitWhileMoving(int s)
    {
        if ((O[s].Attributes & 0x40) != 0 || (_attr & 4) != 0 || O[s].WaitTimer == 0xFF) return;
        int t = O[s].WaitTimer - _step;
        O[s].WaitTimer = (byte)(t < 0 ? 0 : t);
    }

    /// <summary>Falling (attribute bit 3 without bit 2): 2 px down per frame, drifting sideways when travelling straight left or right.</summary>
    private void FallStraight(int s)
    {
        _step = 2;
        MoveDown(s);
        _step = (byte)(O[s].Speed >> 3);
        if (O[s].Heading == 0x06) MoveLeft(s);
        else if (O[s].Heading == 0x12) MoveRight(s);
    }

    private enum Axis : byte { None, Down, Left, Up, Right }

    /// <summary>Second move of a direction: none, together with the first, 1 px per 6 px (sum ≥ $C0), or 1 px per 2 px (sum ≥ $40).</summary>
    private enum Minor : byte { None, Both, Slow, Half }

    /// <summary>
    /// The 24 directions of travel: the main axis moves by the step every time; the other axis is driven by an
    /// accumulator in the top bits of $06A0. Direction 19 takes its second move upwards, unlike its neighbours (as in
    /// the original's handler table).
    /// </summary>
    private static readonly (Axis Main, Axis Second, Minor How)[] Directions =
    [
        (Axis.Down, Axis.None, Minor.None), (Axis.Down, Axis.Left, Minor.Slow), (Axis.Down, Axis.Left, Minor.Half), (Axis.Down, Axis.Left, Minor.Both),
        (Axis.Left, Axis.Down, Minor.Half), (Axis.Left, Axis.Down, Minor.Slow), (Axis.Left, Axis.None, Minor.None), (Axis.Left, Axis.Up, Minor.Slow),
        (Axis.Left, Axis.Up, Minor.Half), (Axis.Up, Axis.Left, Minor.Both), (Axis.Up, Axis.Left, Minor.Half), (Axis.Up, Axis.Left, Minor.Slow),
        (Axis.Up, Axis.None, Minor.None), (Axis.Up, Axis.Right, Minor.Slow), (Axis.Up, Axis.Right, Minor.Half), (Axis.Up, Axis.Right, Minor.Both),
        (Axis.Right, Axis.Up, Minor.Half), (Axis.Right, Axis.Up, Minor.Slow), (Axis.Right, Axis.None, Minor.None), (Axis.Right, Axis.Up, Minor.Slow),
        (Axis.Right, Axis.Down, Minor.Half), (Axis.Down, Axis.Right, Minor.Both), (Axis.Down, Axis.Right, Minor.Half), (Axis.Down, Axis.Right, Minor.Slow),
    ];

    private void MoveInDirection(int s, byte d)
    {
        if (d >= Directions.Length) throw new InvalidOperationException($"Object {s}: direction {d} is outside the original's table");
        var (main, second, how) = Directions[d];
        Move(s, main);
        if (how == Minor.None) return;
        if (how == Minor.Both)
        {
            Move(s, second);
            return;
        }
        byte sum = (byte)(((_acc & 0x18) << 2) + O[s].Accumulator);
        O[s].Accumulator = sum;
        if (how == Minor.Slow)
        {
            if (sum < 0xC0) return;
            O[s].Accumulator = (byte)(sum - 0xC0);
            _step = 1;
        }
        else
        {
            if (sum < 0x40) return;
            O[s].Accumulator = (byte)(sum & 0x3F);
            _step = (byte)(sum >> 6);
        }
        Move(s, second);
    }

    private void Move(int s, Axis axis)
    {
        switch (axis)
        {
            case Axis.Down: MoveDown(s); break;
            case Axis.Left: MoveLeft(s); break;
            case Axis.Up: MoveUp(s); break;
            case Axis.Right: MoveRight(s); break;
        }
    }

    /// <summary>A follower (kind $5F) follows the first object of its partner kind ($60) found (same flags and X), or disappears without one.</summary>
    private void FollowPartner(int s)
    {
        if ((O[s].Attributes & 0x20) != 0) return;
        var def = KindOf(O[s].Kind);
        if ((def.Rules & KindRules.Follower) == 0) return;
        for (int t = 15; t >= 6; t--)
            if (O[t].Kind == def.PartnerKind && !O[t].IsEmpty)
            {
                O[s].CopyPresence(O[t]);
                O[s].X = O[t].X;
                return;
            }
        O[s].Clear();
    }

    /// <summary>One probe per object and frame: just below the feet on even frames, 8 px up and half a width ahead on odd frames.</summary>
    private void QueueProbe(int s)
    {
        if ((O[s].Attributes & 2) != 0) return;
        int y, ahead;
        if (!OddFrame)
        {
            y = (byte)(O[s].Y + 1);
            if ((KindOf(O[s].Kind).Rules & KindRules.Follower) != 0) y = (byte)(y + 0x10);
            if ((_level.CameraMode & CameraModes.Vertical) != 0 && O[s].IsVisible && y >= 0xEB) y = 0xEA;
            ahead = 2;
        }
        else
        {
            y = (byte)(O[s].Y - 8);
            ahead = KindOf(O[s].Kind).HalfWidth;
        }
        if (WideEdges)
        {
            // Wide gameplay: a probe outside the nametable ring would read a column from 512 px away; it is not queued
            // and the object keeps its last tile (the original never probes there).
            int at = O[s].ScreenX + (O[s].Heading < 0x0D ? -ahead : ahead);
            if (at < -Core.World.ColumnStreamer.BehindLeft || at >= Core.World.ColumnStreamer.AheadRight) return;
        }
        int flags = O[s].ClassicFlags;
        int x;
        if (O[s].Heading < 0x0D)
        {
            x = O[s].X - ahead;
            if (x < 0) flags ^= 0x40;
        }
        else
        {
            x = O[s].X + ahead;
            if (x > 0xFF) flags ^= 0x40;
        }
        _probes.Queue(s, (byte)x, y, _level.FineX, _level.FineY, _level.PpuCtrl, flags);
    }

    /// <summary>
    /// Path mode (script $FF): the object is an emitter that sends out the objects listed in its path, one every
    /// "delay" frames. Bit 7 of its direction byte means not started yet. Returns false where the original leaves the
    /// whole object loop (an emitter waiting on screen position while not fully visible).
    /// </summary>
    private bool FollowPath(int s)
    {
        if ((O[s].Heading & 0x80) != 0)
        {
            byte w = O[s].Speed;
            if ((w & 0x80) == 0)
            {
                if (w != 0) return true;                       // started by contact with the player
                // (wide gameplay, decision 0010: only the emitter waits; the original leaves the whole loop, which with
                // the wider band would stop the later slots for 64 px of scrolling)
                if (!O[s].IsShown) return WideEdges;
                if (O[s].Accumulator < O[s].X) return true;          // starts once it reaches this screen X
            }
            else if ((w & 0x0F) != 0x0F)
            {
                // A countdown that only moves on certain frames.
                bool tick = (_level.FrameCounter & 0x64) != 0;
                byte y = O[s].Accumulator;
                if ((y & 0x80) == 0 ? !tick : tick) return true;
                y--;
                if ((y & 0x7F) != 0)
                {
                    O[s].Accumulator = (byte)(y ^ 0x80);
                    return true;
                }
            }
            O[s].Heading &= 0x7F;
            O[s].Accumulator = 0;
        }
        if (O[s].Accumulator != 0)
        {
            O[s].Accumulator--;
            return true;
        }
        if ((O[s].Heading & 0x40) != 0 && --O[s].ScriptPos != 0)
        {
            EmitAlongPath(s, PathByte(s));
            O[s].Accumulator = O[s].Speed;
            return true;
        }
        while (true)
        {
            AdvancePath(s);
            byte b = PathByte(s);
            if (b < 0xFC)
            {
                EmitAlongPath(s, b);
                O[s].Heading &= 0xBF;
                break;
            }
            if (b == 0xFF)
            {
                AdvancePath(s);
                O[s].Speed = PathByte(s);
                continue;
            }
            if (b == 0xFE)
            {
                O[s].Heading |= 0x40;
                AdvancePath(s);
                O[s].ScriptPos = PathByte(s);
                AdvancePath(s);
                EmitAlongPath(s, PathByte(s));
                break;
            }
            if (b == 0xFD)
            {
                O[s].Clear();
                if (O[s].JumpOrWait == 0) World.PathA = World.PathA.Freed();
                else World.PathB = World.PathB.Freed();
                return true;
            }
            // $FC: jump to another place.
            AdvancePath(s);
            byte lo = PathByte(s);
            AdvancePath(s);
            byte hi = PathByte(s);
            SetPath(s, PathOf(s).JumpTo(lo | hi << 8));
        }
        O[s].Accumulator = O[s].Speed;
        return true;
    }

    private PathPointer PathOf(int s) => O[s].JumpOrWait == 0 ? World.PathA : World.PathB;

    private void SetPath(int s, PathPointer at)
    {
        if (O[s].JumpOrWait == 0) World.PathA = at;
        else World.PathB = at;
    }

    private void AdvancePath(int s) => SetPath(s, PathOf(s).Next());

    private byte PathByte(int s) => PathOf(s).Byte;
}

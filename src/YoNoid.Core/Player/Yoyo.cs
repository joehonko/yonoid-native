using YoNoid.Core.Content;

namespace YoNoid.Core.Player;

/// <summary>
/// The yo-yo (object slot 2), ported from the original's routines (rom-notes.md, "Milestone 4 research", "The yo-yo").
/// Thrown with B in the direction last held, it travels out 4 px per frame up to its reach, turns back at the end or
/// when its own probe finds a solid tile, and comes back to the hand, easing its height towards the hand on the way.
/// Hits on enemies are found by the contact checks (`ObjectSystem`); the long string and the magic throws (Down + B)
/// are power-up variants.
/// </summary>
public sealed class Yoyo(PlayerState p, LevelState level, ProbeQueue probes, GameContent content)
{
    private readonly PlayerData tables = content.Player;

    /// <summary>The classic level whose special rules apply (<see cref="GameTables.RulesOf"/>).</summary>
    private int Rules => content.Game.RulesOf(level.Level);

    public const int Slot = 2;

    /// <summary>The yo-yo's probe slot (queued after the feet, read back next frame).</summary>
    public const int ProbeSlot = 3;

    private GameObject O => p.Objects[Slot];
    private YoyoView V => p.Objects.Yoyo;

    /// <summary>Down + B (not in level 3): the magic launch (bank 3), when the object system is present.</summary>
    public Func<Objects.MagicResult>? Magic { get; set; }

    /// <summary>Item flags ($00D4); bits 6-7 block the throw.</summary>
    public Func<byte>? ItemFlags { get; set; }

    /// <summary>The selected magic power ($00D7).</summary>
    public Func<Powers>? MagicSelected { get; set; }

    /// <summary>Asks the sound engine for a sound.</summary>
    public Action<byte>? Sound { get; set; }

    /// <summary>
    /// The yo-yo's part of the frame (after the player's update, before enemies and the step): move a yo-yo that is
    /// out, then a new throw on B, then the throw pose timer.
    /// </summary>
    public void Update(Buttons held, Buttons pressed)
    {
        if ((p.Flags & PlayerFlags.TimedOut) != 0) return;
        Fly();
        if (p.YoyoFlags == 0) p.PowerUps &= ~Powers.LongString;

        if ((pressed & Buttons.B) != 0)
        {
            // Down + B tries a magic power first: on the ground, or in the air with item flag bit 3 and magic $80-$20.
            var magic = Objects.MagicResult.NormalThrow;
            bool swimming = ((ItemFlags?.Invoke() ?? 0) & 8) != 0;
            bool strongMagic = ((MagicSelected?.Invoke() ?? Powers.None) & (Powers.Flash | Powers.Magic40 | Powers.Tremor)) != 0;
            if ((held & Buttons.Down) != 0 && Rules != 3 && Magic != null && (!p.IsInAir || (swimming && strongMagic)))
                magic = Magic();
            if (magic == Objects.MagicResult.Done) return;
            if ((p.Flags & PlayerFlags.HitKnockback) == 0) Throw();
        }
        if (p.ThrowTimer != 0)
        {
            var flags = p.Flags | PlayerFlags.Throwing;
            p.ThrowTimer--;
            if (p.ThrowTimer == 0) flags &= ~PlayerFlags.Throwing;
            p.Flags = flags;
        }
    }

    private void Throw()
    {
        if (((ItemFlags?.Invoke() ?? 0) & 0xC0) != 0) return;   // item states of other levels
        if ((p.Flags & (PlayerFlags.NoSpawns | PlayerFlags.HitKnockback)) != 0) return;
        if (p.ScreenY >= 0xC8 || p.ScreenY < 0x14) return;   // too close to the top or bottom of the screen
        if (((ItemFlags?.Invoke() ?? 0) & 8) != 0) return;   // no throw while swimming (item flag bit 3)
        if (p.YoyoFlags != 0) return;                         // already out

        level.SpriteOrderHint = 2;
        Sound?.Invoke((byte)((p.PowerUps & Powers.LongString) != 0 ? 0x13 : 9));   // the long string has its own sound
        O.X = p.ScreenX;
        V.Direction = (byte)p.HeldDirection;
        int pick = (int)p.HeldDirection;
        byte attributes = 0x80;
        if ((p.PowerUps & Powers.LongString) != 0)
        {
            pick += 2;
            attributes = 0xC0;
        }
        O.Attributes = attributes;
        O.Frame = tables.YoyoFrames[pick];
        byte y = (byte)(p.ScreenY - 0x12);                     // hand height: 18 px above the feet
        O.Y = y;
        V.ThrowHeight = y;
        V.CurveHeight = y;
        p.YoyoFlags = 0xFF;
        p.ThrowTimer = 0x14;
        V.Distance = 0;
        V.CurveStep = 0;
        V.CurveDirection = 0;
        V.State = 0;
        probes.Results[ProbeSlot] = 0;
    }

    private bool LongString => (p.PowerUps & Powers.LongString) != 0;

    private void Fly()
    {
        if (p.YoyoFlags == 0 || (V.Distance & 0x80) != 0)
        {
            Effects();
            return;
        }
        bool upwards = (V.State & 0x40) != 0;
        if (!upwards && IsSolid(probes.Results[ProbeSlot]) && !LongString) TurnBack(0x74);

        bool returning = (V.State & 0x80) != 0;
        if (returning) V.Distance--;
        else V.Distance++;
        if (!returning && (level.FrameCounter & 3) == 0) O.Frame ^= 1;   // spinning picture

        if (V.Distance == 0)
        {
            p.YoyoFlags = 0;          // back in the hand
            V.Distance = 0xFF;
            Effects();
            return;
        }

        int distance = (V.Distance << 2) & 0xFF;
        if (LongString) distance = (distance << 1) & 0xFF;
        if (distance >= tables.YoyoReach[LongString ? 1 : 0]) TurnBack(LongString ? (byte)0x02 : (byte)0x74);

        if (V.Distance <= 1)
        {
            p.YoyoFlags = 0xFF;       // still at the hand: not drawn
            Effects();
            return;
        }
        p.YoyoFlags = 3;

        if (upwards)
        {
            byte y = SubtractChecked(p.ScreenY, 0x1E);
            if (p.YoyoFlags == 3) y = SubtractChecked(y, distance);
            O.Y = y;
            O.X = p.ScreenX;
            QueueProbe();
            return;
        }

        O.X = V.Direction == 0 ? AddChecked(p.ScreenX, distance) : SubtractChecked(p.ScreenX, distance);
        int handY = (p.ObjectFlags & 0x80) != 0 || p.ScreenY < 0x12 ? 0 : p.ScreenY - 0x12;
        if ((V.State & 0x80) == 0)
        {
            QueueProbe();
            return;
        }
        ComeBack(handY);
    }

    /// <summary>
    /// The yo-yo touched an enemy (found by the contact checks, M5): its attribute byte shifts left unless bit 6 is
    /// set, and it turns back (no turn with the long-string power-up). <paramref name="vanish"/>: two kinds of target
    /// make it disappear instead.
    /// </summary>
    public void Struck(bool vanish)
    {
        if ((O.Attributes & 0x40) == 0) O.Attributes <<= 1;
        if (vanish) p.YoyoFlags = 0;
        else if (!LongString) V.State |= 0x80;
    }

    private void TurnBack(byte frameFlip)
    {
        V.State |= 0x80;
        O.Frame ^= frameFlip;
    }

    /// <summary>
    /// On the way back the height eases towards the hand: every 8 steps a new step size is taken (half the distance
    /// from the throw height to the hand, halved again the further out), and in between the height moves by fractions
    /// of that step.
    /// </summary>
    private void ComeBack(int handY)
    {
        int counter = V.Distance;
        if ((counter & 7) == 0)
        {
            int segments = counter >> 3;
            int start = V.ThrowHeight;
            int gap;
            if (start >= handY)
            {
                gap = start - handY;
                V.CurveDirection = 0x80;     // moving up
            }
            else
            {
                gap = handY - start;
                V.CurveDirection = 0;
            }
            do { segments--; gap >>= 1; } while (segments >= 2);
            int y = (V.CurveDirection & 0x80) != 0 ? V.CurveHeight - V.CurveStep : V.CurveHeight + V.CurveStep;
            O.Y = (byte)y;
            V.CurveHeight = (byte)y;
            V.CurveStep = (byte)gap;
            QueueProbe();
            return;
        }

        int height = V.CurveHeight;
        int bits = ((counter & 7) - 1) & 0xFF;
        if ((bits & 1) == 0) height = Nudge(height, V.CurveStep >> 3);
        if ((bits & 2) == 0) height = Nudge(height, V.CurveStep >> 2);
        if ((bits & 4) == 0) height = Nudge(height, V.CurveStep >> 1);
        QueueProbe();
        Effects();
    }

    private int Nudge(int height, int amount)
    {
        int y = (V.CurveDirection & 0x80) != 0 ? height - amount : height + amount;
        O.Y = (byte)y;
        return y & 0xFF;
    }

    /// <summary>Adds and flags the yo-yo off screen ($F0) when it passes the screen's edge, else visible (3).</summary>
    private byte AddChecked(int value, int amount)
    {
        int sum = value + amount;
        p.YoyoFlags = sum > 0xFF ? (byte)0xF0 : (byte)3;
        return (byte)sum;
    }

    private byte SubtractChecked(int value, int amount)
    {
        int diff = value - amount;
        p.YoyoFlags = diff < 0 ? (byte)0xF0 : (byte)3;
        return (byte)diff;
    }

    private void QueueProbe() =>
        probes.Queue(ProbeSlot, O.X, O.Y, level.FineX, level.FineY, level.PpuCtrl, p.YoyoFlags);

    private bool IsSolid(byte tile) => tile >= level.SolidFrom && tile < level.SolidBefore;

    /// <summary>Short-lived effect objects (pictures $2A/$2B in slots 4-15) disappear when their counter runs out.</summary>
    private void Effects()
    {
        for (int slot = 4; slot < ObjectTable.Slots; slot++)
        {
            if (p.Objects[slot].Frame != content.Common.SparkPicture && p.Objects[slot].Frame != content.Common.PointsPicture) continue;
            p.Objects[slot].ScriptPos--;
            if (p.Objects[slot].ScriptPos == 0) p.Objects[slot].Clear();
        }
    }
}

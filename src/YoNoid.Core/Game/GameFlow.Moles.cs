using YoNoid.Core.Content;
using YoNoid.Core.Player;
using YoNoid.Core.Sprites;
namespace YoNoid.Core.Game;

/// <summary>
/// Game mode 4, the minigame of item $F0: whack-a-mole on screen 2 (fixed bank $E25B for the set-up, PRG bank 5
/// entry 0 for the play; rom-notes.md, "After N10: item $F0"). The player moves a hammer (slot 0) with the pad and
/// swings it with B; moles come up from ten holes on a schedule picked at the start, and every hit fills the score
/// row. When the clock runs out the score is compared with the variant's goal: reached = the level is cleared.
/// </summary>
public sealed partial class GameFlow
{
    private MoleGame Moles => Scenes.Moles;

    private SpriteListBuilder? _endProbe;
    private byte _spriteEnd;   // $0013 as the sprite builder leaves it

    /// <summary>Mode 4: two set-up frames, then the play every frame (the split turns on with the first).</summary>
    private void Minigame(Buttons held, Buttons pressed)
    {
        switch (Level.SubMode)
        {
            case 0:
                ResetMagicIcon();
                Level.SwayRestart = 0x80;
                Array.Clear(Moles.ScoreRow);
                Moles.ScoreRow[0] = MoleGame.ScoreCells;
                Content.Minigame.ClockStart.CopyTo(Moles.ClockTiles, 0);
                World.WorldFlags = 2;
                SetUpScreen(2);
                Level.SubMode++;
                return;
            case 1:
                Moles.Score = Moles.ClockLow = Moles.ClockHigh = Moles.Ticks = 0;
                O[1].X = 0xFF;
                O[1].Y = 0xCC;
                O[1].Frame = 0x2F;
                O[1].Show();
                Moles.Goal = Content.Minigame.Goals[Variant];
                O[1].X = Content.Minigame.StartX[Variant];
                Level.SubMode++;
                return;
            case 2:
                Flow.SplitOn = 1;
                break;
        }
        if (World.StatusRequests != 0)
        {
            QueueJob(0x15);
            QueueJob(0x16);
        }
        World.StatusRequests = 0;
        MolesStep();
    }

    /// <summary>Bank 5 entry 0: the play routines, or (sub-mode 3, the clock ran out) the result and back to mode 3.</summary>
    private void MolesStep()
    {
        if (Level.SubMode == 3)
        {
            Level.Mode = GameMode.LevelClear;
            World.WorldFlags = Moles.Score >= Moles.Goal ? (byte)0xFF : (byte)0xFE;
            Variant |= 0x80;
            // For the tally: no time left, and 10 in its number.
            for (int d = 1; d <= 3; d++) (World.TimerTiles[d], World.TimerTiles[d + 4]) = (0x30, 0x40);
            World.TallyTiles[2] = 0x31;
            World.TallyTiles[8] = 0x41;
            return;
        }
        Clock();
        StartMoles();
        AnimateMoles();
        MoveHammer();
        Fade(Hits());   // (the original runs the fade on the slot its hit loop ends on)
        Moles.Ticks++;
    }

    /// <summary>
    /// After the step, as the original's sprite builder leaves it in $0013 for the next frame's free-slot search: the
    /// builder runs here on a scratch list (the window builds its own).
    /// </summary>
    private void RecordSpriteEnd()
    {
        if (Level.Mode != GameMode.Minigame) return;
        _endProbe ??= new SpriteListBuilder(_classic.SpriteLayouts);
        var state = new SpriteState { FirstSlot = Level.SpriteOrderHint, SecondSlot = World.SecondSpriteSlot, LevelSetOverride = Flow.SpriteSet };
        Span<byte> scratch = stackalloc byte[256];
        _endProbe.Build(Player.Objects, state, Level.Level, scratch);
        _spriteEnd = _endProbe.EndPosition;
    }

    // ---- The clock and the schedule.

    private void Clock()
    {
        if (Moles.ClockLow == 0)
        {
            if (Moles.ClockHigh == 0)
            {
                // The schedule: one of four per variant, by the frame counter's two low bits.
                Scenes.Progress = 0;
                int fc = Level.FrameCounter;
                int i = (Variant - 1) & 0xFF;
                i = (i << 1 | (fc & 1)) & 0xFF;
                i = (i << 1 | (fc >> 1 & 1)) & 0xFF;
                int schedule = Content.Minigame.Schedules[Content.Minigame.SchedulePicks[i]].ClassicAddress;
                Moles.ScheduleLow = (byte)schedule;
                Moles.ScheduleHigh = (byte)(schedule >> 8);
            }
        }
        else if (Moles.ClockLow == 0xFF) Moles.ClockHigh++;
        Moles.ClockLow++;
        if ((Moles.Ticks & 0x3F) == 0) TickDown();
    }

    /// <summary>The clock digits lose one; at 00 the game ends (sub-mode 3). The status row is redrawn.</summary>
    private void TickDown()
    {
        const int Tens = 1, Ones = 2;   // (the bottom tiles follow 3 bytes later)
        var t = Moles.ClockTiles;
        if (t[Ones] == 0x30)
        {
            t[Tens]--;
            t[Tens + 3]--;
            t[Ones] = 0x39;
            t[Ones + 3] = 0x49;
        }
        else
        {
            t[Ones + 3]--;
            t[Ones]--;
            if (t[Ones] == 0x30 && t[Tens] == 0x30) Level.SubMode = 3;
        }
        World.StatusRequests = 0x80;
    }

    /// <summary>The schedule being played (the state keeps the original's address), or null.</summary>
    private MoleSchedule? Schedule
    {
        get
        {
            int address = Moles.ScheduleLow | Moles.ScheduleHigh << 8;
            foreach (var s in Content.Minigame.Schedules)
                if (s.ClassicAddress == address) return s;
            return null;
        }
    }

    /// <summary>When the clock reaches the next entry's time, a mole of its kind comes up in its hole (if a slot is free and the hole is empty).</summary>
    private void StartMoles()
    {
        int next = Scenes.Progress & 0x3F;
        if (Schedule is not { } schedule || next >= schedule.Moles.Length) return;
        var (time, hole, kind) = schedule.Moles[next];
        if (time != (Moles.ClockHigh << 8 | Moles.ClockLow)) return;
        int x = FreeSlotNotUsing(_spriteEnd);
        if (x != 0 && !HoleTaken(hole))
        {
            O[x].Hole = hole;
            O[x].X = Content.Minigame.HoleX[hole];
            O[x].Y = Content.Minigame.HoleY[hole];
            O[x].Show();
            O[x].Kind = kind;
            O[x].Entry = Scenes.Progress;
            O[x].MoleState = 0;
            O[x].MoleTimer = 0;
            O[x].Frame = 0x80;
        }
        Scenes.Progress++;
    }

    /// <summary>The fixed bank's slot search ($F1C8): the last empty slot of 7-15, or 0 when a used slot's byte $0660 equals <paramref name="entry"/>.</summary>
    private int FreeSlotNotUsing(byte entry)
    {
        int free = 0;
        for (int x = 7; x < 0x10; x++)
        {
            if (O[x].IsEmpty) free = x;
            else if (O[x].Entry == entry) return 0;
        }
        return free;
    }

    private bool HoleTaken(byte hole)
    {
        for (int y = 0x0F; y >= 7; y--)
            if (O[y].IsShown && O[y].Hole == hole) return true;
        return false;
    }

    // ---- The moles.

    /// <summary>Each mole steps through its kind's timings (up, waiting, down, gone); hit moles blink until they go.</summary>
    private void AnimateMoles()
    {
        if ((Moles.Swing & 0x20) == 0)
        {
            var timings = Content.Minigame.MoleTimings;
            for (int x = 0x0F; x >= 7; x--)
            {
                if (O[x].MoleState >= 0x80)
                {
                    Fade(x);
                    continue;
                }
                if (!O[x].IsShown) continue;
                int y = (O[x].Kind * 4 + O[x].MoleState) & 0xFF;
                O[x].MoleTimer++;
                if (O[x].MoleTimer != timings[y >> 2][y & 3])
                {
                    Blink(x);
                    continue;
                }
                y++;   // the next state's length; after the last kind comes the original's $FF
                if (y < 40 && timings[y >> 2][y & 3] == 0) O[x].MoleState++;
                O[x].MoleTimer = 0;
                O[x].MoleState++;
                byte state = O[x].MoleState;
                if (state == 0xFF) continue;
                if (state >= 4)
                {
                    Remove(x);
                    continue;
                }
                int p = ((Variant - 1) * 4) & 0xFF;
                byte kind = O[x].Kind;
                if (kind >= 4) p += 2;
                if (kind == 8) p = 0x10;
                if (kind == 9) p = 0x12;
                if (state == 2) p++;
                O[x].Frame = Content.Minigame.MolePictures[p];
            }
        }
        // (the original falls through to here also when the hammer is stunned: the RTS it branches to is this one's)
        else return;
        if (--O[5].MoleTimer == 0) O[5].Clear();
    }

    /// <summary>A mole on its way up (state 0), or a lit bomb (kind 8, state 3), blinks every 16 frames between two pictures.</summary>
    private void Blink(int x)
    {
        byte state = O[x].MoleState;
        int y;
        if (state == 0) y = 0x80;
        else if (state == 3 && O[x].Kind == 8) y = 0x82;
        else return;
        if ((Level.FrameCounter & 0x10) == 0) y++;
        O[x].Frame = (byte)y;
    }

    private void Remove(int x)
    {
        O[x].Clear();
        O[x].MoleTimer = 0;
    }

    /// <summary>A hit mole (or slot 6): its timer runs down, then it goes; every 8 frames its picture moves between two.</summary>
    private void Fade(int x)
    {
        if (--O[x].MoleTimer == 0) Remove(x);
        byte t = O[x].MoleTimer;
        if ((t & 7) != 7) return;
        if ((t & 8) != 0) O[x].Frame = (byte)(O[x].Frame + 1);
        else O[x].Frame = (byte)(O[x].Frame - 1);
    }

    // ---- The hammer.

    private void MoveHammer()
    {
        byte held = (byte)Scenes.Held, pressed = (byte)Scenes.Pressed;
        if (Moles.Swing == 0)
        {
            Logic.Probes.Cancel(0);   // (the original clears both probe addresses' high bytes, $0400-$0401)
            Logic.Probes.Cancel(1);
            byte dir = (byte)(held & 0x0F);
            if (dir != 0)
            {
                Player.Facing = (Direction)dir;   // (the minigame keeps the pad's direction bits in the player's two directions)
                Moles.Moved++;
                if ((held & 0x80) != 0) Moles.Moved++;
            }
            else
            {
                Moles.Moved = 5;
                Moles.HammerStep = 1;
            }
            if (dir == Moles.LastDirection)
            {
                int bits = dir ^ pressed;
                if ((bits & 1) != 0) SlideX(+1);
                if ((bits & 2) != 0) SlideX(-1);
                if ((bits & 4) != 0) SlideY(+1);
                if ((bits & 8) != 0) SlideY(-1);
            }
            byte picture = 0x40;
            var facing = (byte)Player.Facing;
            if ((facing & 1) != 0) { ProbeAhead(O[0].X + 6, O[0].Y - 9, 0); picture = 0x30; Player.HeldDirection = (Direction)1; }
            if ((facing & 2) != 0) { ProbeAhead(O[0].X - 6, O[0].Y - 9, 0); picture = 0x38; Player.HeldDirection = (Direction)2; }
            if ((facing & 4) != 0) { ProbeAhead(O[0].X, O[0].Y - 3, 1); picture = 0x40; Player.HeldDirection = (Direction)4; }
            if ((facing & 8) != 0) { ProbeAhead(O[0].X, O[0].Y - 0x0F, 1); picture = 0x48; Player.HeldDirection = (Direction)8; }
            if (Moles.Moved >= 5)
            {
                Moles.Moved = 0;
                Moles.HammerStep++;
                if (Moles.HammerStep >= 4) Moles.HammerStep = 0;
                O[0].Frame = (byte)(Moles.HammerStep + picture);
            }
        }
        SwingHammer(pressed);
    }

    /// <summary>One step of 2 px (4 with A held) unless the probe of that axis found a solid tile last frame.</summary>
    private int SlideStep(int probe)
    {
        byte tile = Logic.Probes.Results[probe];
        if (tile >= Level.SolidFrom && tile < Level.SolidBefore) return 0;
        return (Scenes.Held & Buttons.A) != 0 ? 4 : 2;
    }

    private void SlideX(int sign) => O[0].X = (byte)(O[0].X + sign * SlideStep(0));
    private void SlideY(int sign) => O[0].Y = (byte)(O[0].Y + sign * SlideStep(1));

    /// <summary>Queues the probe of an axis (slot 0 sideways, 1 up and down) for the next frame; remembers the direction.</summary>
    private void ProbeAhead(int x, int y, int slot)
    {
        Logic.Probes.Queue(slot, x & 0xFF, y & 0xFF, Level.FineX, Level.FineY, Level.PpuCtrl, 3);
        Moles.LastDirection = (byte)Player.Facing;
    }

    private void SwingHammer(byte pressed)
    {
        byte swing = Moles.Swing;
        if ((swing & 0x80) != 0)
        {
            byte t = ++O[0].SwingFrames;
            if (t >= 0x0F)
            {
                Moles.Swing = 0;
                return;
            }
            if (t >= 3 && t < 0x0D)
            {
                Moles.Swing = 0xC0;
                O[0].Frame = (byte)((O[0].Frame | 5) & 0xFD);
                return;
            }
            O[0].Frame = (byte)((O[0].Frame | 4) & 0xFC);
            return;
        }
        if (swing != 0)
        {
            // Stunned by a bomb: a countdown in $0640, the three figures jump, the hammer blinks.
            if (--O[0].StunFrames == 0)
            {
                Moles.Swing = 0;
                for (int s = 15; s >= 13; s--) O[s].Clear();
                Player.HeldDirection = Player.Facing = (Direction)4;
                return;
            }
            if ((O[0].StunFrames & 0x0F) == 0)
            {
                byte y = (O[0].StunFrames & 0x10) != 0 ? (byte)0x34 : (byte)0x38;
                for (int x = 0x0F; x >= 0x0D; x--) O[x].Y = y;
            }
            O[0].Frame = (O[0].StunFrames & 4) != 0 ? (byte)0x37 : (byte)0x36;
            return;
        }
        if ((pressed & 0x40) != 0)
        {
            Moles.Swing = 0x80;
            O[0].SwingFrames = 0;
        }
    }

    // ---- Hits.

    /// <summary>
    /// Every mole near the hammer's head: which side it lies on decides a direction code; a strike in the swing's
    /// striking frames scores it. A lit bomb stuns the hammer instead. Returns the slot the loop ends on: 6, or 5
    /// after a strike with a sound (the sound call leaves the loop's counter at 6, so the loop stops there).
    /// </summary>
    private int Hits()
    {
        for (int x = 0x0F; x >= 7; x--)
        {
            if (!O[x].IsShown) continue;
            int code;
            byte hy = O[0].Y, my = O[x].Y;
            if (hy >= my)
            {
                int d = hy - my;
                code = d < 0x0B ? 0x81 : 1;
                if (d >= 0x16) continue;
            }
            else
            {
                int d = my - hy;
                code = d < 0x0F ? 0x82 : 2;
                if (d >= 0x1A) continue;
            }
            byte hx = O[0].X, mx = O[x].X;
            int dx, near, far, sideways;
            if (hx >= mx) { dx = hx - mx; near = 0x12; far = 0x1D; sideways = 2; }
            else { dx = mx - hx; near = 0x10; far = 0x1B; sideways = 1; }
            int y = 0;
            if (dx < near && code == 1) y = 8;
            else if (dx < near && code == 2) y = 4;
            else if (dx < far && code is 0x81 or 0x82) y = sideways;
            if (y == 0) continue;
            Level.SpriteOrderHint = (byte)(y == 4 ? x : 0);
            if (O[x].Kind == 8 && O[x].MoleState == 3)
            {
                Stun();
                return 6;
            }
            Player.HeldDirection = Player.Facing = (Direction)y;
            if (Strike(x)) return 5;
        }
        return 6;
    }

    /// <summary>A lit bomb: the hammer is stunned for 127 frames, every mole goes and the three figures stand in a row.</summary>
    private void Stun()
    {
        Moles.Swing = 0x20;
        O[0].StunFrames = 0x7F;
        O[5].Clear();
        O[15].Kind = O[13].Kind = 0;
        O[14].Kind = 4;
        Snd(7);
        for (int x = 0x0F; x >= 7; x--)
        {
            O[x].ClassicFlags = Content.Minigame.StunFigures[x - 7][0];
            O[x].X = Content.Minigame.StunFigures[x - 7][1];
            O[x].Y = Content.Minigame.StunFigures[x - 7][2];
            int p = ((Variant - 1) * 4) & 0xFF;
            if (O[x].Kind >= 4) p += 2;
            O[x].Frame = (byte)(Content.Minigame.MolePictures[p] + 4);
        }
    }

    /// <summary>The hammer comes down on a mole that is fully up: a bomb is lit, a clock mole costs time, the others score.
    /// Returns whether it made a sound.</summary>
    private bool Strike(int x)
    {
        if ((Moles.Swing & 0x40) == 0) return false;
        if (O[x].MoleState != 2) return false;
        byte kind = O[x].Kind;
        if (kind is 8 or 9)
        {
            O[x].Frame = kind == 8 ? (byte)0x82 : (byte)0x89;
            O[x].MoleState = 3;
            O[x].MoleTimer = 0;
            if (kind == 9)
            {
                TickDown();
                TickDown();
            }
            Snd(0x0E);
            return true;
        }
        O[x].Frame = (byte)(O[x].Frame + 1);
        O[x].MoleState = 0xFF;
        O[x].MoleTimer = 0x60;
        O[5].Show();
        O[5].Frame = 0x2C;
        byte hole = O[x].Hole;
        O[5].X = Content.Minigame.HoleX[hole];
        O[5].Y = (byte)(Content.Minigame.HoleY[hole] - 0x20);
        O[5].MoleTimer = 0x30;
        AddPoint();
        if (kind is >= 4 and < 9) AddPoint();
        World.StatusRequests = 0x80;
        World.SecondSpriteSlot = 5;
        Snd(0x0D);
        return true;
    }

    /// <summary>A point: the score goes up and the score row gains half a tile.</summary>
    private void AddPoint()
    {
        Moles.Score++;
        int x = 1;
        byte tile = 0x51;
        while (true)
        {
            byte a = Moles.ScoreRow[x];
            if (a == 0)
            {
                a = 0x50;
                tile = 0x50;
            }
            if (a == 0x50) break;
            if (++x > MoleGame.ScoreCells) return;   // (a full row: the original goes on past its end, off the screen)
        }
        Moles.ScoreRow[x] = tile;
    }
}

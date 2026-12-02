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
    private const int Score = 0xD0, Goal = 0xB0;
    private const int ClockLow = 0x90, ClockHigh = 0x91;     // frames since the start (the schedule's time)
    private const int Schedule = 0x74;                        // pointer to the schedule (bank 5)
    private const int NextEntry = 0x8E;                       // the schedule's next entry
    private const int MoleTicks = 0xC8;                           // +1 every frame; the clock digits move every 64
    private const int Swing = 0xA6;                           // the hammer: bit 7 swinging, bit 6 its striking frames, $20 stunned
    private const int Moved = 0xCB, HammerStep = 0xB5;              // the hammer's walking picture
    private const int LastDirection = 0xE6;
    private const int TimeTens = 0x0357, TimeOnes = 0x0358;   // the clock digits (top tiles; the bottom tiles follow 3 bytes later)
    private const int ScoreRow = 0x04EB;                      // the score row: tile $50 per half, $51 per whole

    private SpriteListBuilder? _endProbe;
    private byte _spriteEnd;   // $0013 as the sprite builder leaves it (an alias in Mem: never compared as a plain byte)
    private byte _probeNext;   // $00A1 (likewise)
    private byte _pointer74;   // $0074 (likewise)

    /// <summary>Mode 4: two set-up frames, then the play every frame (the split turns on with the first).</summary>
    private void Minigame(Buttons held, Buttons pressed)
    {
        switch (Level.SubMode)
        {
            case 0:
                ResetMagicIcon();
                Level.SwayRestart = 0x80;
                Mem[0x04EA] = 0x14;
                for (int y = 0x14; y > 0; y--) Mem[0x04EA + y] = 0;
                for (int y = 0; y < 6; y++) Mem[0x0356 + y] = _tables.Fixed(0xE268 + y);
                World.WorldFlags = 2;
                SetUpScreen(2);
                Level.SubMode++;
                return;
            case 1:
                Mem[Score] = Mem[ClockLow] = Mem[ClockHigh] = Mem[MoleTicks] = 0;
                Mem[0x0611] = 0xFF;
                Mem[0x0621] = 0xCC;
                Mem[0x0631] = 0x2F;
                Mem[0x0601] = 3;
                Mem[Goal] = _tables.Fixed(0xE2BB + Mem[Variant]);
                Mem[0x0611] = _tables.Fixed(0xE2C0 + Mem[Variant]);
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
            World.WorldFlags = Mem[Score] >= Mem[Goal] ? (byte)0xFF : (byte)0xFE;
            Mem[Variant] |= 0x80;
            Mem[0x07D1] = Mem[0x07D2] = Mem[0x07D3] = 0x30;
            Mem[0x07D5] = Mem[0x07D6] = Mem[0x07D7] = 0x40;
            Mem[0x0732] = 0x31;
            Mem[0x0738] = 0x41;
            return;
        }
        Clock();
        StartMoles();
        AnimateMoles();
        MoveHammer();
        Fade(Hits());   // (the original runs the fade on the slot its hit loop ends on)
        Mem[MoleTicks]++;
    }

    /// <summary>
    /// After the step, as the original's sprite builder leaves it in $0013 for the next frame's free-slot search: the
    /// builder runs here on a scratch list (the window builds its own).
    /// </summary>
    private void RecordSpriteEnd()
    {
        if (Level.Mode != GameMode.Minigame) return;
        _endProbe ??= new SpriteListBuilder(_tables.Bank(0));
        var state = new SpriteState { FirstSlot = Level.SpriteOrderHint, SecondSlot = World.SecondSpriteSlot, LevelSetOverride = Flow.SpriteSet };
        Span<byte> scratch = stackalloc byte[256];
        _endProbe.Build(Player.Objects, state, Level.Level, scratch);
        _spriteEnd = _endProbe.EndPosition;
    }

    // ---- The clock and the schedule.

    private void Clock()
    {
        if (Mem[ClockLow] == 0)
        {
            if (Mem[ClockHigh] == 0)
            {
                // The schedule: one of four per variant, by the frame counter's two low bits.
                Mem[NextEntry] = 0;
                int fc = Level.FrameCounter;
                int i = (Mem[Variant] - 1) & 0xFF;
                i = (i << 1 | (fc & 1)) & 0xFF;
                i = (i << 1 | (fc >> 1 & 1)) & 0xFF;
                i = (i << 1) & 0xFF;
                Mem[Schedule] = Bank5(0x9591 + i);
                Mem[Schedule + 1] = Bank5(0x9592 + i);
            }
        }
        else if (Mem[ClockLow] == 0xFF) Mem[ClockHigh]++;
        Mem[ClockLow]++;
        if ((Mem[MoleTicks] & 0x3F) == 0) TickDown();
    }

    /// <summary>The clock digits lose one; at 00 the game ends (sub-mode 3). The status row is redrawn.</summary>
    private void TickDown()
    {
        if (Mem[TimeOnes] == 0x30)
        {
            Mem[TimeTens]--;
            Mem[TimeTens + 3]--;
            Mem[TimeOnes] = 0x39;
            Mem[TimeOnes + 3] = 0x49;
        }
        else
        {
            Mem[TimeOnes + 3]--;
            Mem[TimeOnes]--;
            if (Mem[TimeOnes] == 0x30 && Mem[TimeTens] == 0x30) Level.SubMode = 3;
        }
        World.StatusRequests = 0x80;
    }

    private byte ScheduleByte(int y) => Bank5(((Mem[Schedule] | Mem[Schedule + 1] << 8) + y) & 0xFFFF);

    /// <summary>When the clock reaches the next entry's time, a mole of its kind comes up in its hole (if a slot is free and the hole is empty).</summary>
    private void StartMoles()
    {
        int y = Mem[NextEntry] * 4 & 0xFF;
        if (ScheduleByte(y) != Mem[ClockHigh]) return;
        if (ScheduleByte(y + 1) != Mem[ClockLow]) return;
        byte hole = ScheduleByte(y + 2);
        if (hole == 0xFF) return;
        byte kind = ScheduleByte(y + 3);
        int x = FreeSlotNotUsing(Mem[0x13]);
        if (x != 0 && !HoleTaken(hole))
        {
            Mem[0x0680 + x] = hole;
            Mem[0x0610 + x] = Bank5(0x97CB + hole);
            Mem[0x0620 + x] = Bank5(0x97D7 + hole);
            Mem[0x0600 + x] = 3;
            Mem[0x0670 + x] = kind;
            Mem[0x0660 + x] = Mem[NextEntry];
            Mem[0x0640 + x] = 0;
            Mem[0x0650 + x] = 0;
            Mem[0x0630 + x] = 0x80;
        }
        Mem[NextEntry]++;
    }

    /// <summary>The fixed bank's slot search ($F1C8): the last empty slot of 7-15, or 0 when a used slot's byte $0660 equals <paramref name="entry"/>.</summary>
    private int FreeSlotNotUsing(byte entry)
    {
        int free = 0;
        for (int x = 7; x < 0x10; x++)
        {
            if (Mem[0x0600 + x] == 0) free = x;
            else if (Mem[0x0660 + x] == entry) return 0;
        }
        return free;
    }

    private bool HoleTaken(byte hole)
    {
        for (int y = 0x0F; y >= 7; y--)
            if (Mem[0x0600 + y] == 3 && Mem[0x0680 + y] == hole) return true;
        return false;
    }

    // ---- The moles.

    /// <summary>Each mole steps through its kind's timings (up, waiting, down, gone); hit moles blink until they go.</summary>
    private void AnimateMoles()
    {
        if ((Mem[Swing] & 0x20) == 0)
        {
            for (int x = 0x0F; x >= 7; x--)
            {
                if (Mem[0x0640 + x] >= 0x80)
                {
                    Fade(x);
                    continue;
                }
                if (Mem[0x0600 + x] != 3) continue;
                int y = (Mem[0x0670 + x] * 4 + Mem[0x0640 + x]) & 0xFF;
                Mem[0x0650 + x]++;
                if (Mem[0x0650 + x] != Bank5(0x978E + y))
                {
                    Blink(x);
                    continue;
                }
                if (Bank5(0x978F + y) == 0) Mem[0x0640 + x]++;
                Mem[0x0650 + x] = 0;
                Mem[0x0640 + x]++;
                byte state = Mem[0x0640 + x];
                if (state == 0xFF) continue;
                if (state >= 4)
                {
                    Remove(x);
                    continue;
                }
                int p = ((Mem[Variant] - 1) * 4) & 0xFF;
                byte kind = Mem[0x0670 + x];
                if (kind >= 4) p += 2;
                if (kind == 8) p = 0x10;
                if (kind == 9) p = 0x12;
                if (state == 2) p++;
                Mem[0x0630 + x] = Bank5(0x97B7 + p);
            }
        }
        // (the original falls through to here also when the hammer is stunned: the RTS it branches to is this one's)
        else return;
        if (--Mem[0x0655] == 0) Mem[0x0605] = 0;
    }

    /// <summary>A mole on its way up (state 0), or a lit bomb (kind 8, state 3), blinks every 16 frames between two pictures.</summary>
    private void Blink(int x)
    {
        byte state = Mem[0x0640 + x];
        int y;
        if (state == 0) y = 0x80;
        else if (state == 3 && Mem[0x0670 + x] == 8) y = 0x82;
        else return;
        if ((Level.FrameCounter & 0x10) == 0) y++;
        Mem[0x0630 + x] = (byte)y;
    }

    private void Remove(int x)
    {
        Mem[0x0600 + x] = 0;
        Mem[0x0650 + x] = 0;
    }

    /// <summary>A hit mole (or slot 6): its timer runs down, then it goes; every 8 frames its picture moves between two.</summary>
    private void Fade(int x)
    {
        if (--Mem[0x0650 + x] == 0) Remove(x);
        byte t = Mem[0x0650 + x];
        if ((t & 7) != 7) return;
        if ((t & 8) != 0) Mem[0x0630 + x]++;
        else Mem[0x0630 + x]--;
    }

    // ---- The hammer.

    private void MoveHammer()
    {
        byte held = Mem[0x67], pressed = Mem[0x65];
        if (Mem[Swing] == 0)
        {
            Logic.Probes.Cancel(0);   // (the original clears both probe addresses' high bytes, $0400-$0401)
            Logic.Probes.Cancel(1);
            byte dir = (byte)(held & 0x0F);
            if (dir != 0)
            {
                Mem[0x79] = dir;
                Mem[Moved]++;
                if ((held & 0x80) != 0) Mem[Moved]++;
            }
            else
            {
                Mem[Moved] = 5;
                Mem[HammerStep] = 1;
            }
            if (dir == Mem[LastDirection])
            {
                int bits = dir ^ pressed;
                if ((bits & 1) != 0) Slide(0, 0x0610, +1);
                if ((bits & 2) != 0) Slide(0, 0x0610, -1);
                if ((bits & 4) != 0) Slide(1, 0x0620, +1);
                if ((bits & 8) != 0) Slide(1, 0x0620, -1);
            }
            byte picture = 0x40;
            byte facing = Mem[0x79];
            if ((facing & 1) != 0) { ProbeAhead(Mem[0x0610] + 6, Mem[0x0620] - 9, 0); picture = 0x30; Mem[0x78] = 1; }
            if ((facing & 2) != 0) { ProbeAhead(Mem[0x0610] - 6, Mem[0x0620] - 9, 0); picture = 0x38; Mem[0x78] = 2; }
            if ((facing & 4) != 0) { ProbeAhead(Mem[0x0610], Mem[0x0620] - 3, 1); picture = 0x40; Mem[0x78] = 4; }
            if ((facing & 8) != 0) { ProbeAhead(Mem[0x0610], Mem[0x0620] - 0x0F, 1); picture = 0x48; Mem[0x78] = 8; }
            if (Mem[Moved] >= 5)
            {
                Mem[Moved] = 0;
                Mem[HammerStep]++;
                if (Mem[HammerStep] >= 4) Mem[HammerStep] = 0;
                Mem[0x0630] = (byte)(Mem[HammerStep] + picture);
            }
        }
        SwingHammer(pressed);
    }

    /// <summary>One step of 2 px (4 with A held) unless the probe of that axis found a solid tile last frame.</summary>
    private void Slide(int probe, int address, int sign)
    {
        byte tile = Logic.Probes.Results[probe];
        if (tile >= Level.SolidFrom && tile < Level.SolidBefore) return;
        int d = (Mem[0x67] & 0x80) != 0 ? 4 : 2;
        Mem[address] = (byte)(Mem[address] + sign * d);
    }

    /// <summary>Queues the probe of an axis (slot 0 sideways, 1 up and down) for the next frame; remembers the direction.</summary>
    private void ProbeAhead(int x, int y, int slot)
    {
        Logic.Probes.Queue(slot, x & 0xFF, y & 0xFF, Level.FineX, Level.FineY, Level.PpuCtrl, 3);
        _probeNext = (byte)(slot + 1);   // ($00A1: the queue's next slot; nothing in the minigame reads it)
        Mem[LastDirection] = Mem[0x79];
    }

    private void SwingHammer(byte pressed)
    {
        byte swing = Mem[Swing];
        if ((swing & 0x80) != 0)
        {
            byte t = ++Mem[0x0650];
            if (t >= 0x0F)
            {
                Mem[Swing] = 0;
                return;
            }
            if (t >= 3 && t < 0x0D)
            {
                Mem[Swing] = 0xC0;
                Mem[0x0630] = (byte)((Mem[0x0630] | 5) & 0xFD);
                return;
            }
            Mem[0x0630] = (byte)((Mem[0x0630] | 4) & 0xFC);
            return;
        }
        if (swing != 0)
        {
            // Stunned by a bomb: a countdown in $0640, the three figures jump, the hammer blinks.
            if (--Mem[0x0640] == 0)
            {
                Mem[Swing] = 0;
                Mem[0x060F] = Mem[0x060E] = Mem[0x060D] = 0;
                Mem[0x78] = Mem[0x79] = 4;
                return;
            }
            if ((Mem[0x0640] & 0x0F) == 0)
            {
                byte y = (Mem[0x0640] & 0x10) != 0 ? (byte)0x34 : (byte)0x38;
                for (int x = 0x0F; x >= 0x0D; x--) Mem[0x0620 + x] = y;
            }
            Mem[0x0630] = (Mem[0x0640] & 4) != 0 ? (byte)0x37 : (byte)0x36;
            return;
        }
        if ((pressed & 0x40) != 0)
        {
            Mem[Swing] = 0x80;
            Mem[0x0650] = 0;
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
            if (Mem[0x0600 + x] != 3) continue;
            int code;
            byte hy = Mem[0x0620], my = Mem[0x0620 + x];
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
            byte hx = Mem[0x0610], mx = Mem[0x0610 + x];
            int dx, near, far, sideways;
            if (hx >= mx) { dx = hx - mx; near = 0x12; far = 0x1D; sideways = 2; }
            else { dx = mx - hx; near = 0x10; far = 0x1B; sideways = 1; }
            int y = 0;
            if (dx < near && code == 1) y = 8;
            else if (dx < near && code == 2) y = 4;
            else if (dx < far && code is 0x81 or 0x82) y = sideways;
            if (y == 0) continue;
            Mem[0x8C] = (byte)(y == 4 ? x : 0);
            if (Mem[0x0670 + x] == 8 && Mem[0x0640 + x] == 3)
            {
                Stun();
                return 6;
            }
            Mem[0x78] = (byte)y;
            Mem[0x79] = (byte)y;
            if (Strike(x)) return 5;
        }
        return 6;
    }

    /// <summary>A lit bomb: the hammer is stunned for 127 frames, every mole goes and the three figures stand in a row.</summary>
    private void Stun()
    {
        Mem[Swing] = 0x20;
        Mem[0x0640] = 0x7F;
        Mem[0x0605] = 0;
        Mem[0x067F] = Mem[0x067D] = 0;
        Mem[0x067E] = 4;
        Snd(7);
        for (int x = 0x0F; x >= 7; x--)
        {
            Mem[0x0600 + x] = Bank5(0x9D04 + x);
            Mem[0x0610 + x] = Bank5(0x9D07 + x);
            Mem[0x0620 + x] = Bank5(0x9D0A + x);
            int p = ((Mem[Variant] - 1) * 4) & 0xFF;
            if (Mem[0x0670 + x] >= 4) p += 2;
            Mem[0x0630 + x] = (byte)(Bank5(0x97B7 + p) + 4);
        }
    }

    /// <summary>The hammer comes down on a mole that is fully up: a bomb is lit, a clock mole costs time, the others score.
    /// Returns whether it made a sound.</summary>
    private bool Strike(int x)
    {
        if ((Mem[Swing] & 0x40) == 0) return false;
        if (Mem[0x0640 + x] != 2) return false;
        byte kind = Mem[0x0670 + x];
        if (kind is 8 or 9)
        {
            Mem[0x0630 + x] = kind == 8 ? (byte)0x82 : (byte)0x89;
            Mem[0x0640 + x] = 3;
            Mem[0x0650 + x] = 0;
            if (kind == 9)
            {
                TickDown();
                TickDown();
            }
            Snd(0x0E);
            return true;
        }
        Mem[0x0630 + x]++;
        Mem[0x0640 + x] = 0xFF;
        Mem[0x0650 + x] = 0x60;
        Mem[0x0605] = 3;
        Mem[0x0635] = 0x2C;
        byte hole = Mem[0x0680 + x];
        Mem[0x0615] = Bank5(0x97CB + hole);
        Mem[0x0625] = (byte)(Bank5(0x97D7 + hole) - 0x20);
        Mem[0x0655] = 0x30;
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
        Mem[Score]++;
        int x = 0;
        byte tile = 0x51;
        while (true)
        {
            byte a = Mem[ScoreRow + x];
            if (a == 0)
            {
                a = 0x50;
                tile = 0x50;
            }
            if (a == 0x50) break;
            x++;
        }
        Mem[ScoreRow + x] = tile;
    }
}

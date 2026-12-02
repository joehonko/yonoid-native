using YoNoid.Core.Player;
namespace YoNoid.Core.Game;

/// <summary>
/// Game mode 10, the pizza contest that ends levels 1, 3, 5, 7, 9, 11, 13 and 14 (fixed bank for sub-modes 0, 2 and 4,
/// PRG bank 5 for the rest; rom-notes.md, "Milestone 8 research"). Two boards of cards are dealt, a cursor moves over
/// them, and each turn compares two card values; the result changes the counters. Everything here keeps the original's
/// bytes and order; the working bytes share their addresses with level variables (see <see cref="Mem"/>).
/// What the cards and counters mean is a Hypothesis; the names below are guesses from how the bytes are used.
/// </summary>
public sealed partial class GameFlow
{
    private const int Reveal = 0x8E;        // next card to turn face up while the boards are shown
    private const int Half = 0x90;          // bit 7 set while the right-hand board is the one being worked on
    private const int Cursor = 0x91;        // the cursor's cell, 1-20
    private const int Streak = 0x94;        // a counter of equal results (bit 7 / bit 6 mark which side)
    private const int Verdict = 0x95;       // 0 equal, bit 7 the first value lower, bit 6 higher
    private const int LeftCount = 0x97, RightCount = 0x98;
    private const int ChosenCard = 0x9A, DealtCard = 0x9B, ChosenCell = 0x9C, DealtCell = 0x9D;
    private const int Ticks = 0xB0;
    private const int ValueB = 0xCC, ValueA = 0xCD;
    private const int WaitFrames = 0xE7;
    private const int Board = 0x05D0, Prizes = 0x05E0;   // 16 dealt cards, 20 cell contents
    private const int RowA = 0x0786, RowB = 0x078D, RowC = 0x0794, RowD = 0x079B, RowE = 0x07A2, RowF = 0x07A9;

    private void Snd(int n) => World.Request((byte)n);
    private void Job(int n) => QueueJob(n);
    private byte Bank5(int address) => _tables.InBank(5, address);

    /// <summary>Mode 10: sub-modes 0, 2 and 4 are the fixed bank's screen set-ups; all others run the bank 5 code every frame.</summary>
    private void Contest()
    {
        switch (Level.SubMode)
        {
            case 0:
                SetUpScreen(3);
                Level.SubMode++;
                return;
            case 2:
                Level.SwayRestart = 0x40;
                SetUpScreen(5);
                Level.SubMode++;
                return;
            case 4:
                ContestFadeIn();
                return;
        }
        World.TimerTick++;
        Mem[0x0630] = 0x90;
        Mem[0x063D] = 0xA0;
        ContestStep();
        Logic.DeferredPaletteJobs();
    }

    /// <summary>Sub-mode 4: the fade in, and the level's contest look (sprite CHR bank, colours, the start picture).</summary>
    private void ContestFadeIn()
    {
        Level.FineX = 0x80;
        Fade();
        Flow.SplitOn = 1;
        int row = _tables.Fixed(0xE59D + Level.Level);
        Flow.SpriteChr = _tables.Fixed(0xE5D0 + row);
        Mem[0x063D] = Mem[0x065D] = _tables.Fixed(0xE5C7 + row);
        Mem[0x01BD] = _tables.Fixed(0xE5AC + row);
        Mem[0x01BE] = _tables.Fixed(0xE5B5 + row);
        Mem[0x01BF] = _tables.Fixed(0xE5BE + row);
    }

    private void ContestStep()
    {
        switch (Level.SubMode)
        {
            case 0x01: Mem[0xC4] = 0; Level.SubMode++; break;
            case 0x03: Level.SubMode++; break;
            case 0x05: DealRows(); break;
            case 0x06: Prepare(); break;
            case 0x07 or 0x09 or 0x0E or 0x18 or 0x39 or 0x3C: WaitForText(); break;
            case 0x08: Introduction(); break;
            case 0x0A: StartMessage(0x1A); break;
            case 0x0B or 0x3E: ContinueOnButton(); break;
            case 0x0C: RevealBoards(); break;
            case 0x0D: Mem[0xDE] = 0; StartMessage(0x1B); break;
            case 0x0F: SlideOn(); break;
            case 0x10: DealOne(); break;
            case 0x11 or 0x1A: CursorStart(); break;
            case 0x12: CursorSweep(); break;
            case 0x13: CursorToDealt(); break;
            case 0x14: ShowDealt(); break;
            case 0x15: Mem[Half] = 0; DrawCard(0, Mem[DealtCell] + 1); Level.SubMode++; break;
            case 0x16 or 0x1E: SlideRepeat(); break;
            case 0x17: PrizeScreen(); break;
            case 0x19: Mem[Half] = 0xFF; if (!SlideLeft()) Level.SubMode++; break;
            case 0x1B: ChooseCell(); break;
            case 0x1C: TakeCard(); break;
            case 0x1D: Mem[Half] = 0xFF; DrawCard(0, Mem[ChosenCell] + 1); Level.SubMode++; break;
            case 0x1F: StartMessage(9); break;
            case 0x20: Mem[0x0630] = 0x91; Mem[0x063D] = 0xA1; WaitForText(); break;
            case 0x21: Mem[Half] = 0; DrawCard(0x0B, 0); Level.SubMode++; break;
            case 0x22: Mem[Half] = 0xFF; DrawCard(0x0B, 0); Level.SubMode++; break;
            case 0x23: Compare(); break;
            case 0x24: SpinUp(); break;
            case 0x25: SpinSetUp(); break;
            case 0x26: Spin(); break;
            case 0x27: ShowVerdict(); break;
            case 0x28: ApplyVerdict(); break;
            case 0x29: StartMessage(0x18); break;
            case 0x2A or 0x2C or 0x2E: Level.SubMode = 0x2E; WaitForText(); break;
            case 0x2B: ScoreLeft(); break;
            case 0x2D: ScoreRight(); break;
            case 0x2F: NextTurn(); break;
            case 0x30: CheckBoards(); break;
            case 0x31: Finish(1); break;
            case 0x32 or 0x47: Pose(0x98, 0xAA); ContinueOnButton(); break;
            case 0x33 or 0x48: EndOfContest(); break;
            case 0x34: if (Mem[0x078C] == 0x1E) StartMessage(0x13); else Level.SubMode += 2; break;
            case 0x35: Pose(0x9A, 0xA8); WaitForText(); break;
            case 0x36: Pose(0x9A, 0xA8); StartMessage(Mem[0x078C] == 0x1E ? 0x1F : 0x12); break;
            case 0x37: Pose(0x9A, 0xA8); ContinueOnButton(); break;
            case 0x38: Mem[0xD3] = 0xFE; StartMessage(0x14); break;
            case 0x3A: LoseContest(); break;
            case 0x3B: StartMessage(0x15); break;
            case 0x3D: StartMessage(0x16); break;
            case 0x3F: Level.SubMode = 0x38; break;
            case 0x40: Mem[0xE3] &= 0xF7; Mem[0xDE] = 0; StartMessage(0x1C); break;
            case 0x41: Fidget(0x9E, 0xAE); break;
            case 0x42: TakeBackTurn(); break;
            case 0x43: Mem[Streak] = 0; Mem[0xE3] &= 0x7F; StartMessage(7); break;
            case 0x44: Fidget(0x9C, 0xAC); break;
            case 0x45: Level.SubMode = 0x0D; break;
            case 0x46: Finish(0); break;
            default: throw new NotSupportedException($"Contest sub-mode ${Level.SubMode:X2} is not ported.");
        }
    }

    // ---- Waiting, buttons, messages, figures.

    /// <summary>Waits while a message is being typed; then, after 32 quiet frames, presses the A button by itself.</summary>
    private void WaitForText()
    {
        if (Mem[TextAddressHigh] != 0)
        {
            Mem[WaitFrames] = 0;
            return;
        }
        Mem[WaitFrames]++;
        if (Mem[WaitFrames] >= 0x20)
        {
            Mem[0x65] |= 0x80;
            ContinueOnButton();
        }
    }

    /// <summary>Moves on when the message has been typed and A is newly pressed.</summary>
    private void ContinueOnButton()
    {
        if (Mem[TextAddressHigh] != 0) return;
        if ((Mem[0x65] & 0x80) != 0) Level.SubMode++;
    }

    /// <summary>The figure's picture by the frame counter (two pictures alternate every 16 frames), in slots 0 and 13.</summary>
    private void Pose(int slot0, int slot13)
    {
        if ((Level.FrameCounter & 0x10) == 0)
        {
            slot0++;
            slot13++;
        }
        Mem[0x063D] = (byte)slot13;
        Mem[0x0630] = (byte)slot0;
    }

    /// <summary>Like <see cref="Pose"/> but alternating every 8 frames, for the two fidgeting figures.</summary>
    private void Fidget(int slot0, int slot13)
    {
        if ((Level.FrameCounter & 8) == 0)
        {
            slot0++;
            slot13++;
        }
        Mem[0x063D] = (byte)slot13;
        Mem[0x0630] = (byte)slot0;
        WaitForText();
    }

    // ---- Dealing.

    /// <summary>Resets the counters, fills the six rows of seven cells and queues the boards; then takes some cards out by level.</summary>
    private void DealRows()
    {
        Mem[LeftCount] = Mem[RightCount] = 0x12;
        Mem[0xED] = Mem[0xEE] = 0;
        for (int y = 0; y < 7; y++)
        {
            byte v = Bank5(0xB19B + y);
            foreach (int row in new[] { RowA, RowB, RowC, RowD, RowE, RowF }) Mem[row + y] = v;
        }
        Job(0x26);
        for (int count = Bank5(0xB18C + Level.Level); count != 0; count--)
        {
            RemoveCard();
            Mem[LeftCount]--;
        }
        Job(0x25);
        Mem[0xC4] = 0;
        Level.SubMode++;
    }

    /// <summary>Takes one card out of the left board: the first filled cell (1-6) of the third row, else the second, else the first.</summary>
    private void RemoveCard()
    {
        foreach (int row in new[] { RowC, RowB, RowA })
            for (int x = 1; x < 7; x++)
                if (Mem[row + x] != 0)
                {
                    Mem[row + x] = 0;
                    return;
                }
    }

    /// <summary>Picks the two sets of cards (from tables by level and by the score digits) and the starting prizes.</summary>
    private void Prepare()
    {
        Level.FineX = 0x80;
        Mem[Reveal] = 1;
        Mem[Half] = 0;
        Mem[Streak] = 0;
        int x = (Mem[0x07D3] & 1) != 0 ? 1 : 0;
        int a = Bank5(0xBD0E + Level.Level);
        if (x == 1) a += 0x10;
        int y = (a + (Mem[0x04DD] & 0x0F)) & 0xFF;
        for (x = 0; x < 0x10; x++)
        {
            Mem[Board + x] = Bank5(0xBD1D + y);
            y = (y & 0x0F) == 0x0F ? y & 0xF0 : y + 1;
        }
        x = (Mem[0x04DC] & 1) != 0 ? 1 : 0;
        a = Level.Level >= 8 ? 0x28 : 0;
        if (x != 0) a += 0x14;
        for (x = 0; x < 0x14; x++) Mem[Prizes + x] = Bank5(0xBE1D + a + x);
        Mem[0x07D8] = Mem[0x07D9] = 0x30;
        byte items = World.ItemCounter;
        if ((items & 0x80) != 0) Mem[0x05EA] = 0x84;
        if ((items & 0x08) != 0) Mem[0x05EF] = 0x88;
        if ((items & 0x70) != 0)
        {
            int v = items & 0x70;
            Mem[0x05E0] = (byte)(((v - 0x10) | 0x80) | 1);
            Mem[0x07D8] = (byte)(v >> 4 | 0x30);
        }
        if ((items & 0x07) != 0)
        {
            int v = items & 0x07;
            Mem[0x05E5] = (byte)((((v << 4) & 0xFF) - 0x10 | 0x80) | 2);
            Mem[0x07D9] = (byte)(v | 0x30);
        }
        QueueCounters();
        StartMessage(0x19);
    }

    /// <summary>Queues the two counters' tiles from a template of two vertical two-tile writes (the digit placeholders are filled in).</summary>
    private void QueueCounters()
    {
        var q = Logic.Video;
        for (int y = 0; y < 10; y++)
        {
            byte a = Bank5(0xB0FA + y);
            if (a == 0xFE)
            {
                if (Mem[0x07D8] == 0x30)
                {
                    q[q.Length - 1] = 0;
                    a = 0;
                }
                else a = Mem[0x07D8];
            }
            else if (a == 0xFF)
            {
                if (Mem[0x07D9] == 0x30)
                {
                    q[q.Length - 1] = 0;
                    a = 0;
                }
                else a = Mem[0x07D9];
            }
            q.Add(a);
        }
        Level.VideoQueue = (byte)q.Length;
        Mem[0x0613] = 0x1F;
        Mem[0x0633] = 0x80;
    }

    private void Introduction()
    {
        if (Level.Level == 0x0E) StartMessage(6);
        else Level.SubMode += 2;
    }

    /// <summary>Turns the cards of both boards face up one by one (the right-hand board after the left-hand one).</summary>
    private void RevealBoards()
    {
        int y = Mem[Reveal];
        int x = (Mem[Half] & 0x80) != 0 ? Mem[0x05DF + y] : Mem[0x05CF + y];
        DrawCard(x, y);
        Mem[Reveal]++;
        if (Mem[Reveal] == 0x15)
        {
            Level.SubMode++;
            return;
        }
        if (Mem[Reveal] == 0x11 && (Mem[Half] & 0x80) == 0)
        {
            Mem[Reveal] = 1;
            Mem[Half] = 0xFF;
        }
    }

    // ---- The sliding figure (the horizontal scroll register is reused as its position).

    private bool SlideRight()
    {
        int a = Mem[0x62];
        if (a >= 0xF0) return false;
        Mem[0x62] = (byte)(a + 8);
        return true;
    }

    private bool SlideLeft()
    {
        int a = Mem[0x62];
        if (a < 0x11) return false;
        Mem[0x62] = (byte)(a - 8);
        return true;
    }

    private void SlideOn()
    {
        if (!SlideRight()) Level.SubMode++;
    }

    private void SlideRepeat()
    {
        bool moved;
        if ((Mem[0x62] & 0x80) == 0) moved = SlideRight();
        else if (Mem[0x62] == 0x80) moved = false;
        else moved = SlideLeft();
        if (!moved) Level.SubMode++;
    }

    // ---- The turn.

    /// <summary>Takes a card from the dealt cards, starting at a place picked from a free-running counter.</summary>
    private void DealOne()
    {
        Mem[Half] = 0;
        int y = Mem[0xE2] & 0x0F;
        byte a;
        while ((a = Mem[Board + y]) == 0)
        {
            y++;
            if (y == 0x10) y = 0;
        }
        Mem[DealtCard] = a;
        Mem[ValueB] = Bank5(0xBE6D + a);
        Mem[DealtCell] = (byte)y;
        Mem[Board + y] = 0;
        Level.SubMode++;
    }

    private void CursorStart()
    {
        Mem[Half] = 0xFF;
        Mem[Ticks] = 0;
        Mem[Cursor] = 1;
        Mem[0x0601] = 3;
        Mem[0x0631] = 0x81;
        PlaceCursor();
        Level.SubMode++;
    }

    private void PlaceCursor()
    {
        int x = Mem[Cursor];
        byte a = Bank5(0xBB59 + x);
        byte y = Bank5(0xBB33 + x);
        if ((Mem[Half] & 0x80) == 0)
        {
            y = Bank5(0xBB22 + x);
            a = Bank5(0xBB48 + x);
        }
        Mem[0x0621] = a;
        Mem[0x0611] = y;
    }

    private void CursorSweep()
    {
        Mem[Half] = 0;
        if ((Level.FrameCounter & 3) != 0) return;
        if (Mem[Cursor] == 0x11)
        {
            Mem[Cursor] = 1;
            Level.SubMode++;
            return;
        }
        Mem[Cursor]++;
        PlaceCursor();
        Snd(0x11);
    }

    private void CursorToDealt()
    {
        if ((Level.FrameCounter & 7) != 0) return;
        int a = (Mem[Cursor] - 1) & 0xFF;
        if (a == Mem[DealtCell])
        {
            Level.SubMode++;
            return;
        }
        if (a == 0x10) Mem[Cursor] = 0;
        else Mem[Cursor]++;
        PlaceCursor();
        Snd(0x11);
    }

    private void ShowDealt()
    {
        Snd(0x1F);
        Mem[0x0601] = 0;
        DrawCard(Mem[DealtCard], 0);
        Level.SubMode++;
    }

    private void PrizeScreen()
    {
        Mem[0x03FF] = 8;
        Mem[0x03F6] = 2;
        Mem[0x03FC] = 2;
        Mem[0x03F7] = 0xF0;
        Mem[0x03F8] = 0xF1;
        Mem[0x03FD] = 0xF2;
        Mem[0x03FE] = 0xF3;
        Job(0x0A);
        StartMessage(8);
    }

    /// <summary>
    /// The player's turn: the turn timer runs, the cursor moves with the pad (the original keeps shifting one register
    /// through the four direction tests, which a refused move leaves holding another value) and A picks the cell.
    /// </summary>
    private void ChooseCell()
    {
        Mem[Half] = 0xFF;
        CountDown();
        MoveSelection();
        int x = Mem[Cursor];
        int a = Mem[0x65];
        bool moved = false;
        bool carry = (a & 1) != 0;
        a >>= 1;
        if (carry)
        {
            a = Mem[0x0611];
            if (a != 0x90)
            {
                Mem[Cursor]++;
                x++;
                moved = true;
            }
        }
        if (!moved)
        {
            carry = (a & 1) != 0;
            a >>= 1;
            if (carry)
            {
                a = Mem[0x0611];
                if (a != 0x10)
                {
                    Mem[Cursor]--;
                    x--;
                    moved = true;
                }
            }
        }
        if (!moved)
        {
            carry = (a & 1) != 0;
            a >>= 1;
            if (carry)
            {
                if (Mem[0x0621] != 0x84)
                {
                    Mem[Cursor] = (byte)(x + 5);
                    moved = true;
                }
            }
            else
            {
                carry = (a & 1) != 0;
                a >>= 1;
                if (carry && Mem[0x0621] != 0x24)
                {
                    Mem[Cursor] = (byte)(x - 5);
                    moved = true;
                }
            }
        }
        if (moved)
        {
            Snd(0x11);
            PlaceCursor();
        }
        PickCell(x & 0xFF);
    }

    /// <summary>A newly pressed: with the cursor on a filled cell, turn it over (or take the prize, or refuse with a sound).</summary>
    private void PickCell(int x)
    {
        if ((Mem[0x65] & 0x80) == 0) return;
        if (Mem[0x0601] != 3) return;
        x = (x - 1) & 0xFF;
        byte cell = Mem[Prizes + x];
        if (cell == 0)
        {
            Snd(0x0E);
            return;
        }
        if (cell < 0x80)
        {
            Mem[0x0601] = 0;
            Mem[0x0603] = 0;
            Level.SubMode++;
            return;
        }
        if (Mem[0xDE] != 0)
        {
            Snd(0x0E);
            return;
        }
        Mem[0xDE] = (byte)(cell & 0x0F);
        if ((cell & 0x70) == 0)
        {
            Mem[Prizes + x] = 0;
            DrawCard(0, x + 1);
        }
        int kind = cell & 0x0F;
        if (kind == 1)
        {
            Mem[0xE3] -= 0x10;
            Mem[0x07D8]--;
            Spend(0x2A, x);
        }
        else if (kind == 2)
        {
            Mem[0xE3]--;
            Mem[0x07D9]--;
            Spend(0x4A, x);
        }
        Snd(0x1F);
        int multiplier = Mem[0xDE];
        if (multiplier == 4 || multiplier == 8)
        {
            Mem[0x0601] = 0;
            Level.SubMode++;
        }
    }

    private void Spend(int picture, int x)
    {
        Mem[0x0623] = (byte)picture;
        Mem[0x0603] = 3;
        byte v = Mem[Prizes + x];
        if (v != 0) v -= 0x10;
        Mem[Prizes + x] = v;
        QueueCounters();
    }

    /// <summary>The turn timer: every 64 ticks the countdown picture changes; at the end the turn is lost.</summary>
    private void CountDown()
    {
        Mem[Ticks]--;
        if ((Mem[Ticks] & 0x3F) != 0) return;
        Mem[0x03FF]--;
        if ((Mem[0x03FF] & 0x80) != 0)
        {
            Level.SubMode = 0x3B;
            return;
        }
        int x = Mem[0x03FF] << 2 & 0xFF;
        Mem[0x03F7] = Bank5(0xB768 + x);
        Mem[0x03F8] = Bank5(0xB769 + x);
        Mem[0x03FD] = Bank5(0xB76A + x);
        Mem[0x03FE] = Bank5(0xB76B + x);
        Job(0x0A);
    }

    /// <summary>The held Select button slides the figure right, otherwise left; its position decides the cursor sprite's state bits.</summary>
    private void MoveSelection()
    {
        if ((Mem[0x67] & 0x20) != 0) SlideRight();
        else SlideLeft();
        Mem[0x0601] = (byte)(Mem[0x62] == 0x10 ? Mem[0x0601] | 2 : Mem[0x0601] & 1);
    }

    private void TakeCard()
    {
        Snd(0x1F);
        int y = (Mem[Cursor] - 1) & 0xFF;
        Mem[ChosenCell] = (byte)y;
        byte a = Mem[Prizes + y];
        Mem[ChosenCard] = a;
        Mem[ValueA] = Bank5(0xBE6D + a);
        Mem[Prizes + y] = 0;
        DrawCard(a, 0);
        Level.SubMode++;
    }

    // ---- Comparing the two values.

    /// <summary>The multiplier's scaling of the first value: 1 doubles it, 2 triples it.</summary>
    private int Scaled()
    {
        int a = Mem[ValueA] & 0x0F;
        int x = Mem[0xDE];
        int t = a;
        if (x == 1) t = a << 1 & 0xFF;
        if (x == 2) t = (a << 1 & 0xFF) + a & 0xFF;
        return t;
    }

    /// <summary>How far apart the second value and the scaled first value are.</summary>
    private int Difference()
    {
        int t = Scaled();
        int other = Mem[ValueB] & 0x0F;
        return other >= t ? other - t : t - other;
    }

    private void Compare()
    {
        Mem[Ticks] = 0;
        if (Mem[0xDE] == 4)
        {
            Level.SubMode = 0x43;
            return;
        }
        Mem[0x060F] = 3;
        Mem[0x061F] = 0x80;
        Mem[0x062F] = 0xA8;
        Mem[0x063F] = 0xB0;
        Mem[0x064F] = 0;
        int t = Scaled();
        int other = Mem[ValueB] & 0x0F;
        int v = 0;
        if (other != t) v = other < t ? 0x80 : 0x40;
        Mem[Verdict] = (byte)v;
        if (v != 0) Snd(0x1C);
        Level.SubMode++;
    }

    private void SpinUp()
    {
        Mem[0x064F]++;
        int a = Mem[0x064F];
        if (a == 0x10) Mem[0x063F]++;
        if (a == 0x28) Mem[0x063F]--;
        if (a >= 0x30) Level.SubMode++;
    }

    private void SpinSetUp()
    {
        if (Mem[Verdict] == 0) Mem[0x060F] = 0;
        Mem[0x063F] = Bank5(0xB893 + Difference());
        Mem[0x064F] = 0x0A;
        Level.SubMode++;
    }

    /// <summary>The spinning object's path: slot 1 of the table moves up and down by a step count that depends on its phase.</summary>
    private void Spin()
    {
        if ((Mem[Verdict] & 0x80) == 0) Mem[0x061F]++;
        else Mem[0x061F]--;
        int a = Mem[0x064F];
        if (a >= 0x38)
        {
            Mem[0x060F] = 0;
            Level.SubMode++;
            return;
        }
        a &= 0x1F;
        if (a < 0x10)
        {
            if (a == 0x0F)
            {
                a = (Mem[0x062F] + 6) & 0xFF;
                Mem[0x062F] = (byte)a;
            }
            if (a is 4 or 6 or 8 or 9 or 0x0A or 0x0B or 0x0C) Mem[0x062F]++;
            else if (a is 0x0D or 0x0E)
            {
                Mem[0x062F]++;
                Mem[0x062F]++;
            }
        }
        else
        {
            if (a == 0x11)
            {
                a = (Mem[0x062F] - 6) & 0xFF;
                Mem[0x062F] = (byte)a;
            }
            if (a is 0x1C or 0x1A or 0x18 or 0x17 or 0x16 or 0x15 or 0x14) Mem[0x062F]--;
            else if (a is 0x13 or 0x12)
            {
                Mem[0x062F]--;
                Mem[0x062F]--;
            }
        }
        Mem[0x064F]++;
        Mem[Ticks] = 0;
    }

    private void ShowVerdict()
    {
        int v = Mem[Verdict];
        int x, y;
        if ((v & 0x80) != 0)
        {
            x = 0x92;
            y = 0xA6;
        }
        else if ((v & 0x40) != 0)
        {
            x = 0x96;
            y = 0xA2;
        }
        else
        {
            Level.SubMode++;
            return;
        }
        if ((Level.FrameCounter & 8) == 0)
        {
            x++;
            y++;
        }
        Mem[0x063D] = (byte)y;
        Mem[0x0630] = (byte)x;
        Mem[Ticks]++;
        if ((Mem[Ticks] & 0x80) != 0) Level.SubMode++;
    }

    private void ApplyVerdict()
    {
        Level.SubMode = 0x29;
        int v = Mem[Verdict];
        if (v == 0)
        {
            Mem[Streak] = 0;
            return;
        }
        int next, sound;
        if ((v & 0x80) != 0)
        {
            Mem[Streak] = (Mem[Streak] & 0x80) != 0 ? (byte)(Mem[Streak] + 1) : (byte)0x80;
            next = 0x2B;
            sound = 0x0D;
        }
        else
        {
            Mem[Streak] = (Mem[Streak] & 0x40) != 0 ? (byte)(Mem[Streak] + 1) : (byte)0x40;
            next = 0x2D;
            sound = 0x0E;
        }
        Level.SubMode = (byte)next;
        Snd(sound);
    }

    // ---- The result of a turn.

    /// <summary>Marks one card of the left board (rows A-C) as taken: the first value $1E found from the end of each row.</summary>
    private void TakeFromLeft() => MarkFirst(RowA, RowB, RowC);
    private void TakeFromRight() => MarkFirst(RowD, RowE, RowF);

    private void MarkFirst(int first, int second, int third)
    {
        foreach (int row in new[] { first, second, third })
            for (int x = 7; x >= 1; x--)
                if (Mem[row + x] == 0x1E)
                {
                    Mem[row + x] = 0x1F;
                    return;
                }
    }

    private void ScoreLeft()
    {
        byte y = (byte)Difference();
        do
        {
            TakeFromLeft();
            Mem[0xED]++;
            Mem[LeftCount]--;
            if (Mem[LeftCount] == 0)
            {
                Job(0x25);
                Level.SubMode = 0x31;
                return;
            }
        } while (--y != 0);
        Job(0x25);
        StreakMessage(0x0A);
    }

    private void ScoreRight()
    {
        byte y = (byte)Difference();
        do
        {
            TakeFromRight();
            Mem[0xEE]++;
            Mem[RightCount]--;
            if (Mem[RightCount] == 0)
            {
                Job(0x26);
                Level.SubMode = 0x34;
                return;
            }
        } while (--y != 0);
        Job(0x26);
        StreakMessage(0x0D);
    }

    /// <summary>The message after a turn depends on how often the same side has won in a row.</summary>
    private void StreakMessage(int message)
    {
        int s = Mem[Streak] & 3;
        if (s >= 1) message++;
        if (s >= 2) message++;
        StartMessage(message);
    }

    /// <summary>After a turn: a prize taken from the boards ends the contest's round, an exhausted board decides the winner.</summary>
    private void NextTurn()
    {
        int y = 0x40;
        if (Mem[0xDE] != 8)
        {
            y = 0x0D;
            int x = 0;
            while (Mem[Board + x] == 0)
            {
                if (++x >= 0x10)
                {
                    y = 0x30;
                    break;
                }
            }
        }
        Level.SubMode = (byte)y;
    }

    private void CheckBoards()
    {
        int y = 0x31;
        bool found = false;
        for (int x = 1; x != 0x14; x++)
        {
            if (x is 5 or 0x0A or 0x0F) continue;
            if (Mem[Prizes + x] != 0)
            {
                y = 0x46;
                found = true;
                break;
            }
        }
        if (!found && Mem[0xED] < Mem[0xEE]) y = 0x34;
        Level.SubMode = (byte)y;
    }

    /// <summary>The right board is used up (or the left): the tally number is raised by the left cards that remain, the contest is decided.</summary>
    private void Finish(int y)
    {
        int x = Mem[0x07A1];
        if (x == 0x1E)
        {
            Mem[0x0731] = 0x31;
            Mem[0x0737] = 0x41;
        }
        else
        {
            x = Mem[RightCount];
            do
            {
                Mem[0x0732]++;
                Mem[0x0738]++;
                x = (x - 3) & 0xFF;
            } while ((x & 0x80) == 0);
        }
        Mem[0xDC] |= 0x80;
        Mem[0xD3] = 0xFF;
        x = 0x10;
        if (Mem[0x07A1] == 0x1E) x = 0x1D;
        if (y == 0) x = 0x23;
        StartMessage(x);
    }

    /// <summary>Gives a card of the right board back (the first marked cell found in the last three rows) up to five times.</summary>
    private void TakeBackTurn()
    {
        for (int y = 0; y != 5; y++)
        {
            if (Mem[0x07A1] == 0x1E) break;
            Mem[0xEE]--;
            Mem[RightCount]++;
            GiveBack();
        }
        Job(0x26);
        Level.SubMode = 0x0D;
    }

    private void GiveBack()
    {
        foreach (int row in new[] { RowF, RowE, RowD })
            for (int x = 1; x < 7; x++)
                if (Mem[row + x] == 0x1F)
                {
                    Mem[row + x] = 0x1E;
                    return;
                }
    }

    // ---- The end.

    /// <summary>The contest is over: next mode 3 (level clear) when it was won, else the lost-game path (mode 1 with the state byte 1).</summary>
    private void EndOfContest()
    {
        int x = 1, y = 0;
        if ((Mem[0xDC] & 0x80) != 0)
        {
            x = 3;
            y = 0xF0;
        }
        else Mem[0x0320] = 1;
        Flow.NextMode = (byte)x;
        Flow.NextSubMode = (byte)y;
        Level.Mode = GameMode.Transition;
        Level.SubMode = 0;
    }

    private void LoseContest()
    {
        Mem[0x0320] = 1;
        Level.Mode = GameMode.KnockedDown;
        Level.SubMode = 2;
        Snd(6);
    }

    // ---- Drawing a card.

    /// <summary>
    /// Queues a card's 4x4 tiles and its attribute byte at the cell <paramref name="y"/> of the current board (X is the
    /// card value, or $0B for a card back); the right-hand board's cell 0 also shows the multiplier's mark.
    /// </summary>
    private void DrawCard(int x, int y)
    {
        var q = Logic.Video;
        int a = x;
        if (a >= 0x80)
        {
            a &= 0x0F;
            if (a == 8) a = 0x0A;
            if (a == 4) a = 9;
            if (a == 2) a = 8;
            if (a == 1) a = 7;
        }
        a = (a << 1) & 0xFF;
        int pointer = Bank5(0xBE78 + a) | Bank5(0xBE78 + a + 1) << 8;
        Mem[0xDA] = (byte)pointer;
        Mem[0xDB] = (byte)(pointer >> 8);
        bool right = (Mem[Half] & 0x80) != 0;
        int low = right ? Bank5(0xBAD6 + y) : Bank5(0xBAEB + y);
        int high = (right ? Bank5(0xBAB0 + y) : Bank5(0xBAC5 + y)) + 0x20 & 0xFF;
        if (y != 0 && !right) high |= 4;
        int source = 0;
        for (int row = 0; row < 4; row++)
        {
            q.Add((byte)high);
            q.Add((byte)low);
            low += 0x20;
            if (low > 0xFF) high++;
            low &= 0xFF;
            q.Add(4);
            for (int i = 0; i < 4; i++) q.Add(Bank5(pointer + source++));
        }
        if (right && y == 0)
        {
            int tile = 0, mark = 0;
            if (q[3] != 0)
            {
                int multiplier = Mem[0xDE];
                int accumulator = multiplier;
                if (multiplier == 1)
                {
                    tile = 0x3A;
                    mark = 0x32;
                    accumulator = 0x32;
                }
                if (accumulator == 2)
                {
                    tile = 0x3A;
                    mark = 0x33;
                }
            }
            q.Add(0x23);
            q.Add(0x0D);
            q.Add(2);
            q.Add((byte)tile);
            q.Add((byte)mark);
        }
        int attribute = 0x23;
        if (y != 0 && !right) attribute |= 4;
        q.Add((byte)attribute);
        q.Add(right ? Bank5(0xBAFC + y) : Bank5(0xBB11 + y));
        q.Add(1);
        q.Add(Bank5(pointer + 0x10));
        Level.VideoQueue = (byte)q.Length;
    }
}

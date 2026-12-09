using YoNoid.Core.Content;
using YoNoid.Core.Objects;
using YoNoid.Core.Player;
namespace YoNoid.Core.Game;

/// <summary>
/// Game mode 10, the pizza contest that ends levels 1, 3, 5, 7, 9, 11, 13 and 14 (fixed bank for sub-modes 0, 2 and 4,
/// PRG bank 5 for the rest; rom-notes.md, "Milestone 8 research"). Two boards of cards are dealt, a cursor moves over
/// them, and each turn compares two card values; the result changes the counters. Everything here keeps the original's
/// order; its working bytes are in <see cref="ContestState"/>.
/// What the cards and counters mean is a Hypothesis; the names below are guesses from how the bytes are used.
/// </summary>
public sealed partial class GameFlow
{
    private ContestState Bout => Scenes.Contest;

    private void Snd(int n) => World.Request((byte)n);
    private void Job(int n) => QueueJob(n);
    private ContestData Cards => Content.Contest;
    private ContestRival Rival => Cards.Rivals[Cards.RivalOfLevel[Level.Level]];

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
        O[0].Frame = 0x90;
        O[13].Frame = 0xA0;
        ContestStep();
        Logic.DeferredPaletteJobs();
    }

    /// <summary>Sub-mode 4: the fade in, and the level's contest look (sprite CHR bank, colours, the start picture).</summary>
    private void ContestFadeIn()
    {
        Level.FineX = 0x80;
        Fade();
        Flow.SplitOn = 1;
        var rival = Rival;
        Flow.SpriteChr = rival.SpriteBank;
        O[13].Frame = O[13].ScriptPos = rival.Picture;
        rival.Colours.CopyTo(Level.Palette, 0x3D);
    }

    private void ContestStep()
    {
        switch (Level.SubMode)
        {
            case 0x01: Player.Jumping = 0; Level.SubMode++; break;
            case 0x03: Level.SubMode++; break;
            case 0x05: DealRows(); break;
            case 0x06: Prepare(); break;
            case 0x07 or 0x09 or 0x0E or 0x18 or 0x39 or 0x3C: WaitForText(); break;
            case 0x08: Introduction(); break;
            case 0x0A: StartMessage(0x1A); break;
            case 0x0B or 0x3E: ContinueOnButton(); break;
            case 0x0C: RevealBoards(); break;
            case 0x0D: Bout.Power = 0; StartMessage(0x1B); break;
            case 0x0F: SlideOn(); break;
            case 0x10: DealOne(); break;
            case 0x11 or 0x1A: CursorStart(); break;
            case 0x12: CursorSweep(); break;
            case 0x13: CursorToDealt(); break;
            case 0x14: ShowDealt(); break;
            case 0x15: Bout.Half = 0; DrawCard(0, Bout.DealtCell + 1); Level.SubMode++; break;
            case 0x16 or 0x1E: SlideRepeat(); break;
            case 0x17: PrizeScreen(); break;
            case 0x19: Bout.Half = 0xFF; if (!SlideLeft()) Level.SubMode++; break;
            case 0x1B: ChooseCell(); break;
            case 0x1C: TakeCard(); break;
            case 0x1D: Bout.Half = 0xFF; DrawCard(0, Bout.ChosenCell + 1); Level.SubMode++; break;
            case 0x1F: StartMessage(9); break;
            case 0x20: O[0].Frame = 0x91; O[13].Frame = 0xA1; WaitForText(); break;
            case 0x21: Bout.Half = 0; DrawCard(0x0B, 0); Level.SubMode++; break;
            case 0x22: Bout.Half = 0xFF; DrawCard(0x0B, 0); Level.SubMode++; break;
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
            case 0x34: if (Bout.LeftUntouched) StartMessage(0x13); else Level.SubMode += 2; break;
            case 0x35: Pose(0x9A, 0xA8); WaitForText(); break;
            case 0x36: Pose(0x9A, 0xA8); StartMessage(Bout.LeftUntouched ? 0x1F : 0x12); break;
            case 0x37: Pose(0x9A, 0xA8); ContinueOnButton(); break;
            case 0x38: World.WorldFlags = 0xFE; StartMessage(0x14); break;
            case 0x3A: LoseContest(); break;
            case 0x3B: StartMessage(0x15); break;
            case 0x3D: StartMessage(0x16); break;
            case 0x3F: Level.SubMode = 0x38; break;
            case 0x40: World.ItemCounter &= 0xF7; Bout.Power = 0; StartMessage(0x1C); break;
            case 0x41: Fidget(0x9E, 0xAE); break;
            case 0x42: TakeBackTurn(); break;
            case 0x43: Bout.Streak = 0; World.ItemCounter &= 0x7F; StartMessage(7); break;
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
        var text = Scenes.Text;
        if (text.Typing)
        {
            text.WaitFrames = 0;
            return;
        }
        text.WaitFrames++;
        if (text.WaitFrames >= 0x20)
        {
            Scenes.Pressed |= Buttons.A;
            ContinueOnButton();
        }
    }

    /// <summary>Moves on when the message has been typed and A is newly pressed.</summary>
    private void ContinueOnButton()
    {
        if (Scenes.Text.Typing) return;
        if ((Scenes.Pressed & Buttons.A) != 0) Level.SubMode++;
    }

    /// <summary>The figure's picture by the frame counter (two pictures alternate every 16 frames), in slots 0 and 13.</summary>
    private void Pose(int slot0, int slot13)
    {
        if ((Level.FrameCounter & 0x10) == 0)
        {
            slot0++;
            slot13++;
        }
        O[13].Frame = (byte)slot13;
        O[0].Frame = (byte)slot0;
    }

    /// <summary>Like <see cref="Pose"/> but alternating every 8 frames, for the two fidgeting figures.</summary>
    private void Fidget(int slot0, int slot13)
    {
        if ((Level.FrameCounter & 8) == 0)
        {
            slot0++;
            slot13++;
        }
        O[13].Frame = (byte)slot13;
        O[0].Frame = (byte)slot0;
        WaitForText();
    }

    // ---- Dealing.

    /// <summary>Resets the counters, fills the six rows of seven cells and queues the boards; then takes some cards out by level.</summary>
    private void DealRows()
    {
        Bout.LeftCount = Bout.RightCount = 0x12;
        Bout.LeftTaken = Bout.RightTaken = 0;
        for (int y = 0; y < 7; y++)
        {
            byte v = Cards.BoardRow[y];
            foreach (int row in new[] { ContestState.RowA, ContestState.RowB, ContestState.RowC, ContestState.RowD, ContestState.RowE, ContestState.RowF }) Bout.Cards[row + y] = v;
        }
        Job(0x26);
        for (int count = Cards.CardsRemoved[Level.Level]; count != 0; count--)
        {
            RemoveCard();
            Bout.LeftCount--;
        }
        Job(0x25);
        Player.Jumping = 0;
        Level.SubMode++;
    }

    /// <summary>Takes one card out of the left board: the first filled cell (1-6) of the third row, else the second, else the first.</summary>
    private void RemoveCard()
    {
        foreach (int row in new[] { ContestState.RowC, ContestState.RowB, ContestState.RowA })
            for (int x = 1; x < 7; x++)
                if (Bout.Cards[row + x] != 0)
                {
                    Bout.Cards[row + x] = 0;
                    return;
                }
    }

    /// <summary>Picks the two sets of cards (from tables by level and by the score digits) and the starting prizes.</summary>
    private void Prepare()
    {
        Level.FineX = 0x80;
        Scenes.Progress = 1;
        Bout.Half = 0;
        Bout.Streak = 0;
        int x = (World.TimerTiles[3] & 1) != 0 ? 1 : 0;
        int a = Cards.DealOfLevel[Level.Level];
        if (x == 1) a += 0x10;
        int y = (a + (World.StatusTiles[StatusBar.ScoreTop + 4] & 0x0F)) & 0xFF;
        for (x = 0; x < 0x10; x++)
        {
            Bout.Board[x] = Cards.Deals[y >> 4][y & 0x0F];
            y = (y & 0x0F) == 0x0F ? y & 0xF0 : y + 1;
        }
        x = (World.StatusTiles[StatusBar.ScoreTop + 3] & 1) != 0 ? 1 : 0;
        Cards.PlayerCards[(Level.Level >= 8 ? 2 : 0) + x].CopyTo(Bout.Prizes, 0);
        Bout.DoubleDigit = Bout.TripleDigit = 0x30;
        byte items = World.ItemCounter;
        if ((items & 0x80) != 0) Bout.Prizes[10] = 0x84;
        if ((items & 0x08) != 0) Bout.Prizes[15] = 0x88;
        if ((items & 0x70) != 0)
        {
            int v = items & 0x70;
            Bout.Prizes[0] = (byte)(((v - 0x10) | 0x80) | 1);
            Bout.DoubleDigit = (byte)(v >> 4 | 0x30);
        }
        if ((items & 0x07) != 0)
        {
            int v = items & 0x07;
            Bout.Prizes[5] = (byte)((((v << 4) & 0xFF) - 0x10 | 0x80) | 2);
            Bout.TripleDigit = (byte)(v | 0x30);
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
            byte a = Cards.CounterWrites[y];
            if (a == 0xFE)
            {
                if (Bout.DoubleDigit == 0x30)
                {
                    q[q.Length - 1] = 0;
                    a = 0;
                }
                else a = Bout.DoubleDigit;
            }
            else if (a == 0xFF)
            {
                if (Bout.TripleDigit == 0x30)
                {
                    q[q.Length - 1] = 0;
                    a = 0;
                }
                else a = Bout.TripleDigit;
            }
            q.Add(a);
        }
        Level.VideoQueue = (byte)q.Length;
        O[3].X = 0x1F;
        O[3].Frame = 0x80;
    }

    private void Introduction()
    {
        if (Level.Level == 0x0E) StartMessage(6);
        else Level.SubMode += 2;
    }

    /// <summary>Turns the cards of both boards face up one by one (the right-hand board after the left-hand one).</summary>
    private void RevealBoards()
    {
        int y = Scenes.Progress;
        int x = (Bout.Half & 0x80) != 0 ? Bout.Prizes[y - 1] : Bout.Board[y - 1];
        DrawCard(x, y);
        Scenes.Progress++;
        if (Scenes.Progress == 0x15)
        {
            Level.SubMode++;
            return;
        }
        if (Scenes.Progress == 0x11 && (Bout.Half & 0x80) == 0)
        {
            Scenes.Progress = 1;
            Bout.Half = 0xFF;
        }
    }

    // ---- The sliding figure (the horizontal scroll register is reused as its position).

    private bool SlideRight()
    {
        int a = Level.FineX;
        if (a >= 0xF0) return false;
        Level.FineX = (byte)(a + 8);
        return true;
    }

    private bool SlideLeft()
    {
        int a = Level.FineX;
        if (a < 0x11) return false;
        Level.FineX = (byte)(a - 8);
        return true;
    }

    private void SlideOn()
    {
        if (!SlideRight()) Level.SubMode++;
    }

    private void SlideRepeat()
    {
        bool moved;
        if ((Level.FineX & 0x80) == 0) moved = SlideRight();
        else if (Level.FineX == 0x80) moved = false;
        else moved = SlideLeft();
        if (!moved) Level.SubMode++;
    }

    // ---- The turn.

    /// <summary>Takes a card from the dealt cards, starting at a place picked from a free-running counter.</summary>
    private void DealOne()
    {
        Bout.Half = 0;
        int y = World.TimerTick & 0x0F;
        byte a;
        while ((a = Bout.Board[y]) == 0)
        {
            y++;
            if (y == 0x10) y = 0;
        }
        Bout.DealtCard = a;
        Bout.ValueB = Cards.CardValues[a];
        Bout.DealtCell = (byte)y;
        Bout.Board[y] = 0;
        Level.SubMode++;
    }

    private void CursorStart()
    {
        Bout.Half = 0xFF;
        Bout.Ticks = 0;
        Bout.Cursor = 1;
        O[1].Show();
        O[1].Frame = 0x81;
        PlaceCursor();
        Level.SubMode++;
    }

    private void PlaceCursor()
    {
        int x = Bout.Cursor;
        var cell = (Bout.Half & 0x80) != 0 ? Cards.PlayerCells[x] : Cards.RivalCells[x];
        O[1].Y = cell.CursorY;
        O[1].X = cell.CursorX;
    }

    private void CursorSweep()
    {
        Bout.Half = 0;
        if ((Level.FrameCounter & 3) != 0) return;
        if (Bout.Cursor == 0x11)
        {
            Bout.Cursor = 1;
            Level.SubMode++;
            return;
        }
        Bout.Cursor++;
        PlaceCursor();
        Snd(0x11);
    }

    private void CursorToDealt()
    {
        if ((Level.FrameCounter & 7) != 0) return;
        int a = (Bout.Cursor - 1) & 0xFF;
        if (a == Bout.DealtCell)
        {
            Level.SubMode++;
            return;
        }
        if (a == 0x10) Bout.Cursor = 0;
        else Bout.Cursor++;
        PlaceCursor();
        Snd(0x11);
    }

    private void ShowDealt()
    {
        Snd(0x1F);
        O[1].Clear();
        DrawCard(Bout.DealtCard, 0);
        Level.SubMode++;
    }

    private void PrizeScreen()
    {
        Bout.Countdown = 8;
        Bout.CountdownTiles[0] = 2;
        Bout.CountdownTiles[3] = 2;
        Bout.CountdownTiles[1] = 0xF0;
        Bout.CountdownTiles[2] = 0xF1;
        Bout.CountdownTiles[4] = 0xF2;
        Bout.CountdownTiles[5] = 0xF3;
        Job(0x0A);
        StartMessage(8);
    }

    /// <summary>
    /// The player's turn: the turn timer runs, the cursor moves with the pad (the original keeps shifting one register
    /// through the four direction tests, which a refused move leaves holding another value) and A picks the cell.
    /// </summary>
    private void ChooseCell()
    {
        Bout.Half = 0xFF;
        CountDown();
        MoveSelection();
        int x = Bout.Cursor;
        int a = (int)Scenes.Pressed;
        bool moved = false;
        bool carry = (a & 1) != 0;
        a >>= 1;
        if (carry)
        {
            a = O[1].X;
            if (a != 0x90)
            {
                Bout.Cursor++;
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
                a = O[1].X;
                if (a != 0x10)
                {
                    Bout.Cursor--;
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
                if (O[1].Y != 0x84)
                {
                    Bout.Cursor = (byte)(x + 5);
                    moved = true;
                }
            }
            else
            {
                carry = (a & 1) != 0;
                a >>= 1;
                if (carry && O[1].Y != 0x24)
                {
                    Bout.Cursor = (byte)(x - 5);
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
        if ((Scenes.Pressed & Buttons.A) == 0) return;
        if (!O[1].IsShown) return;
        x = (x - 1) & 0xFF;
        byte cell = Bout.Prizes[x];
        if (cell == 0)
        {
            Snd(0x0E);
            return;
        }
        if (cell < 0x80)
        {
            O[1].Clear();
            O[3].Clear();
            Level.SubMode++;
            return;
        }
        if (Bout.Power != 0)
        {
            Snd(0x0E);
            return;
        }
        Bout.Power = (byte)(cell & 0x0F);
        if ((cell & 0x70) == 0)
        {
            Bout.Prizes[x] = 0;
            DrawCard(0, x + 1);
        }
        int kind = cell & 0x0F;
        if (kind == 1)
        {
            World.ItemCounter -= 0x10;
            Bout.DoubleDigit--;
            Spend(0x2A, x);
        }
        else if (kind == 2)
        {
            World.ItemCounter--;
            Bout.TripleDigit--;
            Spend(0x4A, x);
        }
        Snd(0x1F);
        int multiplier = Bout.Power;
        if (multiplier == 4 || multiplier == 8)
        {
            O[1].Clear();
            Level.SubMode++;
        }
    }

    private void Spend(int picture, int x)
    {
        O[3].Y = (byte)picture;
        O[3].Show();
        byte v = Bout.Prizes[x];
        if (v != 0) v -= 0x10;
        Bout.Prizes[x] = v;
        QueueCounters();
    }

    /// <summary>The turn timer: every 64 ticks the countdown picture changes; at the end the turn is lost.</summary>
    private void CountDown()
    {
        Bout.Ticks--;
        if ((Bout.Ticks & 0x3F) != 0) return;
        Bout.Countdown--;
        if ((Bout.Countdown & 0x80) != 0)
        {
            Level.SubMode = 0x3B;
            return;
        }
        var tiles = Cards.Countdown[Bout.Countdown];
        Bout.CountdownTiles[1] = tiles[0];
        Bout.CountdownTiles[2] = tiles[1];
        Bout.CountdownTiles[4] = tiles[2];
        Bout.CountdownTiles[5] = tiles[3];
        Job(0x0A);
    }

    /// <summary>The held Select button slides the figure right, otherwise left; its position decides the cursor sprite's state bits.</summary>
    private void MoveSelection()
    {
        if ((Scenes.Held & Buttons.Select) != 0) SlideRight();
        else SlideLeft();
        O[1].ClassicFlags = (byte)(Level.FineX == 0x10 ? O[1].ClassicFlags | 2 : O[1].ClassicFlags & 1);
    }

    private void TakeCard()
    {
        Snd(0x1F);
        int y = (Bout.Cursor - 1) & 0xFF;
        Bout.ChosenCell = (byte)y;
        byte a = Bout.Prizes[y];
        Bout.ChosenCard = a;
        Bout.ValueA = Cards.CardValues[a];
        Bout.Prizes[y] = 0;
        DrawCard(a, 0);
        Level.SubMode++;
    }

    // ---- Comparing the two values.

    /// <summary>The multiplier's scaling of the first value: 1 doubles it, 2 triples it.</summary>
    private int Scaled()
    {
        int a = Bout.ValueA & 0x0F;
        int x = Bout.Power;
        int t = a;
        if (x == 1) t = a << 1 & 0xFF;
        if (x == 2) t = (a << 1 & 0xFF) + a & 0xFF;
        return t;
    }

    /// <summary>How far apart the second value and the scaled first value are.</summary>
    private int Difference()
    {
        int t = Scaled();
        int other = Bout.ValueB & 0x0F;
        return other >= t ? other - t : t - other;
    }

    private void Compare()
    {
        Bout.Ticks = 0;
        if (Bout.Power == 4)
        {
            Level.SubMode = 0x43;
            return;
        }
        O[15].Show();
        O[15].X = 0x80;
        O[15].Y = 0xA8;
        O[15].Frame = 0xB0;
        O[15].Script = 0;
        int t = Scaled();
        int other = Bout.ValueB & 0x0F;
        int v = 0;
        if (other != t) v = other < t ? 0x80 : 0x40;
        Bout.Verdict = (byte)v;
        if (v != 0) Snd(0x1C);
        Level.SubMode++;
    }

    private void SpinUp()
    {
        O[15].Script++;
        int a = O[15].Script;
        if (a == 0x10) O[15].Frame = (byte)(O[15].Frame + 1);
        if (a == 0x28) O[15].Frame = (byte)(O[15].Frame - 1);
        if (a >= 0x30) Level.SubMode++;
    }

    private void SpinSetUp()
    {
        if (Bout.Verdict == 0) O[15].Clear();
        O[15].Frame = Cards.DifferencePictures[Difference()];
        O[15].Script = 0x0A;
        Level.SubMode++;
    }

    /// <summary>The spinning object's path: slot 1 of the table moves up and down by a step count that depends on its phase.</summary>
    private void Spin()
    {
        if ((Bout.Verdict & 0x80) == 0) O[15].X++;
        else O[15].X--;
        int a = O[15].Script;
        if (a >= 0x38)
        {
            O[15].Clear();
            Level.SubMode++;
            return;
        }
        a &= 0x1F;
        if (a < 0x10)
        {
            if (a == 0x0F)
            {
                a = (O[15].Y + 6) & 0xFF;
                O[15].Y = (byte)a;
            }
            if (a is 4 or 6 or 8 or 9 or 0x0A or 0x0B or 0x0C) O[15].Y++;
            else if (a is 0x0D or 0x0E)
            {
                O[15].Y++;
                O[15].Y++;
            }
        }
        else
        {
            if (a == 0x11)
            {
                a = (O[15].Y - 6) & 0xFF;
                O[15].Y = (byte)a;
            }
            if (a is 0x1C or 0x1A or 0x18 or 0x17 or 0x16 or 0x15 or 0x14) O[15].Y--;
            else if (a is 0x13 or 0x12)
            {
                O[15].Y--;
                O[15].Y--;
            }
        }
        O[15].Script++;
        Bout.Ticks = 0;
    }

    private void ShowVerdict()
    {
        int v = Bout.Verdict;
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
        O[13].Frame = (byte)y;
        O[0].Frame = (byte)x;
        Bout.Ticks++;
        if ((Bout.Ticks & 0x80) != 0) Level.SubMode++;
    }

    private void ApplyVerdict()
    {
        Level.SubMode = 0x29;
        int v = Bout.Verdict;
        if (v == 0)
        {
            Bout.Streak = 0;
            return;
        }
        int next, sound;
        if ((v & 0x80) != 0)
        {
            Bout.Streak = (Bout.Streak & 0x80) != 0 ? (byte)(Bout.Streak + 1) : (byte)0x80;
            next = 0x2B;
            sound = 0x0D;
        }
        else
        {
            Bout.Streak = (Bout.Streak & 0x40) != 0 ? (byte)(Bout.Streak + 1) : (byte)0x40;
            next = 0x2D;
            sound = 0x0E;
        }
        Level.SubMode = (byte)next;
        Snd(sound);
    }

    // ---- The result of a turn.

    /// <summary>Marks one card of the left board (rows A-C) as taken: the first value $1E found from the end of each row.</summary>
    private void TakeFromLeft() => MarkFirst(ContestState.RowA, ContestState.RowB, ContestState.RowC);
    private void TakeFromRight() => MarkFirst(ContestState.RowD, ContestState.RowE, ContestState.RowF);

    private void MarkFirst(int first, int second, int third)
    {
        foreach (int row in new[] { first, second, third })
            for (int x = 7; x >= 1; x--)
                if (Bout.Cards[row + x] == 0x1E)
                {
                    Bout.Cards[row + x] = 0x1F;
                    return;
                }
    }

    private void ScoreLeft()
    {
        byte y = (byte)Difference();
        do
        {
            TakeFromLeft();
            Bout.LeftTaken++;
            Bout.LeftCount--;
            if (Bout.LeftCount == 0)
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
            Bout.RightTaken++;
            Bout.RightCount--;
            if (Bout.RightCount == 0)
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
        int s = Bout.Streak & 3;
        if (s >= 1) message++;
        if (s >= 2) message++;
        StartMessage(message);
    }

    /// <summary>After a turn: a prize taken from the boards ends the contest's round, an exhausted board decides the winner.</summary>
    private void NextTurn()
    {
        int y = 0x40;
        if (Bout.Power != 8)
        {
            y = 0x0D;
            int x = 0;
            while (Bout.Board[x] == 0)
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
            if (Bout.Prizes[x] != 0)
            {
                y = 0x46;
                found = true;
                break;
            }
        }
        if (!found && Bout.LeftTaken < Bout.RightTaken) y = 0x34;
        Level.SubMode = (byte)y;
    }

    /// <summary>The right board is used up (or the left): the tally number is raised by the left cards that remain, the contest is decided.</summary>
    private void Finish(int y)
    {
        int x;
        if (Bout.RightUntouched)
        {
            World.TallyTiles[1] = 0x31;
            World.TallyTiles[7] = 0x41;
        }
        else
        {
            x = Bout.RightCount;
            do
            {
                World.TallyTiles[2]++;
                World.TallyTiles[8]++;
                x = (x - 3) & 0xFF;
            } while ((x & 0x80) == 0);
        }
        Variant |= 0x80;
        World.WorldFlags = 0xFF;
        x = 0x10;
        if (Bout.RightUntouched) x = 0x1D;
        if (y == 0) x = 0x23;
        StartMessage(x);
    }

    /// <summary>Gives a card of the right board back (the first marked cell found in the last three rows) up to five times.</summary>
    private void TakeBackTurn()
    {
        for (int y = 0; y != 5; y++)
        {
            if (Bout.RightUntouched) break;
            Bout.RightTaken--;
            Bout.RightCount++;
            GiveBack();
        }
        Job(0x26);
        Level.SubMode = 0x0D;
    }

    private void GiveBack()
    {
        foreach (int row in new[] { ContestState.RowF, ContestState.RowE, ContestState.RowD })
            for (int x = 1; x < 7; x++)
                if (Bout.Cards[row + x] == 0x1F)
                {
                    Bout.Cards[row + x] = 0x1E;
                    return;
                }
    }

    // ---- The end.

    /// <summary>The contest is over: next mode 3 (level clear) when it was won, else the lost-game path (mode 1 with the state byte 1).</summary>
    private void EndOfContest()
    {
        int x = 1, y = 0;
        if ((Variant & 0x80) != 0)
        {
            x = 3;
            y = 0xF0;
        }
        else Flow.PlayerState = 1;
        Flow.NextMode = (byte)x;
        Flow.NextSubMode = (byte)y;
        Level.Mode = GameMode.Transition;
        Level.SubMode = 0;
    }

    private void LoseContest()
    {
        Flow.PlayerState = 1;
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
        var picture = Cards.CardPictures[a];
        Bout.PictureLow = (byte)picture.ClassicAddress;
        Bout.PictureHigh = (byte)(picture.ClassicAddress >> 8);
        bool right = (Bout.Half & 0x80) != 0;
        var cell = right ? Cards.PlayerCells[y] : Cards.RivalCells[y];
        int low = cell.Low;
        int high = cell.High + 0x20 & 0xFF;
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
            for (int i = 0; i < 4; i++) q.Add(picture.Tiles[source++]);
        }
        if (right && y == 0)
        {
            int tile = 0, mark = 0;
            if (q[3] != 0)
            {
                int multiplier = Bout.Power;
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
        q.Add(cell.ColoursLow);
        q.Add(1);
        q.Add(picture.Colours);
        Level.VideoQueue = (byte)q.Length;
    }
}

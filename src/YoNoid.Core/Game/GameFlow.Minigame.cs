using YoNoid.Core.Player;
namespace YoNoid.Core.Game;

/// <summary>
/// The hidden minigame of item $F0 (levels 2, 6, 7 and 9; rom-notes.md, "After N10: item $F0"): mode 3's sub-modes
/// below $F0 (PRG bank 5 entry 1; sub-mode 4 is the fixed bank's screen 4) lead into the whack-a-mole game (mode 4)
/// and back. The variant ($00DC, 1-4) comes from a per-level table and picks the pictures, the palette, screen 2's
/// background and the goal.
/// </summary>
public sealed partial class GameFlow
{
    /// <summary>
    /// $00DC: the minigame's variant 1-4; bit 7 set once it has been played. The contest sets bit 7 when it is won. The byte
    /// is the level code's <see cref="LevelState.StandStill"/>, which carries it through the transitions between the modes.
    /// </summary>
    private byte Variant { get => Level.StandStill; set => Level.StandStill = value; }

    /// <summary>Mode 3 below $F0, every frame (bank 5's table of 19 handlers).</summary>
    private void MinigameSequence()
    {
        switch (Level.SubMode)
        {
            case 0:
                Level.FrameCounter = 0;
                SavedColours(0);
                Level.SubMode++;
                break;
            case 1: Flash(); break;
            case 2: CloseIris(); break;
            case 3:
                Level.Mode = GameMode.Transition;
                Level.SubMode = 0;
                Scenes.Progress = 0;
                Flow.NextMode = 3;
                Flow.NextSubMode = 4;
                break;
            case 5: Intro(); break;
            case 6: StartMessage(1); break;
            case 9: StartMessage(2); break;
            case 0x0B: StartMessage(3); break;
            case 0x0D: StartMessage(4); break;
            case 0x10: StartMessage(5); break;
            case 7 or 0x0A or 0x0C or 0x0E or 0x11: ContinueOnButton(); break;
            case 8 or 0x0F: EndOfContest(); break;   // (the same bank 5 routine as the contest's end)
            case 0x12: LoseContest(); break;
            default: throw new NotSupportedException($"Mode 3 sub-mode ${Level.SubMode:X2} is not ported.");
        }
    }

    /// <summary>The sprite colours: 0 saves them ($0180 → $01A0), 1 brightens them, 2 puts the saved ones back.</summary>
    private void SavedColours(int how)
    {
        var colours = Level.Palette.AsSpan(0, 0x10);
        var saved = Level.Palette.AsSpan(0x20, 0x10);
        for (int x = 0; x < 0x10; x++)
        {
            if (how == 0) saved[x] = colours[x];
            if (how == 2) colours[x] = saved[x];
            if (how == 1)
            {
                byte c = colours[x];
                if (c == 0x0F) continue;
                colours[x] = c >= 0x10 ? (byte)0x20 : (byte)(c + 0x20);
            }
        }
    }

    private void QueueBackgroundColours()
    {
        Logic.Jobs!.QueuePalette(Logic.Video, 0, 0x10);
        Level.VideoQueue = (byte)Logic.Video.Length;
    }

    /// <summary>Sub-mode 1: two flashes (frames 10 and 20, with a nudge of the scroll), then the closing box is prepared.</summary>
    private void Flash()
    {
        byte fc = Level.FrameCounter;
        if (fc is 0x0A or 0x14)
        {
            NudgeScroll();
            SavedColours(1);
            QueueBackgroundColours();
            return;
        }
        if (fc == 0x0F)
        {
            SavedColours(2);
            QueueBackgroundColours();
            return;
        }
        if (fc != 0x19) return;
        Snd(0);
        Snd(0x2E);
        Level.SubMode++;
        var box = Scenes.ClosingBox;
        box.NextColumns = box.Columns = 0x1F;
        box.NextRows = box.Rows = 0x18;
        box.Tile = 0xA0;
        for (int c = 0; c < 4; c++)
        {
            box.X[c] = Content.Minigame.BoxCorners[c][0];
            box.Y[c] = Content.Minigame.BoxCorners[c][1];
        }
        O[1].X = 4;
        O[1].Y = 0xD0;
        O[1].Frame = 0x52;
        O[1].Show();
        for (int y = 7; y < 0x10; y++)
            if ((O[y].Frame & 0xF0) != 0x70) O[y].Clear();
        SavedColours(2);
        QueueBackgroundColours();
    }

    /// <summary>Moves the horizontal fine scroll to the next multiple of 8 (or by 2), as the flashes do.</summary>
    private void NudgeScroll()
    {
        byte x = Level.FineX;
        int a = x & 7;
        if (a >= 4)
        {
            if ((a & 3) < 2)
            {
                Level.FineX = (byte)(x | 2);
                return;
            }
            Level.FineX = (byte)(x + 8);
        }
        else if ((a & 3) >= 2)
        {
            Level.FineX = (byte)(x & 0xFD);
            return;
        }
        Level.FineX &= 0xF8;
    }

    /// <summary>
    /// Sub-mode 2: a box closes in on the screen, its four corners written straight to the start of the video queue
    /// every frame (not counted, like the text box). At its end the variant is set from the level.
    /// </summary>
    private void CloseIris()
    {
        var queue = Logic.Video;
        var box = Scenes.ClosingBox;
        for (int c = 0; c < 4; c++)
        {
            var (high, low) = IrisAddress(box.X[c], box.Y[c]);
            int x = Content.Minigame.BoxQueuePlaces[c];
            queue[x] = high;
            queue[x + 1] = low;
            if (x is 5 or 0)
            {
                if (x == 0) queue[1] = (byte)(low - 0x20);
                queue[x + 4] = box.Tile;
                box.Tile = 0;
                queue[x + 2] = 2;
            }
            else queue[x + 2] = 1;
            queue[x + 3] = 0;
        }
        queue[0x12] = 0;
        MoveIris();
    }

    /// <summary>A screen position (x, y) as a video queue address with the scroll applied (bank 5 $AA50).</summary>
    private (byte High, byte Low) IrisAddress(byte px, byte py)
    {
        int x = Level.PpuCtrl & 1;
        int a = px + Level.FineX;
        if (a > 0xFF) x++;
        byte column = (byte)((byte)a >> 3);
        byte four = 0;
        py++;
        a = py + Level.FineY;
        if (a > 0xFF || a >= 0xF0) a = (byte)(a - 0xF0);
        a &= 0xF8;
        a <<= 1;
        four = (byte)(four << 1 | (a >> 8));
        a = (byte)a << 1;
        four = (byte)(four << 1 | (a >> 8));
        a = (byte)a + column;
        int carry = a >> 8;
        byte low = (byte)a;
        byte high = (byte)(Content.Minigame.PageHigh[x] + four + carry);
        return (high, low);
    }

    private void MoveIris()
    {
        var box = Scenes.ClosingBox;
        if (--box.Columns != 0)
        {
            box.X[0] += 8;
            box.X[2] -= 8;
            if (--box.Rows == 0)
            {
                Logic.Video[0x0A] = 0;
                box.Rows = 1;
                return;
            }
            box.Y[3] += 8;
            box.Y[1] -= 8;
            return;
        }
        box.X[0] = box.X[3];
        box.X[2] = box.X[1];
        box.Y[3] = box.Y[2];
        box.Y[1] = box.Y[0];
        box.Y[0] -= 0x10;
        box.Y[2] += 0x10;
        box.X[3] += 8;
        box.X[1] -= 8;
        box.NextRows -= 2;
        box.Rows = box.NextRows;
        box.NextColumns -= 2;
        box.Columns = box.NextColumns;
        if (box.NextColumns != 0x11) return;
        Level.SubMode++;
        Variant = Content.Minigame.VariantOfLevel[Level.Level];
    }

    // ---- Sub-mode 5: the variant's intro before the game, the result after it.

    private void Intro()
    {
        Level.SwayRestart = 0xFF;
        if ((Variant & 0x80) != 0)
        {
            Result();
            return;
        }
        World.WorldFlags = 2;
        if ((Level.FrameCounter & 1) != 0) Scenes.Progress++;
        switch (Variant)
        {
            case 1: IntroOne(); break;
            case 2: IntroTwo(); break;
            case 3: IntroThree(); break;
            case 4: IntroFour(); break;
            default: Result(); break;   // (variant 0: the table's first entry is the result code)
        }
    }

    /// <summary>After the game: three result figures (slots 13-15), the variant's pictures, then on to the texts.</summary>
    private void Result()
    {
        O[1].Clear();
        Flow.PaletteNumber = (byte)(((Variant & 0x7F) - 1) | 0x90);
        O[0].Clear();
        for (int i = 0; i < 3; i++)
        {
            O[13 + i].ClassicFlags = Content.Minigame.ResultFigures[i][0];
            O[13 + i].X = Content.Minigame.ResultFigures[i][1];
            O[13 + i].Y = Content.Minigame.ResultFigures[i][2];
        }
        int v = (Variant & 0x7F) - 1;
        if (v == 3)
        {
            O[13].Clear();
            O[15].Clear();
        }
        byte picture = Content.Minigame.ResultPictures[v];
        O[13].Frame = picture;
        O[14].Frame = (byte)(picture + 1);
        O[15].Frame = (byte)(picture + 2);
        Level.Mode = GameMode.Transition;
        Level.SubMode = 2;
        Flow.NextMode = 3;
        Flow.NextSubMode = World.WorldFlags == 0xFE ? (byte)0x10 : (byte)0x0D;
    }

    /// <summary>The intro is over: the screen fades to the variant's palette, then the first text.</summary>
    private void EndIntro()
    {
        Flow.PaletteNumber = (byte)((Variant - 1) | 0x90);
        Level.Mode = GameMode.Transition;
        Level.SubMode = 2;
        Flow.NextMode = 3;
        Flow.NextSubMode = 6;
    }

    /// <summary>An intro figure in slot <paramref name="slot"/>: position, picture, shown (flags 3).</summary>
    private void Figure(int slot, byte x, byte y, byte picture)
    {
        O[slot].X = x;
        O[slot].Y = y;
        O[slot].Frame = picture;
        O[slot].Show();
    }

    /// <summary>Variant 1 (levels 1-3): three figures come in from the left one after another.</summary>
    private void IntroOne()
    {
        int a = Scenes.Progress;
        if (a == 2) { Figure(0x0F, 0, 0xA8, 0xB2); a = 3; }
        if (a == 0x0A) { Figure(0x0E, 0, 0xA0, 0xB3); a = 3; }
        if (a == 0x12) { Figure(0x0D, 0, 0xA8, 0xB4); a = 3; }
        if (a >= 0x35)
        {
            EndIntro();
            return;
        }
        a = Scenes.Progress;
        if (a >= 0x29) return;
        int steps = a >= 0x27 ? 1 : 2;
        for (; steps > 0; steps--)
        {
            O[13].X++;
            O[14].X++;
            O[15].X++;
        }
    }

    /// <summary>Variant 2 (levels 4-6): three figures drop from the top.</summary>
    private void IntroTwo()
    {
        int a = Scenes.Progress;
        if (a >= 0x70)
        {
            EndIntro();
            return;
        }
        if (a == 1)
        {
            Figure(0x0D, 0x60, 0, 0xB5);
            Figure(0x0F, 0xA0, 0, 0xB7);
            a = 3;
        }
        if (a == 0x28) Figure(0x0E, 0x80, 0, 0xB6);
        for (int x = 0x0D; x < 0x10; x++)
            if (O[x].Y < 0xA8) O[x].Y += 3;
    }

    /// <summary>Variant 3 (levels 9-13): three figures circle, and the colours change twice.</summary>
    private void IntroThree()
    {
        int a = Scenes.Progress;
        if (a >= 0x78)
        {
            EndIntro();
            return;
        }
        if (a == 1)
        {
            foreach (var (slot, picture) in new (int, byte)[] { (0x0D, 0xB8), (0x0E, 0xB9), (0x0F, 0xBA) })
            {
                O[slot].Y = 0xA8;
                O[slot].X = 0x80;
                Flow.PaletteNumber = 0x92;
                O[slot].Frame = picture;
                O[slot].Show();
            }
            Flow.FadeStep = 0;   // (the fade's counter is this intro's place in its colour rows)
            a = 0;
        }
        int x = Flow.FadeStep;
        if (x < 0x14)
        {
            if (x >= 0x0A ? a >= 0x46 : a >= 0x0A) ColourStep(x);
        }
        int i = Scenes.Progress & 0x1F, j = i ^ 0x10;
        O[13].X = Content.Minigame.CircleX[i];
        O[13].Y = Content.Minigame.CircleY[i];
        O[15].X = Content.Minigame.CircleX[j];
        O[15].Y = Content.Minigame.CircleY[j];
    }

    /// <summary>Every 32 frames, three sprite colours from a row, written straight to the start of the video queue.</summary>
    private void ColourStep(int x)
    {
        if ((Level.FrameCounter & 0x1F) != 0) return;
        var queue = Logic.Video;
        for (int y = 1; y < 6; y++) queue[y] = Content.Minigame.IntroColours[x++];
        queue[0] = 0x3F;
        queue[6] = 0x7F;
        Flow.FadeStep = (byte)x;
    }

    /// <summary>Variant 4 (levels 7-8): three figures move in from the sides and the middle one bobs; two of them blink.</summary>
    private void IntroFour()
    {
        int a = Scenes.Progress;
        if (a >= 0x60)
        {
            EndIntro();
            return;
        }
        if (a == 1)
        {
            Figure(0x0D, 0x20, 0xF8, 0xBB);
            Figure(0x0E, 0x80, 0x08, 0xBB);
            Figure(0x0F, 0xE0, 0xF8, 0xBB);
        }
        for (int x = 0x0D; x < 0x10; x++)
        {
            if (O[x].Y == 0x98) continue;
            if (x == 0x0E)
            {
                O[14].Y += 2;
                continue;
            }
            O[x].Y--;
            if (x == 0x0D) O[x].X++;
            else O[x].X--;
        }
        bool odd = (Level.FrameCounter & 1) != 0;
        O[14].ClassicFlags = (byte)(odd ? 0 : 3);
        O[13].ClassicFlags = O[15].ClassicFlags = (byte)(odd ? 3 : 0);
    }

    // ---- Mode 1 with $0320 = 1: the level's state is kept, then the minigame (mode 4).

    /// <summary>
    /// On to mode 4. The original saves where the level stood here (fixed bank $F351: pages, edges, scroll, paths and
    /// object flags at $0355 and $03A0-$03B9) but never reads it back, so only the writes that share a byte with other
    /// code are kept.
    /// </summary>
    private void SaveLevelForMinigame()
    {
        Flow.PausedFrame = Level.FrameCounter;
        var player = O[0];
        player.Attributes = player.ClassicFlags;
        player.Speed = player.X;
        player.Accumulator = player.Y;
        player.Toughness = (byte)player.Frame;
        Level.Mode = GameMode.Minigame;
        Level.SubMode = 0;
    }
}

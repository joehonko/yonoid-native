using YoNoid.Core.Player;
namespace YoNoid.Core.Game;

/// <summary>
/// The hidden minigame of item $F0 (levels 2, 6, 7 and 9; rom-notes.md, "After N10: item $F0"): mode 3's sub-modes
/// below $F0 (PRG bank 5 entry 1; sub-mode 4 is the fixed bank's screen 4) lead into the whack-a-mole game (mode 4)
/// and back. The variant ($00DC, 1-4) comes from a per-level table and picks the pictures, the palette, screen 2's
/// background and the goal. Like the contest, this keeps the original's bytes and order through <see cref="Mem"/>.
/// </summary>
public sealed partial class GameFlow
{
    private const int Variant = 0xDC;         // the minigame's variant 1-4; bit 7 set once it has been played
    private const int IntroCounter = 0x8E;    // the intro's step, +1 every other frame
    private const int Iris = 0x0570;          // the closing box: step counters ($0570-$0573), its tile ($0574), four corners ($0576-$057D)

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
                Mem[IntroCounter] = 0;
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
        for (int x = 0; x < 0x10; x++)
        {
            if (how == 0) Mem[0x01A0 + x] = Mem[0x0180 + x];
            if (how == 2) Mem[0x0180 + x] = Mem[0x01A0 + x];
            if (how == 1)
            {
                byte c = Mem[0x0180 + x];
                if (c == 0x0F) continue;
                Mem[0x0180 + x] = c >= 0x10 ? (byte)0x20 : (byte)(c + 0x20);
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
        Mem[Iris + 3] = Mem[Iris + 1] = 0x1F;
        Mem[Iris + 2] = Mem[Iris] = 0x18;
        Mem[Iris + 4] = 0xA0;
        for (int x = 0; x < 8; x++) Mem[Iris + 6 + x] = Bank5(0xA9BA + x);
        Mem[0x0611] = 4;
        Mem[0x0621] = 0xD0;
        Mem[0x0631] = 0x52;
        Mem[0x0601] = 3;
        for (int y = 7; y < 0x10; y++)
            if ((Mem[0x0630 + y] & 0xF0) != 0x70) Mem[0x0600 + y] = 0;
        SavedColours(2);
        QueueBackgroundColours();
    }

    /// <summary>Moves the horizontal fine scroll to the next multiple of 8 (or by 2), as the flashes do.</summary>
    private void NudgeScroll()
    {
        byte x = Mem[0x62];
        int a = x & 7;
        if (a >= 4)
        {
            if ((a & 3) < 2)
            {
                Mem[0x62] = (byte)(x | 2);
                return;
            }
            Mem[0x62] = (byte)(x + 8);
        }
        else if ((a & 3) >= 2)
        {
            Mem[0x62] = (byte)(x & 0xFD);
            return;
        }
        Mem[0x62] &= 0xF8;
    }

    /// <summary>
    /// Sub-mode 2: a box closes in on the screen, its four corners written straight to the start of the video queue
    /// every frame (not counted, like the text box). At its end the variant is set from the level.
    /// </summary>
    private void CloseIris()
    {
        var queue = Logic.Video;
        for (int y = 0; y < 8; y += 2)
        {
            var (high, low) = IrisAddress(Mem[Iris + 6 + y], Mem[Iris + 7 + y]);
            int x = Bank5(0xAB43 + y);
            queue[x] = high;
            queue[x + 1] = low;
            if (x is 5 or 0)
            {
                if (x == 0) queue[1] = (byte)(low - 0x20);
                byte tile = Mem[Iris + 4];
                queue[x + 4] = tile;
                if (tile != 0) Mem[Iris + 4] = 0;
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
        byte high = (byte)(Bank5(0xAA90 + x) + four + carry);
        return (high, low);
    }

    private void MoveIris()
    {
        if (--Mem[Iris + 1] != 0)
        {
            Mem[Iris + 6] += 8;
            Mem[Iris + 10] -= 8;
            if (--Mem[Iris] == 0)
            {
                Logic.Video[0x0A] = 0;
                Mem[Iris] = 1;
                return;
            }
            Mem[Iris + 13] += 8;
            Mem[Iris + 9] -= 8;
            return;
        }
        Mem[Iris + 6] = Mem[Iris + 12];
        Mem[Iris + 10] = Mem[Iris + 8];
        Mem[Iris + 13] = Mem[Iris + 11];
        Mem[Iris + 9] = Mem[Iris + 7];
        Mem[Iris + 7] -= 0x10;
        Mem[Iris + 11] += 0x10;
        Mem[Iris + 12] += 8;
        Mem[Iris + 8] -= 8;
        Mem[Iris + 2] -= 2;
        Mem[Iris] = Mem[Iris + 2];
        Mem[Iris + 3] -= 2;
        Mem[Iris + 1] = Mem[Iris + 3];
        if (Mem[Iris + 3] != 0x11) return;
        Level.SubMode++;
        Mem[Variant] = Bank5(0xAB34 + Level.Level);
    }

    // ---- Sub-mode 5: the variant's intro before the game, the result after it.

    private void Intro()
    {
        Level.SwayRestart = 0xFF;
        if ((Mem[Variant] & 0x80) != 0)
        {
            Result();
            return;
        }
        World.WorldFlags = 2;
        if ((Level.FrameCounter & 1) != 0) Mem[IntroCounter]++;
        switch (Mem[Variant])
        {
            case 1: IntroOne(); break;
            case 2: IntroTwo(); break;
            case 3: IntroThree(); break;
            case 4: IntroFour(); break;
            default: Result(); break;   // (variant 0: the table's first entry is the result code)
        }
    }

    /// <summary>After the game: three result figures from a ROM row, the variant's pictures, then on to the texts.</summary>
    private void Result()
    {
        Mem[0x0601] = 0;
        Flow.PaletteNumber = (byte)(((Mem[Variant] & 0x7F) - 1) | 0x90);
        Mem[0x0600] = 0;
        int y = 0, x = 0x0D;
        while (true)
        {
            byte a = Bank5(0xABEB + y);
            if (a == 0)
            {
                y++;
                x += 0x0D;
                a = (byte)x;
            }
            if (a == 0xFF) break;
            Mem[0x0600 + x] = Bank5(0xABEB + y);
            x++;
            y++;
        }
        int v = (Mem[Variant] & 0x7F) - 1;
        if (v == 3) Mem[0x060D] = Mem[0x060F] = 0;
        byte picture = Bank5(0xABF7 + (byte)v);
        Mem[0x063D] = picture;
        Mem[0x063E] = (byte)(picture + 1);
        Mem[0x063F] = (byte)(picture + 2);
        Level.Mode = GameMode.Transition;
        Level.SubMode = 2;
        Flow.NextMode = 3;
        Flow.NextSubMode = World.WorldFlags == 0xFE ? (byte)0x10 : (byte)0x0D;
    }

    /// <summary>The intro is over: the screen fades to the variant's palette, then the first text.</summary>
    private void EndIntro()
    {
        Flow.PaletteNumber = (byte)((Mem[Variant] - 1) | 0x90);
        Level.Mode = GameMode.Transition;
        Level.SubMode = 2;
        Flow.NextMode = 3;
        Flow.NextSubMode = 6;
    }

    /// <summary>An intro figure in slot <paramref name="slot"/>: position, picture, shown (flags 3).</summary>
    private void Figure(int slot, byte x, byte y, byte picture)
    {
        Mem[0x0610 + slot] = x;
        Mem[0x0620 + slot] = y;
        Mem[0x0630 + slot] = picture;
        Mem[0x0600 + slot] = 3;
    }

    /// <summary>Variant 1 (levels 1-3): three figures come in from the left one after another.</summary>
    private void IntroOne()
    {
        int a = Mem[IntroCounter];
        if (a == 2) { Figure(0x0F, 0, 0xA8, 0xB2); a = 3; }
        if (a == 0x0A) { Figure(0x0E, 0, 0xA0, 0xB3); a = 3; }
        if (a == 0x12) { Figure(0x0D, 0, 0xA8, 0xB4); a = 3; }
        if (a >= 0x35)
        {
            EndIntro();
            return;
        }
        a = Mem[IntroCounter];
        if (a >= 0x29) return;
        int steps = a >= 0x27 ? 1 : 2;
        for (; steps > 0; steps--)
        {
            Mem[0x061D]++;
            Mem[0x061E]++;
            Mem[0x061F]++;
        }
    }

    /// <summary>Variant 2 (levels 4-6): three figures drop from the top.</summary>
    private void IntroTwo()
    {
        int a = Mem[IntroCounter];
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
            if (Mem[0x0620 + x] < 0xA8) Mem[0x0620 + x] += 3;
    }

    /// <summary>Variant 3 (levels 9-13): three figures circle, and the colours change twice.</summary>
    private void IntroThree()
    {
        int a = Mem[IntroCounter];
        if (a >= 0x78)
        {
            EndIntro();
            return;
        }
        if (a == 1)
        {
            foreach (var (slot, picture) in new (int, byte)[] { (0x0D, 0xB8), (0x0E, 0xB9), (0x0F, 0xBA) })
            {
                Mem[0x0620 + slot] = 0xA8;
                Mem[0x0610 + slot] = 0x80;
                Flow.PaletteNumber = 0x92;
                Mem[0x0630 + slot] = picture;
                Mem[0x0600 + slot] = 3;
            }
            Mem[0xB7] = 0;
            a = 0;
        }
        int x = Mem[0xB7];
        if (x < 0x14)
        {
            if (x >= 0x0A ? a >= 0x46 : a >= 0x0A) ColourStep(x);
        }
        int i = Mem[IntroCounter] & 0x1F, j = i ^ 0x10;
        Mem[0x061D] = Bank5(0xACAA + i);
        Mem[0x062D] = Bank5(0xACCA + i);
        Mem[0x061F] = Bank5(0xACAA + j);
        Mem[0x062F] = Bank5(0xACCA + j);
    }

    /// <summary>Every 32 frames, three sprite colours from a ROM row, written straight to the start of the video queue.</summary>
    private void ColourStep(int x)
    {
        if ((Level.FrameCounter & 0x1F) != 0) return;
        var queue = Logic.Video;
        for (int y = 1; y < 6; y++) queue[y] = Bank5(0xAC64 + x++);
        queue[0] = 0x3F;
        queue[6] = 0x7F;
        Mem[0xB7] = (byte)x;
    }

    /// <summary>Variant 4 (levels 7-8): three figures move in from the sides and the middle one bobs; two of them blink.</summary>
    private void IntroFour()
    {
        int a = Mem[IntroCounter];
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
            if (Mem[0x0620 + x] == 0x98) continue;
            if (x == 0x0E)
            {
                Mem[0x062E] += 2;
                continue;
            }
            Mem[0x0620 + x]--;
            if (x == 0x0D) Mem[0x0610 + x]++;
            else Mem[0x0610 + x]--;
        }
        bool odd = (Level.FrameCounter & 1) != 0;
        Mem[0x060E] = odd ? (byte)0 : (byte)3;
        Mem[0x060D] = Mem[0x060F] = odd ? (byte)3 : (byte)0;
    }

    // ---- Mode 1 with $0320 = 1: the level's state is kept, then the minigame (mode 4).

    /// <summary>Saves where the level stood ($0350-$03BF; fixed bank $F351), then mode 4.</summary>
    private void SaveLevelForMinigame()
    {
        Mem[0x0355] = Level.Level;
        Mem[0x03A2] = World.PlayerPage;
        Mem[0x03A3] = Level.Page;
        Mem[0x03A4] = Level.PageY;
        Mem[0x0350] = Level.FrameCounter;
        Mem[0x03AE] = (byte)Level.MapPointer;
        Mem[0x03AF] = (byte)(Level.MapPointer >> 8);
        Mem[0x0680] = Mem[0x0600];
        Mem[0x0690] = Mem[0x0610];
        Mem[0x06A0] = Mem[0x0620];
        Mem[0x06B0] = Mem[0x0630];
        Mem[0x03A0] = World.RightColumn;
        Mem[0x03A1] = World.LeftColumn;
        Mem[0x03A9] = World.ColumnStep;
        Mem[0x03B9] = World.ColumnHigh;
        Mem[0x03A5] = Level.FineX;
        Mem[0x03A6] = Level.FineY;
        Mem[0x03AA] = (byte)World.PathA.ClassicAddress;
        Mem[0x03AB] = (byte)(World.PathA.ClassicAddress >> 8);
        Mem[0x03AC] = (byte)World.PathB.ClassicAddress;
        Mem[0x03AD] = (byte)(World.PathB.ClassicAddress >> 8);
        for (int x = 8; x >= 0; x--) Mem[0x03B0 + x] = Mem[0x0607 + x];
        Level.Mode = GameMode.Minigame;
        Level.SubMode = 0;
    }
}

using YoNoid.Core.Player;

namespace YoNoid.Core.Game;

/// <summary>
/// Game mode 13, the ending (fixed bank; rom-notes.md, "Milestone 8 research"): level 15 hands over to it. A
/// sequence of scenes, each set up as a screen of its own (screens $1A-$1E, then the closing screen 6), faded in and
/// out; in two of them the normal play code runs for the figure that walks across. The last sub-mode types "END" and
/// resets the game to the title.
/// </summary>
public sealed partial class GameFlow
{
    private void Ending()
    {
        switch (Level.SubMode)
        {
            case 0 or 3 or 5 or 8 or 0x0A or 0x0D or 0x0F or 0x12 or 0x15 or 0x18 or 0x1A:
                if (Flow.SplitLine != 0) Flow.SplitOn = 1;
                Fade();
                break;
            case 1: Level.Level = 4; EndingScene(0x1A); break;
            case 6: EndingScene(0x1B); break;
            case 0x0B: EndingScene(0x1C); break;
            case 0x10: EndingScene(0x1D); break;
            case 0x16: EndingScene(0x1E); break;
            case 2 or 7 or 0x0C or 0x11 or 0x17 or 0x1C: Level.SubMode++; break;
            case 4: Waving(); break;
            case 9 or 0x0E: WalkAcross(true); break;
            case 0x13: WalkAcross(false); break;
            case 0x14: Looking(); break;
            case 0x19: Dancing(); break;
            case 0x1B: ClosingScreen(); break;
            case 0x1D: TypeEnd(); break;
            default: throw new NotSupportedException($"Ending sub-mode ${Level.SubMode:X2} is not ported.");
        }
    }

    /// <summary>Sets up one of the scenes' screens, clears the figure's counters and moves on.</summary>
    private void EndingScene(int screen)
    {
        SetUpScreen(screen);
        ClearSceneCounters();
        Level.SubMode++;
    }

    private void ClearSceneCounters()
    {
        for (int s = 0; s < 6; s++) O[s].ScriptPos = 0;
        World.TimerTick = 0;
    }

    /// <summary>The figure waves (two pictures, alternating every 16 frames) for 128 steps of the counter.</summary>
    private void Waving()
    {
        int x = 0, y = 0xC2;
        if ((Level.FrameCounter & 0x10) != 0)
        {
            x = 0x0E;
            y++;
            World.TimerTick++;
        }
        O[0].Frame = x;
        O[1].Frame = y;
        if (World.TimerTick >= 0x80) Level.SubMode++;
    }

    /// <summary>
    /// The figure walks left 1 px every other frame (with its walking picture), until it reaches a screen X; in two of
    /// the scenes the whole play frame runs first (the normal player, objects and scrolling, without the jump check).
    /// </summary>
    private void WalkAcross(bool playFrame)
    {
        int stop = 0x0A;
        if (playFrame) Logic.PlayFrame(Buttons.None, Buttons.None, scene: true);
        else stop = 0x80;
        if ((Level.FrameCounter & 1) == 0) O[0].X--;
        if (!playFrame && O[0].X == stop)
        {
            // (the original's branch tests the flags of the comparison: at exactly this position it runs on into the next sub-mode's code)
            Looking();
            return;
        }
        if (O[0].X < stop) Level.SubMode++;
        WalkPicture();
    }

    private void WalkPicture()
    {
        int x = 0x11;
        int phase = Level.FrameCounter & 0x0C;
        if (phase == 4) x++;
        if (phase == 8) x += 2;
        O[0].Frame = x;
    }

    private void Looking()
    {
        World.TimerTick++;
        int a = World.TimerTick;
        if (a == 0x10)
        {
            O[1].Frame = 0xC9;
            a = 0xC9;
        }
        if (a == 0x80) Level.SubMode++;
    }

    private void Dancing()
    {
        int x = 0xD9;
        if ((Level.FrameCounter & 3) == 0) World.TimerTick++;
        if ((Level.FrameCounter & 0x10) != 0) x++;
        O[0].Frame = x;
        if (World.TimerTick >= 0xE0) Level.SubMode++;
    }

    private void ClosingScreen()
    {
        SetUpScreen(6);
        ClearSceneCounters();
        QueueJob(0x1D);
        Flow.BackgroundChr = 0x0A;
        Level.SubMode++;
    }

    /// <summary>Every 64 frames the counter moves on; at 3, 4 and 5 one letter of "END" is written; at 15 the game resets to the title.</summary>
    private void TypeEnd()
    {
        if ((Level.FrameCounter & 0x3F) == 0) O[0].ScriptPos++;   // (the closing screen's counter)
        int a = O[0].ScriptPos;
        int row = a switch { 3 => 0, 4 => 1, 5 => 2, _ => -1 };
        if (row >= 0)
        {
            var q = Logic.Video;
            for (int i = 0; i < 5; i++) q[i] = Content.Scenes.EndLetters[row][i];   // a one-tile write
            return;
        }
        if (a == 0x0F)
        {
            Level.Mode = GameMode.Title;
            Level.SubMode = 0;
            Flow.Byte070B = 0;
            Flow.ItemCounterStart = 0;
        }
    }
}

using YoNoid.Core.Objects;
using YoNoid.Core.Player;

namespace YoNoid.Core.Game;

/// <summary>
/// Game mode 0, the title screen (fixed bank; rom-notes.md, "Milestone 8 research"). Sub-mode 0 sets up screen 0 and
/// its menu (one line, or two when a game was played before and continues are left), 1 sets the status bar's start
/// values, 2 is the menu: the cursor moves with Up/Down/Select and Start begins; left alone, the title shows the story
/// screens after 8 ticks of 64 frames and starts the demo after 24. 4 sets the walking constants and hands over to
/// mode 1. (Sub-mode 3 is an unreachable sound-test screen and is not ported.)
/// </summary>
public sealed partial class GameFlow
{
    private void Title()
    {
        switch (Level.SubMode)
        {
            case 0: TitleSetUp(); break;
            case 1: TitleValues(); break;
            case 2: TitleMenu(); break;
            case 4: TitleStart(); break;
            default: throw new NotSupportedException($"Title sub-mode {Level.SubMode} is not ported (it is not reachable in the original).");
        }
    }

    private void TitleSetUp()
    {
        ResetPowers();
        World.Scrolls = 0;
        World.ItemCounter = Flow.ItemCounterStart;
        SetUpScreen(0);
        if (Flow.Byte070B == 0) Flow.TwoPlayers = 0;
        int cursor;
        if (Flow.TwoPlayers != 0)
        {
            Job(0x0B);
            World.StatusTiles[StatusBar.ContinueLine] = 1;
            int x = Flow.Byte070B;
            if (x >= 7)
            {
                x = 7;
                Flow.Byte070B = 7;
            }
            World.StatusTiles[StatusBar.ContinueLine + 1] = Content.Scenes.ContinueTiles[x];
            Job(0x2C);
            cursor = 0x97;
        }
        else
        {
            Job(0x0C);
            cursor = 0x87;
        }
        Player.ScreenY = (byte)cursor;
        Job(0x1F);
        Level.SubMode++;
    }

    private void TitleValues()
    {
        Flow.StartBlink = 0;
        Player.Jumping = 0;
        Flow.PlayerOneActive = 1;
        Content.Scenes.TallyStart.CopyTo(World.TallyTiles, 0);
        Content.Scenes.StatusStart.CopyTo(World.StatusTiles, 0);
        // N18 (lives rule, decision 0014): the reserve a new game or a continue starts with.
        int reserve = Logic.Objects!.Rules.Lives switch { LivesRule.Five => 4, LivesRule.Nine => 8, _ => -1 };
        if (reserve >= 0) (World.StatusTiles[StatusBar.LivesOnes], World.StatusTiles[StatusBar.LivesOnesBottom]) = ((byte)(0x30 + reserve), (byte)(0x40 + reserve));
        ResetMagicIcon();
        World.Magic = Powers.None;
        // (the original also fills $0740-$074B and clears $0353: nothing in the ported game reads them)
        Level.SubMode++;
    }

    /// <summary>The score goes back to zeros and the next extra life to its first value.</summary>
    private void ResetScore()
    {
        Content.Scenes.ScoreStart.CopyTo(World.StatusTiles, StatusBar.ScoreTop);
        World.StatusTiles[StatusBar.ExtraLifeTargetTens] = 0x30;
        World.StatusTiles[StatusBar.ExtraLifeTarget] = 0x32;
    }

    private void TitleMenu()
    {
        O[1].Frame = Level.FrameCounter < 0x20 ? 0xB6 : 0xB4;
        Level.Level = 1;
        Flow.StartLevel = 1;
        if (Flow.LevelReached == 0) Flow.LevelReached = 1;
        if ((Scenes.Pressed & Buttons.Start) != 0)
        {
            ResetScore();
            Level.CameraMode = CameraModes.None;
            if (Player.ScreenY == 0x97)
            {
                Flow.Byte070B--;
                Flow.StartLevel = Flow.LevelReached;
                Level.Level = Flow.LevelReached;
            }
            else
            {
                Flow.LevelReached = 1;
                Flow.PerPlayer[0] = 0;
                World.ItemCounter = 0;
                Flow.ItemCounterStart = 0;
                Flow.Byte070B = 3;
            }
            Level.SubMode += 2;
            return;
        }
        TitleCursor();
        int tick = TitleIdle();
        if (tick == 2)
        {
            Level.Mode = GameMode.Story;
            Level.SubMode = 0;
        }
        else if (tick == 1)
        {
            Flow.GameOverPick += 2;
            if (Flow.GameOverPick >= 0x0A) Flow.GameOverPick = 2;
            Flow.StartLevel = Flow.GameOverPick;   // the demo plays level 2, 4, 6 or 8
            Level.Level = Flow.GameOverPick;
            Level.SubMode += 2;
        }
    }

    /// <summary>The menu's cursor: a one-line menu blinks its text; the continue menu moves the cursor sprite with Up, Down and Select.</summary>
    private void TitleCursor()
    {
        if (Flow.TwoPlayers == 0)
        {
            Job((Level.FrameCounter & 0x10) != 0 ? 0x0C : 0x0D);
            Player.ObjectFlags = 0;
            Player.ScreenY = 0x87;
            return;
        }
        Player.ObjectFlags = 3;
        Player.ScreenX = 0x58;
        Player.SpriteFrame = 0xB5;
        int x = 0x97;
        var pressed = Scenes.Pressed;
        if ((pressed & (Buttons.Up | Buttons.Down)) != 0)
        {
            if ((pressed & Buttons.Up) != 0) x = 0x87;
            Player.ScreenY = (byte)x;
        }
        if ((pressed & Buttons.Select) != 0)
        {
            if (x == Player.ScreenY) x = 0x87;
            Player.ScreenY = (byte)x;
        }
    }

    /// <summary>The idle timer: ticks every 64 frames; returns 2 at the 8th (story screens), 1 at the 24th (the demo), else 0.</summary>
    private int TitleIdle()
    {
        if ((Level.FrameCounter & 0x3F) != 0) return 0;
        int a = ++Scenes.TitleIdleTicks;
        if (a == 8) return 2;
        if (a == 0x10) return 3;
        if (a != 0x18) return 0;
        Level.CameraMode = CameraModes.Demo;
        if ((byte)(World.StatusTiles[StatusBar.ExtraLifeTargetTens] + World.StatusTiles[StatusBar.ExtraLifeTarget]) != 0x62) ResetScore();
        Scenes.TitleIdleTicks = 0;
        return 1;
    }

    private void TitleStart()
    {
        Flow.TwoPlayers++;
        Player.MaxSpeed = 0x28;
        Player.GravityRate = 8;
        Player.FractionX = 0;
        Player.WalkDistance = 0;
        Player.Speed = 0;
        Level.Mode = GameMode.NewGame;
        Level.SubMode = 0;
    }
}

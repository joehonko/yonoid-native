using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.Tests.Content;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>Level select (N13 step 7): the chosen level is the one the player's next new game starts on.</summary>
[Trait("Category", "Rom")]
public class StartLevelTests
{
    /// <summary>v1.2.1: the title left alone until its demo starts used the choice up: the demo played the chosen level, and the player's game began at level 1.</summary>
    [SkippableFact]
    public void The_chosen_level_waits_while_the_title_plays_its_demo()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var run = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), 5);
        var level = run.Logic.Level;
        bool Demo() => (level.CameraMode & CameraModes.Demo) != 0;

        int f = 0;
        for (; f < 6000 && !(level.IsPlaying && Demo()) && run.Frozen == null; f++) run.Step(Buttons.None);
        Assert.True(level.IsPlaying && Demo(), $"no demo after {f} steps ({run.Where})");
        Assert.Equal(2, level.Level);   // the original's first demo

        for (int i = 0; i < 60; i++) run.Step(Buttons.None);
        run.Step(Buttons.A);            // any button goes back to the title
        for (f = 0; f < 2000 && !(level.IsPlaying && !Demo()) && run.Frozen == null; f++) run.Step(f % 30 < 3 ? Buttons.Start : Buttons.None);
        Assert.True(level.IsPlaying && !Demo(), $"no game after {f} steps ({run.Where})");
        Assert.Equal(5, level.Level);
    }
}

using YoNoid.Core.Game;
using YoNoid.Core.Tests.Content;
using YoNoid.Core.Tests.State;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>
/// After a screen set-up the frame view of the screen before is never offered for drawing again (user play 2026-12-08: a
/// one-frame flash of the old screen between the black of the set-up and the new screen).
/// </summary>
[Trait("Category", "Rom")]
public class ScreenChangeTests
{
    [SkippableFact]
    public void The_screen_before_is_not_drawn_after_a_set_up()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var run = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom));
        int changes = 0;
        for (int f = 0; f < 2400; f++)
        {
            bool wasBusy = run.Busy > 0;
            bool built = run.Step(StateCopyTests.Walk(run, f));
            if (built) Assert.True(run.ViewBuilt);
            else Assert.False(run.ViewBuilt, $"frame {f}: the old screen would be drawn");
            if (wasBusy && run.Busy == 0) changes++;
        }
        Assert.Null(run.Frozen);
        Assert.True(changes >= 3, $"only {changes} screen set-ups (title, map, level expected)");
    }
}

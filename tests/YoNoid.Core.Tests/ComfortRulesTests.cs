using Xunit.Abstractions;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.State;
using YoNoid.Core.Tests.Content;
using YoNoid.Core.Tests.State;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>
/// N13 step 4 (decision 0012): the timer rule. SLOW counts a second every 128 steps instead of 64, OFF never counts;
/// nothing else in the game changes (the player, camera and mode run as in the original side by side).
/// </summary>
[Trait("Category", "Rom")]
public class ComfortRulesTests(ITestOutputHelper output)
{
    private static NesRom Rom() => NesRom.Load(Fixtures.Require(Fixtures.RomPath));

    private static GameRun Run(NesRom rom, int level, GameRules rules = default) =>
        new(TestContent.For(rom), TestContent.ClassicFor(rom), level, rules: rules);

    [SkippableFact]
    public void Slow_timer_runs_at_half_speed_and_off_stands_still()
    {
        var rom = Rom();
        var original = Run(rom, 1);
        var slow = Run(rom, 1, new GameRules(false, Timer: TimerRule.Slow));
        var off = Run(rom, 1, new GameRules(false, Timer: TimerRule.Off));
        // Steps the clock ran (its counter goes down once per step it runs; a level start sets it to $FF again).
        int ran = 0;
        byte tick = original.Logic.Objects!.World.TimerTick;
        const int Frames = 3000;
        for (int f = 0; f < Frames; f++)
        {
            var held = StateCopyTests.Walk(original, f);
            foreach (var run in new[] { original, slow, off }) run.Step(held);
            byte now = original.Logic.Objects!.World.TimerTick;
            if (now == (byte)(tick - 1)) ran++;
            else if (now != tick) ran = 0;
            tick = now;
            foreach (var (name, run) in new[] { ("slow", slow), ("off", off) })
            {
                Assert.True(original.Logic.Player.LevelX == run.Logic.Player.LevelX && original.Logic.Player.LevelY == run.Logic.Player.LevelY
                    && original.Logic.Level.CameraX == run.Logic.Level.CameraX && original.Logic.Level.Mode == run.Logic.Level.Mode,
                    $"{name} timer: the game differs from the original at frame {f}");
            }
        }
        int Time(GameRun run) => run.Logic.Objects!.World.Timer;
        const int Full = 140;   // level 1's timer
        output.WriteLine($"the clock ran {ran} steps: original {Time(original)}, slow {Time(slow)}, off {Time(off)}");
        Assert.True(ran >= 500, $"the clock ran only {ran} steps");
        Assert.InRange(Time(original), Full - ran / 64 - 1, Full - ran / 64 + 1);
        Assert.InRange(Time(slow), Full - ran / 128 - 1, Full - ran / 128 + 1);
        Assert.Equal(Full, Time(off));
    }

    [SkippableFact]
    public void With_the_timer_off_time_never_runs_out()
    {
        var rom = Rom();
        var run = Run(rom, 1);
        for (int f = 0; f < 400 || !run.Logic.Level.IsPlaying; f++) run.Step(StateCopyTests.Walk(run, f));
        var copier = new StateCopy(run.Content, run.Classic);
        var off = copier.Copy(run);
        off.Logic.Objects!.Rules = new GameRules(false, Timer: TimerRule.Off);
        foreach (var r in new[] { run, off })
        {
            var t = r.Logic.Objects!.World.TimerTiles;   // 001 left
            (t[1], t[2], t[3], t[5], t[6], t[7]) = (0x30, 0x30, 0x31, 0x40, 0x40, 0x41);
        }
        bool originalTimedOut = false;
        for (int f = 0; f < 200; f++)
        {
            run.Step(Buttons.None);
            off.Step(Buttons.None);
            originalTimedOut |= (run.Logic.Player.Flags & PlayerFlags.TimedOut) != 0;
            Assert.Equal(PlayerFlags.None, off.Logic.Player.Flags & PlayerFlags.TimedOut);
        }
        Assert.True(originalTimedOut, "the original runs out of time from 001 within 200 steps");
        Assert.Equal(1, off.Logic.Objects!.World.Timer);
    }

    /// <summary>Loses a life now (as off the bottom of the screen) and steps until the level plays again (true) or the game is over (false).</summary>
    private static bool LoseLife(GameRun run)
    {
        run.Logic.Level.Mode = GameMode.FellOff;
        run.Logic.Level.SubMode = 1;
        for (int f = 0; f < 2000; f++)
        {
            run.Step(f % 30 < 3 ? Buttons.Start : Buttons.None);
            if (run.Logic.Level.Mode == GameMode.GameOver) return false;
            if (f > 10 && run.Logic.Level.IsPlaying) return true;
        }
        throw new InvalidOperationException($"neither playing nor over: {run.Where} {run.Frozen}");
    }

    /// <summary>N18 (decision 0014): the game is over after exactly the tries the rule gives; the status bar counts the reserve.</summary>
    [SkippableTheory]
    [InlineData(LivesRule.Original, 3)]
    [InlineData(LivesRule.Five, 5)]
    [InlineData(LivesRule.Nine, 9)]
    public void The_game_is_over_after_the_tries_of_the_rule(LivesRule rule, int tries)
    {
        var run = Run(Rom(), 1, new GameRules(false, Lives: rule));
        for (int f = 0; f < 4000 && !run.Logic.Level.IsPlaying; f++) run.Step(StateCopyTests.Walk(run, f));
        for (int left = tries; left > 1; left--)
        {
            Assert.Equal(left - 1, run.Logic.Objects!.World.Lives);
            Assert.True(LoseLife(run), $"game over with {left - 1} tries left");
        }
        Assert.Equal(0, run.Logic.Objects!.World.Lives);
        Assert.False(LoseLife(run), "the last try should end the game");

        // Back at the title a continue starts with the same tries (the title fills the status bar again).
        for (int f = 0; f < 3000 && !run.Logic.Level.IsPlaying; f++) run.Step(f % 30 < 3 ? Buttons.Start : Buttons.None);
        Assert.True(run.Logic.Level.IsPlaying, run.Where);
        Assert.Equal(tries - 1, run.Logic.Objects!.World.Lives);
    }

    /// <summary>N18: with infinite lives the counter stays and the game is never over (with checkpoints: see <see cref="CheckpointTests"/>).</summary>
    [SkippableFact]
    public void Infinite_lives_are_never_counted()
    {
        var run = Run(Rom(), 1, new GameRules(false, Lives: LivesRule.Infinite));
        for (int f = 0; f < 4000 && !run.Logic.Level.IsPlaying; f++) run.Step(StateCopyTests.Walk(run, f));
        for (int i = 0; i < 12; i++)
        {
            Assert.True(LoseLife(run), $"game over at lost life {i + 1}");
            Assert.Equal(2, run.Logic.Objects!.World.Lives);
        }
    }
}

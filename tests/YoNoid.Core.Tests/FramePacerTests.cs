using YoNoid.Render;

namespace YoNoid.Core.Tests;

/// <summary>N5 step 6: display-locked pacing (decision 0005), on simulated window updates.</summary>
public class FramePacerTests
{
    /// <summary>Runs updates every <paramref name="hz"/> refresh (with a small jitter) for <paramref name="seconds"/>; returns the steps per update after the first two seconds.</summary>
    private static List<int> Run(FramePacer pacer, double hz, double seconds, bool vsync = true, double jitter = 0.0003, int seed = 1)
    {
        var random = new Random(seed);
        var steps = new List<int>();
        double t = 0;
        for (int i = 0; t < seconds; i++)
        {
            t = i / hz + (random.NextDouble() * 2 - 1) * jitter;
            int n = pacer.Advance(t, vsync);
            if (t > 2) steps.Add(n);
        }
        return steps;
    }

    [Theory]
    [InlineData(60.0)]
    [InlineData(59.94)]
    [InlineData(60.2)]
    public void A_60_hz_screen_gets_one_step_per_refresh(double hz)
    {
        var pacer = new FramePacer();
        var steps = Run(pacer, hz, 30);
        Assert.True(pacer.Locked);
        Assert.Equal(1, pacer.RefreshesPerStep);
        Assert.All(steps, n => Assert.Equal(1, n));
        Assert.InRange(pacer.StepRate, hz - 0.05, hz + 0.05);
    }

    [Fact]
    public void A_120_hz_screen_gets_one_step_every_second_refresh()
    {
        var pacer = new FramePacer();
        var steps = Run(pacer, 120, 10);
        Assert.Equal(2, pacer.RefreshesPerStep);
        for (int i = 1; i < steps.Count; i++) Assert.Equal(1, steps[i] + steps[i - 1]);
    }

    [Theory]
    [InlineData(144.0, true, true)]
    [InlineData(75.0, true, true)]
    [InlineData(60.0, false, true)]   // vsync off
    [InlineData(60.0, true, false)]   // option off
    public void Otherwise_the_nes_rate_from_the_clock(double hz, bool vsync, bool enabled)
    {
        var pacer = new FramePacer { Enabled = enabled };
        var steps = Run(pacer, hz, 20, vsync);
        Assert.False(pacer.Locked);
        Assert.Equal(FramePacer.NesRate, pacer.StepRate);
        double rate = steps.Sum() / (steps.Count / hz);
        Assert.InRange(rate, 60.0988 - 0.1, 60.0988 + 0.1);
    }

    [Fact]
    public void A_missed_refresh_owes_its_step_and_a_stall_is_clamped()
    {
        var pacer = new FramePacer();
        double t = 0;
        for (int i = 0; i < 300; i++) pacer.Advance(t = i / 60.0, true);
        Assert.True(pacer.Locked);
        Assert.Equal(2, pacer.Advance(t += 2 / 60.0, true));   // one refresh missed
        Assert.Equal(1, pacer.Advance(t += 1 / 60.0, true));
        Assert.Equal(15, pacer.Advance(t += 3.0, true));         // a 3 s stall: clamped to 0.25 s
        Assert.True(pacer.Locked);                                // the stall is not a refresh measurement
        Assert.Equal(1, pacer.Advance(t += 1 / 60.0, true));
    }

    /// <summary>A driver or a hidden window can let every refresh through at once although vsync is on: the game goes on by the clock.</summary>
    [Fact]
    public void A_locked_game_goes_on_when_the_screen_stops_being_waited_for()
    {
        var pacer = new FramePacer();
        double t = 0;
        for (int i = 0; i < 300; i++) pacer.Advance(t = i / 60.0, true);
        Assert.True(pacer.Locked);
        int steps = 0;
        for (int i = 0; i < 10000; i++) steps += pacer.Advance(t += 0.001, true);   // 10 s
        Assert.False(pacer.Locked);
        Assert.InRange(steps, 590, 602);
        for (int i = 0; i < 300; i++) pacer.Advance(t += 1 / 60.0, true);
        Assert.True(pacer.Locked);   // and locks again with the screen
    }

    [Fact]
    public void Switching_the_option_off_returns_to_the_clock()
    {
        var pacer = new FramePacer();
        Run(pacer, 60, 5);
        Assert.True(pacer.Locked);
        pacer.Enabled = false;
        pacer.Advance(5 + 1 / 60.0, true);
        Assert.False(pacer.Locked);
    }
}

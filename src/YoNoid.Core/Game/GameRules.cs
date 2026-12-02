namespace YoNoid.Core.Game;

/// <summary>How the level timer runs (N13, decision 0012).</summary>
public enum TimerRule : byte
{
    /// <summary>The original: one second every 64 steps; at 000 the player loses a life.</summary>
    Original,
    /// <summary>Half speed: one second every 128 steps (twice the time); running out still costs a life.</summary>
    Slow,
    /// <summary>The clock stands still: time never runs out.</summary>
    Off,
}

/// <summary>
/// Deliberate departures from the original's game rules that a run is started with (decisions 0010 and 0012). The
/// default is the original. A run never changes its rules; a save file records them and loads only with the same ones.
/// </summary>
/// <param name="WideGameplay">
/// Real widescreen (N11): objects appear 64 px further out on each side, are removed 96 px out, and aim with their true
/// position; the side areas of a 384 px picture are play space.
/// </param>
/// <param name="Checkpoints">Extra restart points in each level (N13): losing a life after passing one restarts there.</param>
/// <param name="Timer">How the level timer runs (N13).</param>
public readonly record struct GameRules(bool WideGameplay, bool Checkpoints = false, TimerRule Timer = TimerRule.Original)
{
    /// <summary>The original's rules.</summary>
    public static GameRules Original => default;

    /// <summary>True when nothing departs from the original.</summary>
    public bool IsOriginal => this == Original;

    /// <summary>For messages and save lists: "original gameplay", or the changes ("wide gameplay, slow timer").</summary>
    public override string ToString()
    {
        var changes = new List<string>();
        if (WideGameplay) changes.Add("wide gameplay");
        if (Checkpoints) changes.Add("checkpoints");
        if (Timer == TimerRule.Slow) changes.Add("slow timer");
        if (Timer == TimerRule.Off) changes.Add("no timer");
        return changes.Count == 0 ? "original gameplay" : string.Join(", ", changes);
    }
}

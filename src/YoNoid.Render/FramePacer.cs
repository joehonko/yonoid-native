namespace YoNoid.Render;

/// <summary>
/// Decides how many logic steps to run on each window update (decision 0005). Free: the NES rate (60.0988 Hz) from the
/// clock, as before. Locked (when <see cref="Enabled"/>, vsync is on and the measured refresh rate is within 0.5% of
/// 60 Hz or 120 Hz): one step per refresh, or one every second refresh, so every logic frame is shown equally long. A
/// late refresh still owes its steps (rounded), so the game keeps to real time. Pure arithmetic on timestamps, no
/// framework; never affects what a step does, only when it runs.
/// </summary>
public sealed class FramePacer
{
    public const double NesRate = 60.0988;
    /// <summary>Gaps longer than this (a window drag, a stall) are clamped instead of caught up.</summary>
    public const double MaxGap = 0.25;
    private const double Tolerance = 0.005;
    private const int Samples = 120, MinSamples = 60;

    private readonly double[] _gaps = new double[Samples];
    private readonly double[] _sorted = new double[Samples];
    private int _gapCount, _gapNext, _sinceMedian;
    private double _last = double.NaN, _free;
    private int _halfSteps;

    /// <summary>The option (on by default): lock to the screen when it runs at 60 or 120 Hz.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The measured time between refreshes (median of the last two seconds), 0 until known.</summary>
    public double RefreshSeconds { get; private set; }

    /// <summary>Refreshes per logic step when locked: 1 (60 Hz) or 2 (120 Hz); 0 = free.</summary>
    public int RefreshesPerStep { get; private set; }

    public bool Locked => RefreshesPerStep > 0;

    /// <summary>Logic steps per second right now: the screen's rate when locked, the NES rate when free.</summary>
    public double StepRate => Locked ? 1 / (RefreshSeconds * RefreshesPerStep) : NesRate;

    /// <summary>Steps to run for an update at <paramref name="now"/> (seconds). <paramref name="vsync"/>: the window waits for the screen.</summary>
    public int Advance(double now, bool vsync)
    {
        double gap = double.IsNaN(_last) ? 0 : Math.Clamp(now - _last, 0, MaxGap);
        _last = now;
        Measure(gap, vsync);
        int perStep = Enabled && vsync ? LockFor(RefreshSeconds) : 0;
        if (perStep != RefreshesPerStep)
        {
            RefreshesPerStep = perStep;
            (_free, _halfSteps) = (0, 0);
        }
        if (!Locked)
        {
            _free += gap;
            int steps = (int)(_free * NesRate);
            _free -= steps / NesRate;
            return steps;
        }
        // Refreshes since the last update, rounded on their own (no carried remainder, which a slightly-off measurement
        // would turn into a stray 0 or 2): normally 1; a missed refresh owes 2.
        int refreshes = (int)Math.Floor(gap / RefreshSeconds + 0.5);
        if (RefreshesPerStep == 1) return refreshes;
        _halfSteps += refreshes;
        int n = _halfSteps / 2;
        _halfSteps -= n * 2;
        return n;
    }

    /// <summary>Forget the timing (after a pause or when the window comes back): the next update starts afresh.</summary>
    public void Reset()
    {
        _last = double.NaN;
        (_free, _halfSteps) = (0, 0);
    }

    /// <summary>1 or 2 when a refresh interval is within the tolerance of 60 Hz or 120 Hz, else 0.</summary>
    public static int LockFor(double refreshSeconds)
    {
        if (refreshSeconds <= 0) return 0;
        if (Math.Abs(refreshSeconds * 60 - 1) < Tolerance) return 1;
        if (Math.Abs(refreshSeconds * 120 - 1) < Tolerance) return 2;
        return 0;
    }

    private void Measure(double gap, bool vsync)
    {
        // The first update, a stall, or vsync switched off. With vsync on such short gaps count: the system no longer makes
        // the window wait (it is hidden, or the driver overrides it), and holding on to the old rate would stop the game.
        if (gap <= 0 || gap > 0.1 || (gap < 0.002 && !vsync)) return;
        _gaps[_gapNext] = gap;
        _gapNext = (_gapNext + 1) % Samples;
        if (_gapCount < Samples) _gapCount++;
        if (_gapCount < MinSamples || ++_sinceMedian < 15 && RefreshSeconds > 0) return;
        _sinceMedian = 0;
        Array.Copy(_gaps, _sorted, _gapCount);
        Array.Sort(_sorted, 0, _gapCount);
        RefreshSeconds = _sorted[_gapCount / 2];
    }
}

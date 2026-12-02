using YoNoid.Core.Game;

namespace YoNoid.Core.State;

/// <summary>
/// Rewind (N8 step 4, decision 0008): the last seconds of a run kept as copies (<see cref="StateCopy"/>) taken every
/// <see cref="Interval"/> steps, in a ring buffer bounded by time and memory. Going back one step copies the newest
/// copy at or before the step wanted and re-runs the steps between with the logged buttons, so every rewound frame
/// is shown; the input log is cut back to the step returned to, so it always matches the run (a save after rewinding
/// replays). Copies newer than the step returned to are dropped: going back is final, like a console emulator's.
/// The game's rules are untouched: a run that is never rewound plays as before, and the copies are taken from outside.
/// </summary>
public sealed class Rewind
{
    /// <summary>Steps between two copies: a copy costs about 15 steps, so this keeps recording near 0.2 ms a step.</summary>
    public const int DefaultInterval = 8;
    /// <summary>10 s at the NES rate.</summary>
    public const int DefaultSteps = 601;
    /// <summary>Kept memory per copy, an upper bound from the measurement (<c>Rewind_time_and_memory</c>): the cap's unit.</summary>
    public const long BytesPerCopy = 384 * 1024;

    private readonly LinkedList<GameRun> _copies = new();
    /// <summary>
    /// Copies dropped from the history (too old, or newer than a rewind went back to), nobody uses them: the next copy is
    /// written into one (<see cref="StateCopy.Copy{T}(T, T)"/>), so recording makes almost no new long-lived objects
    /// (measured: without this the garbage collector stopped the game for 10-30 ms every few seconds).
    /// </summary>
    private readonly Stack<GameRun> _spares = new();
    private const int MaxSpares = 4;
    /// <summary>One copier for all copies: its lookup table keeps its size, so a copy makes less garbage.</summary>
    private StateCopy? _copier;
    private object? _copierContent, _copierClassic;

    private GameRun Copy(GameRun run, bool recycle)
    {
        if (_copier == null || !ReferenceEquals(_copierContent, run.Content) || !ReferenceEquals(_copierClassic, run.Classic))
        {
            _copier = new StateCopy(run.Content, run.Classic);
            (_copierContent, _copierClassic) = (run.Content, run.Classic);
            _spares.Clear();   // copies of other content hold other content objects: never written into
        }
        return _copier.Copy(run, recycle && _spares.TryPop(out var spare) ? spare : null);
    }

    private void Drop(GameRun copy)
    {
        if (_spares.Count < MaxSpares) _spares.Push(copy);
    }

    public int Interval { get; }
    /// <summary>How far back the history reaches, in steps.</summary>
    public int MaxSteps { get; }
    /// <summary>The memory cap as a number of copies (at least 2).</summary>
    public int MaxCopies { get; }

    public Rewind(int interval = DefaultInterval, int maxSteps = DefaultSteps, long maxBytes = 64L * 1024 * 1024)
    {
        Interval = Math.Max(1, interval);
        MaxSteps = Math.Max(1, maxSteps);
        MaxCopies = CopiesFor(maxBytes);
    }

    /// <summary>The number of copies a memory cap allows (at least 2).</summary>
    public static int CopiesFor(long maxBytes) => (int)Math.Clamp(maxBytes / BytesPerCopy, 2, int.MaxValue);

    /// <summary>
    /// Sound samples the window draws from the sound model after each step (735 at 44.1 kHz); the re-run steps draw as
    /// many, so the sound model advances as it did (only for the sound; 0 = draw none, like the headless replays).
    /// </summary>
    public int SamplesPerStep
    {
        get => _samples.Length;
        init => _samples = new float[Math.Max(0, value)];
    }
    private readonly float[] _samples = [];

    public int Count => _copies.Count;
    /// <summary>The step of the oldest copy (how far back rewinding can go), or -1 when there is none.</summary>
    public long OldestStep => _copies.First?.Value.Steps ?? -1;
    public long NewestStep => _copies.Last?.Value.Steps ?? -1;

    /// <summary>Forgets the history (a load, a new game).</summary>
    public void Clear()
    {
        _copies.Clear();
        _spares.Clear();
    }

    /// <summary>After each step of the run: takes a copy when <see cref="Interval"/> steps passed since the last one, and drops what is too old or over the cap.</summary>
    public void Record(GameRun run)
    {
        if (_copies.Last is { } last && run.Steps < last.Value.Steps + Interval) return;
        _copies.AddLast(Copy(run, recycle: true));
        // Keep the oldest copy at or just beyond MaxSteps back, so the whole span stays reachable.
        while (_copies.Count > 1 && _copies.First!.Next!.Value.Steps <= run.Steps - MaxSteps) DropFirst();
        while (_copies.Count > MaxCopies) DropFirst();
    }

    private void DropFirst()
    {
        Drop(_copies.First!.Value);
        _copies.RemoveFirst();
    }

    /// <summary>
    /// The run one step earlier than <paramref name="run"/> (a new object; the copies stay as they are), with
    /// <paramref name="log"/> cut back to its steps; null when the history does not reach that far. With
    /// <paramref name="sound"/> false the re-run steps draw no sound (frames shown while rewinding are silent): the run
    /// is then right in everything but the sound model's timing, and <see cref="Settle"/> makes it exact.
    /// </summary>
    public GameRun? StepBack(GameRun run, InputLog log, bool sound = true)
    {
        long target = run.Steps - 1;
        if (_copies.Count == 0 || target < OldestStep) return null;
        while (_copies.Last!.Value.Steps > target)
        {
            Drop(_copies.Last.Value);
            _copies.RemoveLast();
        }
        return Rerun(target, log, sound);
    }

    /// <summary>Rewinding ends here: <paramref name="run"/> (from <see cref="StepBack"/>) rebuilt with the sound drawn, as the window would have had it.</summary>
    public GameRun Settle(GameRun run, InputLog log) =>
        _copies.Count > 0 && run.Steps >= OldestStep ? Rerun(run.Steps, log, sound: true) : run;

    private GameRun Rerun(long target, InputLog log, bool sound)
    {
        var from = _copies.Last!.Value;
        if (from.Steps > target) throw new InvalidOperationException("no copy at or before the step");
        var back = Copy(from, recycle: false);   // handed out: never written into later
        for (long s = back.Steps; s < target; s++)
        {
            // A copy is taken right after its step, before the window draws that step's sound: draw it here as the window did.
            if (sound && SamplesPerStep > 0) back.Apu.Render(_samples.AsSpan(0, SamplesPerStep));
            back.Step(log[(int)s]);
        }
        log.Truncate((int)back.Steps);
        return back;
    }
}

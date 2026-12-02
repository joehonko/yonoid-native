using System.Diagnostics;
using Xunit.Abstractions;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.State;
using YoNoid.Core.Tests.Content;
using YoNoid.RomTools;
using static YoNoid.Core.Tests.State.StateCopyTests;

namespace YoNoid.Core.Tests.State;

/// <summary>
/// N8 step 4: rewind. A run rewound N steps equals the run as it was N steps earlier (whole graph), and replaying the
/// same buttons from there gives the same game every frame (classic state, RAM, video memory, picture, sound) and the
/// same whole state at the end; the history keeps to its time span and memory cap; the input log is cut back with the
/// run, so a save made after rewinding replays to the same game.
/// </summary>
[Trait("Category", "Rom")]
public class RewindTests(ITestOutputHelper output)
{
    private const int Samples = 735;   // drawn from the sound model after each step, like the window at 60 Hz

    private static NesRom Rom() => NesRom.Load(Fixtures.Require(Fixtures.RomPath));

    /// <summary>A level walk recorded the window's way (step, record, draw the sound); copies of the run kept at the steps asked for.</summary>
    private static (GameRun Run, InputLog Log, Dictionary<long, GameRun> At) Recorded(NesRom rom, int level, int frames, Rewind rewind,
        IEnumerable<long> keep, bool sound = true)
    {
        var run = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), level);
        var log = new InputLog();
        var wanted = keep.ToHashSet();
        var at = new Dictionary<long, GameRun>();
        rewind.Record(run);
        var samples = new float[Samples];
        for (int f = 0; f < frames && run.Frozen == null; f++)
        {
            var held = Walk(run, f);
            log.Add(held);
            run.Step(held);
            rewind.Record(run);
            if (wanted.Contains(run.Steps)) at[run.Steps] = StateCopy.Copy(run);
            if (sound) run.Apu.Render(samples);
        }
        return (run, log, at);
    }

    [SkippableTheory]
    [InlineData(1)] [InlineData(5)] [InlineData(9)] [InlineData(13)]
    public void Rewinding_then_replaying_the_same_buttons_gives_the_same_game(int level)
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        const int Frames = 1500;
        int[] back = [1, 7, 8, 9, 100, 450, 600];
        var rewind = new Rewind { SamplesPerStep = Samples };
        var (run, log, at) = Recorded(rom, level, Frames, rewind, back.Select(n => (long)(Frames - n)));
        Assert.Null(run.Frozen);
        var rules = new StateCopy(run.Content, run.Classic);
        var live = rules.Copy(run);   // the run as it was before rewinding, played on below
        var liveLog = log.Copy();

        // Back step by step, as the window does (silent, settled where it stops; level 1 draws the sound on every
        // re-run step instead); at each kept step the rewound run is the run as it was then.
        bool silent = level != 1;
        var current = run;
        for (int n = 1; n <= back.Max(); n++)
        {
            current = rewind.StepBack(current, log, sound: !silent)!;
            Assert.NotNull(current);
            Assert.Equal(Frames - n, current.Steps);
            Assert.Equal(current.Steps, log.Count);
            if (at.TryGetValue(current.Steps, out var then))
                AssertNoDifferences(StateGraph.Differences(rules, then, silent ? rewind.Settle(current, log) : current), $"level {level}: rewound {n} steps");
        }
        if (silent) current = rewind.Settle(current, log);

        // Play on with the same buttons: the same game every frame, and the whole state where the rewind started.
        var samples = new float[Samples];
        current.Apu.Render(samples);   // the sound of the step returned to, as the window drew it the first time
        for (long s = current.Steps; s < Frames; s++)
        {
            var held = liveLog[(int)s];
            current.Step(held);
            log.Add(held);
            if (at.TryGetValue(current.Steps, out var then))
                AssertNoDifferences(StateGraph.Differences(rules, then, current), $"level {level}: replayed to step {current.Steps}");
            current.Apu.Render(samples);
        }
        AssertNoDifferences(StateGraph.Differences(rules, live, current), $"level {level}: replayed to where the rewind started");
        for (int f = 0; f < 200; f++)
        {
            var held = Walk(live, Frames + f);
            live.Step(held);
            current.Step(held);
            live.Apu.Render(samples);
            AssertNoDifferences(LiveDifferences(live, samples, current), $"level {level}, frame {f} after the replay");
        }
        output.WriteLine($"level {level} ({run.Where}): rewound {back.Max()} steps and replayed, equal");
    }

    [SkippableFact]
    public void The_history_keeps_to_its_span_and_memory_cap()
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        // Time span: the oldest copy is at or just beyond 10 s back; going back reaches it and then stops without losing the history.
        var rewind = new Rewind();
        var (run, log, _) = Recorded(rom, 2, 2000, rewind, [], sound: false);
        Assert.InRange(run.Steps - rewind.OldestStep, Rewind.DefaultSteps, Rewind.DefaultSteps + Rewind.DefaultInterval - 1);
        Assert.InRange(rewind.Count, Rewind.DefaultSteps / Rewind.DefaultInterval, Rewind.DefaultSteps / Rewind.DefaultInterval + 2);
        long oldest = rewind.OldestStep;
        var current = run;
        int steps = 0;
        while (rewind.StepBack(current, log) is { } back)
        {
            current = back;
            steps++;
        }
        Assert.Equal(oldest, current.Steps);
        Assert.Equal(run.Steps - oldest, steps);
        Assert.Equal(1, rewind.Count);
        Assert.Equal(oldest, rewind.OldestStep);
        Assert.Equal(current.Steps, log.Count);

        // Memory cap: a cap of 5 copies keeps 5, the newest.
        var capped = new Rewind(maxBytes: 5 * Rewind.BytesPerCopy);
        var (run2, _, _) = Recorded(rom, 2, 1000, capped, [], sound: false);
        Assert.Equal(5, capped.MaxCopies);
        Assert.Equal(5, capped.Count);
        Assert.InRange(run2.Steps - capped.NewestStep, 0, Rewind.DefaultInterval - 1);
        Assert.Equal(capped.NewestStep - 4 * Rewind.DefaultInterval, capped.OldestStep);
        Assert.Equal(2, Rewind.CopiesFor(0));
    }

    [SkippableTheory]
    [InlineData(1)] [InlineData(8)]
    public void A_save_made_after_rewinding_replays_to_the_same_game(int level)
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        var rewind = new Rewind();
        var (run, log, _) = Recorded(rom, level, 1500, rewind, [], sound: false);
        for (int n = 0; n < 300; n++) run = rewind.StepBack(run, log)!;
        Assert.Equal(run.Steps, log.Count);
        // Other buttons than the first time, recorded like the window does.
        for (int f = 0; f < 400 && run.Frozen == null; f++)
        {
            var held = Walk(run, f) ^ Buttons.Left;
            log.Add(held);
            run.Step(held);
            rewind.Record(run);
        }
        var stream = new MemoryStream();
        SaveFile.Write(stream, run, log, "test-content", fingerprint: "0000000000000000");
        stream.Position = 0;
        var loaded = SaveFile.Load(stream, run.Content, run.Classic, "test-content");
        Assert.True(loaded.Replayed);
        Assert.Equal(run.Steps, loaded.Run!.Steps);
        AssertNoDifferences(StateGraph.Differences(new StateCopy(run.Content, run.Classic), run, loaded.Run), $"level {level}: replayed save after rewinding");
    }

    [SkippableFact]
    public void Rewind_time_and_memory()
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        foreach (int level in new[] { 1, 7, 13 })
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            long before = GC.GetTotalMemory(true);
            var rewind = new Rewind { SamplesPerStep = Samples };
            var clock = Stopwatch.StartNew();
            var (run, log, _) = Recorded(rom, level, 1500, rewind, []);
            double recordMs = clock.Elapsed.TotalMilliseconds;
            long held = GC.GetTotalMemory(true) - before;
            // Without the history: the run and its log alone.
            var bare = new Rewind(interval: int.MaxValue);
            long beforeBare = GC.GetTotalMemory(true);
            clock.Restart();
            var (bareRun, _, _) = Recorded(rom, level, 1500, bare, []);
            double bareMs = clock.Elapsed.TotalMilliseconds;
            long bareHeld = GC.GetTotalMemory(true) - beforeBare;
            GC.KeepAlive(bareRun);
            int copies = rewind.Count;
            long perCopy = (held - bareHeld) / Math.Max(1, copies - 1);
            var times = new List<double>();
            var current = run;
            for (int n = 0; n < 600; n++)
            {
                clock.Restart();
                current = rewind.StepBack(current, log, sound: false)!;   // the window's way
                times.Add(clock.Elapsed.TotalMilliseconds);
            }
            clock.Restart();
            rewind.Settle(current, log);
            double settleMs = clock.Elapsed.TotalMilliseconds;
            times.Sort();
            output.WriteLine($"level {level} ({run.Where}): {copies} copies for {Rewind.DefaultSteps} steps, history about {(held - bareHeld) / 1048576.0:F1} MiB "
                + $"({perCopy / 1024.0:F0} KiB a copy); a walk step {bareMs / 1500:F3} ms, {recordMs / 1500:F3} with recording; a rewound step {times.Average():F2} ms average, "
                + $"{times[times.Count / 2]:F2} median, {times[^6]:F2} 99th percentile, {times[^1]:F2} slowest; settling on release {settleMs:F2} ms");
            // The heap figure above is disturbed by tests running at the same time; the cap is checked against a count of the copy itself.
            long counted = CountedBytes(new StateCopy(run.Content, run.Classic), run);
            output.WriteLine($"  counted size of one copy (objects, arrays, boxes; 8-byte references, 16-byte headers): {counted / 1024.0:F0} KiB");
            Assert.True(counted <= Rewind.BytesPerCopy, $"{counted} bytes a copy is over the cap's unit {Rewind.BytesPerCopy}");
            GC.KeepAlive(rewind);
        }
    }

    /// <summary>
    /// A copy written into the objects of an older copy (rewind's recycling) is the game: equal whole graphs every time,
    /// and run beside the original with the same buttons, equal every frame. The old copies come from 20 copies back
    /// (another place of the level, other objects alive), so pairing by place has to cope with changed shapes.
    /// </summary>
    [SkippableTheory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    [InlineData(8)] [InlineData(9)] [InlineData(10)] [InlineData(11)] [InlineData(12)] [InlineData(13)] [InlineData(14)]
    public void A_copy_written_into_an_old_copy_is_the_game(int level)
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        var run = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), level);
        var rules = new StateCopy(run.Content, run.Classic);
        var old = new Queue<GameRun>();
        GameRun? follow = null;
        int copies = 0, followed = 0;
        long made = 0, objects = 0;
        var samples = new float[Samples];
        for (int f = 0; f < 2600 && run.Frozen == null; f++)
        {
            var held = Walk(run, f);
            run.Step(held);
            if (follow != null)
            {
                follow.Step(held);
                run.Apu.Render(samples);
                AssertNoDifferences(LiveDifferences(run, samples, follow), $"level {level} frame {f}: the recycled copy run beside");
                followed++;
            }
            else run.Apu.Render(samples);
            if (f % 8 != 0) continue;
            var copy = rules.Copy(run, old.Count >= 20 ? old.Dequeue() : null);
            copies++;
            if (old.Count >= 19) made += rules.LastMade;
            if (old.Count >= 19) objects += rules.LastObjects;
            AssertNoDifferences(StateGraph.Differences(rules, run, copy), $"level {level}: recycled copy at frame {f}");
            if (f % 400 == 200 && old.Count >= 19)
            {
                if (follow != null) AssertNoDifferences(StateGraph.Differences(rules, run, follow), $"level {level}: the whole state at frame {f}");
                follow = rules.Copy(run, copy);   // the one just checked is written over again and followed
            }
            else old.Enqueue(copy);
        }
        output.WriteLine($"level {level}: {copies} copies, recycling: {made * 100.0 / Math.Max(1, objects):F1}% of the objects made new, {followed} frames followed; ends {run.Where}");
        Assert.True(followed > 1000);
        Assert.True(made * 10 < objects, "most objects should be reused");
    }

    /// <summary>The memory a copy of <paramref name="root"/> holds, counted object by object (the shared content left out), as the 64-bit runtime lays it out.</summary>
    private static long CountedBytes(StateCopy rules, object root)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<object>();
        stack.Push(root);
        long bytes = 0;
        while (stack.Count > 0)
        {
            var o = stack.Pop();
            var type = o.GetType();
            if (rules.IsShared(o) || !seen.Add(o)) continue;
            if (o is Array a)
            {
                var element = type.GetElementType()!;
                bytes += 24 + (element.IsPrimitive ? Buffer.ByteLength(a) : (long)a.Length * (element.IsValueType ? FieldBytes(element) : 8));
                if (!element.IsPrimitive) foreach (var e in a) if (e != null) Push(e);
                continue;
            }
            bytes += 16 + FieldBytes(type);
            Fields(o, type);
        }
        return bytes;

        void Push(object v)
        {
            if (v.GetType().IsValueType && !v.GetType().IsPrimitive && !v.GetType().IsEnum) Fields(v, v.GetType());   // inline struct: its references
            else if (!v.GetType().IsValueType) stack.Push(v);
        }

        void Fields(object o, Type type)
        {
            foreach (var f in AllFields(type))
                if (!f.FieldType.IsPrimitive && !f.FieldType.IsEnum && f.GetValue(o) is { } v)
                {
                    if (f.FieldType.IsValueType) Push(v);
                    else if (v.GetType().IsValueType) bytes += 24;   // a box
                    else stack.Push(v);
                }
        }
    }

    /// <summary>Bytes of an object's (or struct's) fields: 8 for a reference, the size for a plain value (rounded up to 8 as a whole).</summary>
    private static long FieldBytes(Type type)
    {
        long sum = 0;
        foreach (var f in AllFields(type))
            sum += f.FieldType.IsValueType ? (f.FieldType.IsPrimitive || f.FieldType.IsEnum ? System.Runtime.InteropServices.Marshal.SizeOf(f.FieldType.IsEnum ? Enum.GetUnderlyingType(f.FieldType) : f.FieldType == typeof(bool) || f.FieldType == typeof(char) ? typeof(short) : f.FieldType) : FieldBytes(f.FieldType)) : 8;
        return (sum + 7) / 8 * 8;
    }

    private static IEnumerable<System.Reflection.FieldInfo> AllFields(Type type)
    {
        for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                yield return f;
    }
}

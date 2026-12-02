using System.Diagnostics;
using Xunit.Abstractions;
using YoNoid.Core.Content;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;
using YoNoid.Core.State;
using YoNoid.Core.Tests.Classic;
using YoNoid.Core.Tests.Content;
using YoNoid.Core.Tests.Replay;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.State;

/// <summary>
/// N8 step 2: a copy of the running game is the game. The copy is taken at some frame, then the original and the copy
/// run on with the same buttons; every frame the classic state (every mapped RAM byte), the console RAM, the video
/// memory, the sprite list, the classic picture and the sound writes must be equal, and at the end the whole object
/// graphs too. On walks of all 14 levels (through <see cref="GameRun"/>) and on every capture replay (copies of the
/// replayed flow, stepped like the replay steps it).
/// </summary>
[Trait("Category", "Rom")]
public class StateCopyTests(ITestOutputHelper output)
{
    private const int Follow = 300;   // frames a copy runs beside the original

    private static readonly ClassicCell[] Cells = ClassicState.ObjectColumns(0).Concat(ClassicState.Player).Concat(ClassicState.Level)
        .Concat(ClassicState.World).Concat(ClassicState.Requests).Concat(ClassicState.Palette).Concat(ClassicState.ScrollBuffers)
        .Concat(ClassicState.Flow).ToArray();

    private static NesRom Rom() => NesRom.Load(Fixtures.Require(Fixtures.RomPath));

    /// <summary>The walk's buttons: Start taps until the level plays, then right with jumps and yo-yo throws.</summary>
    internal static Buttons Walk(GameRun run, int f) => run.Logic.Level.IsPlaying
        ? Buttons.Right | (f % 40 < 20 ? Buttons.A : Buttons.None) | (f % 25 < 3 ? Buttons.B : Buttons.None)
        : f % 30 < 3 ? Buttons.Start : Buttons.None;

    [SkippableTheory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    [InlineData(8)] [InlineData(9)] [InlineData(10)] [InlineData(11)] [InlineData(12)] [InlineData(13)] [InlineData(14)]
    public void A_copied_level_walk_runs_on_like_the_original(int level)
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        var run = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), level);
        var rules = new StateCopy(run.Content, run.Classic);
        var copies = new List<(GameRun Copy, int Until)>();
        int[] copyAt = [5, 150, 700, 1400, 2100];
        int checkedFrames = 0;
        for (int f = 0; f < 2600 && run.Frozen == null; f++)
        {
            if (copyAt.Contains(f))
            {
                var copy = rules.Copy(run);
                AssertNoDifferences(StateGraph.Differences(rules, run, copy), $"level {level}: the copy at frame {f}");
                copies.Add((copy, f + Follow));
            }
            var held = Walk(run, f);
            run.Step(held);
            var samples = new float[735];
            run.Apu.Render(samples);   // once a frame, like the window
            foreach (var (copy, until) in copies.ToList())
            {
                copy.Step(held);
                AssertNoDifferences(LiveDifferences(run, samples, copy), $"level {level} frame {f} ({run.Where})");
                checkedFrames++;
                if (f + 1 < until && run.Frozen == null) continue;
                AssertNoDifferences(StateGraph.Differences(rules, run, copy), $"level {level}: the whole state at frame {f}");
                copies.Remove((copy, until));
            }
        }
        output.WriteLine($"level {level}: {copyAt.Length} copies, {checkedFrames} frames compared; ends {run.Where}{(run.Frozen != null ? $", frozen: {run.Frozen}" : "")}");
        Assert.True(checkedFrames >= 3 * Follow);
    }

    [SkippableTheory]
    [InlineData("Mesen/captures/player-run1.csv", false)]
    [InlineData("Mesen/captures/level1-full.csv", false)]
    [InlineData("Mesen/captures/level1-powerups.csv", false)]
    [InlineData("Mesen/captures/level1-deaths.csv", false)]
    [InlineData("Mesen/captures/contest-level1.csv", false)]
    [InlineData("Mesen/captures/title-idle.csv", false)]
    [InlineData("Mesen/captures/contest-lose-points-14.csv", false)]
    [InlineData("Mesen/captures/contest-win-points-14.csv", false)]
    [InlineData("Mesen/captures/level2-start.csv", true)]
    [InlineData("Mesen/captures/level2-A.csv", true)]
    [InlineData("Mesen/captures/level2-B.csv", true)]
    [InlineData("Mesen/captures/level3.csv", true)]
    [InlineData("Mesen/captures/level4.csv", true)]
    [InlineData("Mesen/captures/level5.csv", true)]
    [InlineData("Mesen/captures/level6.csv", true)]
    [InlineData("Mesen/captures/level7.csv", true)]
    [InlineData("Mesen/captures/level8.csv", true)]
    [InlineData("Mesen/captures/level9.csv", true)]
    [InlineData("Mesen/captures/level10.csv", true)]
    [InlineData("Mesen/captures/level11.csv", true)]
    [InlineData("Mesen/captures/level12.csv", true)]
    [InlineData("Mesen/captures/level13.csv", true)]
    [InlineData("Mesen/captures/level14.csv", true)]
    [InlineData("Mesen/captures/level8-hazards.csv", true)]
    [InlineData("Mesen/captures/level15.csv", true)]
    public void A_copied_replay_runs_on_like_the_original(string file, bool fromMapScreen)
    {
        Skip.If(Fixtures.Find(file) == null || Fixtures.Find(Fixtures.RomPath) == null, $"{file} or the ROM is missing (git-ignored local files)");
        StateCopy? rules = null;
        GameFlow? original = null, copy = null;
        int until = 0, matched = 0, copies = 0, checkedFrames = 0;
        FlowReplay.Run(output, file, fromMapScreen, minFrames: 1, onFrame: r =>
        {
            matched++;
            if (copy != null && original == r.Flow)
            {
                StepLikeTheReplay(copy, r.After);
                AssertNoDifferences(LiveDifferences(r.Flow, copy, r.Busy), $"{file} frame {r.After.Number}");
                checkedFrames++;
                if (matched < until) return;
                AssertNoDifferences(StateGraph.Differences(rules!, r.Flow, copy), $"{file}: the whole state at frame {r.After.Number}");
            }
            copy = null;
            if (matched % 700 != 100) return;
            // A copy of the replayed game, taken right after this frame's step; the replay's own stepping follows on the next frames.
            rules = new StateCopy(r.Flow.Logic.Content);
            original = r.Flow;
            copy = rules.Copy(r.Flow);
            AssertNoDifferences(StateGraph.Differences(rules, r.Flow, copy), $"{file}: the copy at frame {r.After.Number}");
            until = matched + Follow;
            copies++;
        });
        output.WriteLine($"{copies} copies, {checkedFrames} frames compared");
        Assert.True(copies > 0);
    }

    /// <summary>What <see cref="FlowReplay"/> does with a frame after the first of a stretch (the sound engine not driven).</summary>
    private static void StepLikeTheReplay(GameFlow flow, CaptureFrame f)
    {
        var logic = flow.Logic;
        logic.Video.Apply(flow.Ppu);
        logic.Probes.ReadBack(flow.Ppu);
        bool demo = (logic.Level.CameraMode & CameraModes.Demo) != 0;
        flow.Step(demo ? Buttons.None : (Buttons)f.Ram(0x67), demo ? Buttons.None : (Buttons)f.Ram(0x65));
        if (logic.Level.Mode == GameMode.NewGame && f.Ram(0x70) == 1) flow.Flow.StartLevel = (byte)f.Ram(0x329);
    }

    [SkippableFact]
    public void Copy_time_and_size()
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        foreach (int level in new[] { 1, 7, 13 })
        {
            var run = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), level);
            for (int f = 0; f < 1500; f++) run.Step(Walk(run, f));
            var clock = Stopwatch.StartNew();
            var rules = new StateCopy(run.Content, run.Classic);
            rules.Copy(run);
            double first = clock.Elapsed.TotalMilliseconds;
            const int Copies = 200;
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            clock.Restart();
            for (int i = 0; i < Copies; i++) rules.Copy(run);
            double each = clock.Elapsed.TotalMilliseconds / Copies;
            long size = (GC.GetAllocatedBytesForCurrentThread() - bytes) / Copies;
            output.WriteLine($"level {level} ({run.Where}): first copy {first:F1} ms (includes finding the shared content), then {each:F3} ms a copy, "
                + $"{rules.LastObjects} objects, {size / 1024.0:F0} KiB allocated a copy");
            output.WriteLine("  largest parts: " + string.Join(", ", LargestArrays(rules, run).Take(8).Select(p => $"{p.Owner} {p.Bytes / 1024.0:F0} KiB")));
        }
    }

    /// <summary>A copied run with no shared mutable parts: stepping the copy leaves the original as it was.</summary>
    [SkippableFact]
    public void Stepping_a_copy_does_not_touch_the_original()
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        var run = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), 1);
        for (int f = 0; f < 800; f++) run.Step(Walk(run, f));
        var rules = new StateCopy(run.Content, run.Classic);
        var before = rules.Copy(run);
        var copy = rules.Copy(run);
        for (int f = 800; f < 1100; f++) copy.Step(Walk(copy, f) ^ Buttons.Left);
        AssertNoDifferences(StateGraph.Differences(rules, before, run), "the original after stepping its copy");
        Assert.NotEmpty(StateGraph.Differences(rules, run, copy));
        Assert.Same(run.Content, copy.Content);
        Assert.Same(run.Classic, copy.Classic);
    }

    /// <summary>The arrays of the copied state by the field holding them (lists and dictionaries by the field holding those), biggest first.</summary>
    private static IEnumerable<(string Owner, long Bytes)> LargestArrays(StateCopy rules, object root)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var sizes = new Dictionary<string, long>();
        var stack = new Stack<(object Value, string Owner)>();
        stack.Push((root, root.GetType().Name));
        while (stack.Count > 0)
        {
            var (o, owner) = stack.Pop();
            var type = o.GetType();
            if (!type.IsValueType && (rules.IsShared(o) || !seen.Add(o))) continue;
            if (o is Delegate) continue;
            if (o is Array a)
            {
                var element = type.GetElementType()!;
                long bytes = element.IsPrimitive ? Buffer.ByteLength(a) : a.Length * 8L;
                sizes[owner] = sizes.GetValueOrDefault(owner) + bytes;
                if (!element.IsPrimitive) foreach (var e in a) if (e != null) stack.Push((e, owner));
                continue;
            }
            bool collection = type.Namespace?.StartsWith("System", StringComparison.Ordinal) == true;
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
                foreach (var field in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                    if (!field.FieldType.IsPrimitive && field.GetValue(o) is { } v)
                        stack.Push((v, collection || type.IsValueType ? owner : $"{type.Name}.{field.Name.Replace("k__BackingField", "").Trim('<', '>')}"));
        }
        return sizes.OrderByDescending(p => p.Value).Select(p => (p.Key, p.Value));
    }

    internal static void AssertNoDifferences(List<string> differences, string where) =>
        Assert.True(differences.Count == 0, $"{where}: original/copy {string.Join(", ", differences)}");

    internal static List<string> LiveDifferences(GameRun a, float[] samples, GameRun b)
    {
        var d = LiveDifferences(a.Flow, b.Flow, a.Busy > 0);
        if (a.Busy != b.Busy || a.Steps != b.Steps || a.Previous != b.Previous || a.Frozen != b.Frozen)
            d.Add($"step loop: busy {a.Busy}/{b.Busy}, steps {a.Steps}/{b.Steps}, buttons {a.Previous}/{b.Previous}, frozen {a.Frozen}/{b.Frozen}");
        if (!a.SoundWrites.SequenceEqual(b.SoundWrites)) d.Add($"sound writes ({a.SoundWrites.Count}/{b.SoundWrites.Count})");
        var sb = new float[samples.Length];
        b.Apu.Render(sb);
        if (!samples.AsSpan().SequenceEqual(sb)) d.Add("sound samples");
        return d;
    }

    private static List<string> LiveDifferences(GameFlow a, GameFlow b, bool busy)
    {
        var ta = ClassicTarget.Of(a.Logic, a.Flow);
        var tb = ClassicTarget.Of(b.Logic, b.Flow);
        var d = Cells.Where(c => c.Get(ta) != c.Get(tb)).Select(c => $"{c.Name} {c.Get(ta):X2}/{c.Get(tb):X2}").ToList();
        d.AddRange(Enumerable.Range(0, 0x800).Where(i => a.Mem.Plain(i) != b.Mem.Plain(i)).Select(i => $"RAM ${i:X3}"));
        if (!a.Ppu.Nametables.AsSpan().SequenceEqual(b.Ppu.Nametables)) d.Add("nametables");
        if (!a.Ppu.Palette.AsSpan().SequenceEqual(b.Ppu.Palette)) d.Add("palette");
        if (!a.Ppu.Oam.AsSpan().SequenceEqual(b.Ppu.Oam)) d.Add("sprite list");
        var pa = new byte[NesPpu.Width * NesPpu.Height];
        var pb = new byte[NesPpu.Width * NesPpu.Height];
        ClassicPicture.RenderIndexed(a, busy, pa);
        ClassicPicture.RenderIndexed(b, busy, pb);
        if (!pa.AsSpan().SequenceEqual(pb)) d.Add($"picture ({pa.Where((v, i) => v != pb[i]).Count()} pixels)");
        if (a.Audio.Writes.Count != b.Audio.Writes.Count || !a.Audio.Ram.AsSpan().SequenceEqual(b.Audio.Ram)) d.Add("sound engine");
        return d;
    }
}

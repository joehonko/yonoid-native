using Xunit.Abstractions;
using YoNoid.Assets.Pack;
using YoNoid.Core.Content;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.State;
using YoNoid.Core.Tests.Content;
using YoNoid.RomTools;
using static YoNoid.Core.Tests.State.StateCopyTests;

namespace YoNoid.Core.Tests.State;

/// <summary>
/// N8 step 3: save states on disk. A run written to a save file and read back (with the content loaded again, as a new
/// start of the game would) equals the in-memory copy, whole graph and every frame of 300 more; with another code
/// fingerprint the input log is replayed and reaches the same state; saves from other content or damaged files are refused.
/// </summary>
[Trait("Category", "Rom")]
public class SaveFileTests(ITestOutputHelper output)
{
    private const int Follow = 300;
    private const string Signature = "test-content";

    private static NesRom Rom() => NesRom.Load(Fixtures.Require(Fixtures.RomPath));

    /// <summary>The test content read from its pack a second time: other objects, the same content (like a new start of the game).</summary>
    private static GameContent ContentAgain(NesRom rom) => ContentFiles.Load(new PackStack(AssetPack.Load(TestContent.PackDirectory(rom))));

    private static (GameRun Run, InputLog Log) Walked(NesRom rom, int level, int frames, GameRules rules = default)
    {
        var run = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), level, rules: rules);
        var log = new InputLog();
        for (int f = 0; f < frames && run.Frozen == null; f++)
        {
            var held = Walk(run, f);
            log.Add(held);
            run.Step(held);
        }
        return (run, log);
    }

    private static byte[] Saved(GameRun run, InputLog log, string? fingerprint = null, string signature = Signature)
    {
        var stream = new MemoryStream();
        SaveFile.Write(stream, run, log, signature, fingerprint: fingerprint);
        return stream.ToArray();
    }

    /// <summary>The loaded run and the in-memory copy run on side by side: equal every frame and at the end.</summary>
    private static void AssertRunsAlike(GameRun original, GameRun loaded, string where)
    {
        var rules = new StateCopy(original.Content, original.Classic);
        var copy = rules.Copy(original);
        AssertNoDifferences(StateGraph.Differences(rules, copy, loaded), $"{where}: loaded/copy");
        int start = (int)copy.Steps;
        for (int f = 0; f < Follow && copy.Frozen == null; f++)
        {
            var held = Walk(copy, start + f);
            copy.Step(held);
            loaded.Step(held);
            var samples = new float[735];
            copy.Apu.Render(samples);
            AssertNoDifferences(LiveDifferences(copy, samples, loaded), $"{where}, frame {f} after loading");
        }
        AssertNoDifferences(StateGraph.Differences(rules, copy, loaded), $"{where}: the whole state {Follow} frames after loading");
    }

    [SkippableTheory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    [InlineData(8)] [InlineData(9)] [InlineData(10)] [InlineData(11)] [InlineData(12)] [InlineData(13)] [InlineData(14)]
    public void A_saved_level_walk_loads_like_the_in_memory_copy(int level)
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        var content = ContentAgain(rom);
        foreach (int frames in new[] { 150, 1400 })
        {
            var (run, log) = Walked(rom, level, frames);
            var bytes = Saved(run, log);
            var loaded = SaveFile.Load(new MemoryStream(bytes), content, TestContent.ClassicFor(rom), Signature);
            Assert.Null(loaded.Refused);
            Assert.False(loaded.Replayed);
            Assert.NotSame(run.Content, loaded.Run!.Content);
            Assert.Equal(log.Count, loaded.Log!.Count);
            if (frames == 1400) output.WriteLine($"level {level} ({run.Where}): save file {bytes.Length / 1024.0:F1} KiB");
            AssertRunsAlike(run, loaded.Run, $"level {level} saved at frame {frames}");
        }
    }

    [SkippableFact]
    public void A_save_file_on_disk_loads_like_the_in_memory_copy()
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        var (run, log) = Walked(rom, 7, 1500);
        string path = Path.Combine(Path.GetTempPath(), $"yonoid-save-{Guid.NewGuid():N}.sav");
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using (var file = File.Create(path)) SaveFile.Write(file, run, log, Signature);
            double saveMs = clock.Elapsed.TotalMilliseconds;
            using var read = File.OpenRead(path);
            Assert.Equal(run.Steps, SaveFile.ReadInfo(read)!.Steps);
            read.Position = 0;
            var content = ContentAgain(rom);
            clock.Restart();
            var loaded = SaveFile.Load(read, content, TestContent.ClassicFor(rom), Signature);
            output.WriteLine($"save {saveMs:F1} ms, load {clock.Elapsed.TotalMilliseconds:F1} ms (first in this run: includes numbering the content), {new FileInfo(path).Length / 1024.0:F1} KiB");
            Assert.Null(loaded.Refused);
            AssertRunsAlike(run, loaded.Run!, "level 7 from a file");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [SkippableTheory]
    [InlineData(1)] [InlineData(8)] [InlineData(13)]
    public void A_save_from_other_code_replays_its_inputs_to_the_same_state(int level)
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        var (run, log) = Walked(rom, level, 1800);
        var bytes = Saved(run, log, fingerprint: "0000000000000000");
        long reported = 0;
        var loaded = SaveFile.Load(new MemoryStream(bytes), ContentAgain(rom), TestContent.ClassicFor(rom), Signature,
            replayProgress: (done, _) => reported = done);
        Assert.Null(loaded.Refused);
        Assert.True(loaded.Replayed);
        Assert.True(reported >= 1000);
        AssertRunsAlike(run, loaded.Run!, $"level {level} replayed");
    }

    [SkippableFact]
    public void Saves_from_other_content_and_damaged_files_are_refused()
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        var content = TestContent.For(rom);
        var classic = TestContent.ClassicFor(rom);
        var (run, log) = Walked(rom, 1, 400);
        var bytes = Saved(run, log, signature: "other-content");
        var other = SaveFile.Load(new MemoryStream(bytes), content, classic, Signature);
        Assert.Null(other.Run);
        Assert.Equal("made with other content", other.Refused);
        Assert.Equal(run.Steps, other.Info!.Steps);

        Assert.Equal("not a save file", SaveFile.Load(new MemoryStream("hello, not a save"u8.ToArray()), content, classic, Signature).Refused);
        var good = Saved(run, log);
        Assert.Equal("damaged", SaveFile.Load(new MemoryStream(good[..(good.Length / 2)]), content, classic, Signature).Refused);
        Assert.Null(SaveFile.ReadInfo(new MemoryStream([1, 2, 3])));
    }

    /// <summary>N11 (decision 0010): a save records its rules and loads only with the same ones, from the state or by replay.</summary>
    [SkippableFact]
    public void Saves_keep_their_rules()
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        var content = TestContent.For(rom);
        var classic = TestContent.ClassicFor(rom);
        var wide = new GameRules(WideGameplay: true);
        var (run, log) = Walked(rom, 1, 400, wide);
        Assert.Equal(wide, run.Logic.Objects!.Rules);

        var bytes = Saved(run, log);
        Assert.Equal(wide, SaveFile.ReadInfo(new MemoryStream(bytes))!.Rules);
        var refused = SaveFile.Load(new MemoryStream(bytes), content, classic, Signature);
        Assert.Null(refused.Run);
        Assert.Equal("made with wide gameplay", refused.Refused);

        var loaded = SaveFile.Load(new MemoryStream(bytes), content, classic, Signature, rules: wide);
        Assert.Null(loaded.Refused);
        Assert.False(loaded.Replayed);
        Assert.Equal(wide, loaded.Run!.Rules);
        Assert.Equal(wide, loaded.Run.Logic.Objects!.Rules);

        var replayed = SaveFile.Load(new MemoryStream(Saved(run, log, fingerprint: "0000000000000000")), content, classic, Signature, rules: wide);
        Assert.True(replayed.Replayed);
        Assert.Equal(wide, replayed.Run!.Logic.Objects!.Rules);
        AssertRunsAlike(run, replayed.Run, "level 1 with wide gameplay, replayed");

        var (plainRun, plainLog) = Walked(rom, 1, 50);
        Assert.Equal("made with original gameplay", SaveFile.Load(new MemoryStream(Saved(plainRun, plainLog)), content, classic, Signature, rules: wide).Refused);
    }

    /// <summary>N13 (decision 0012): version 3 records the checkpoints and the timer too; other ones are refused, the same load.</summary>
    [SkippableFact]
    public void Saves_keep_the_checkpoint_and_timer_rules()
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        var content = TestContent.For(rom);
        var classic = TestContent.ClassicFor(rom);
        var rules = new GameRules(false, Checkpoints: true, Timer: TimerRule.Slow);
        var (run, log) = Walked(rom, 2, 400, rules);
        var bytes = Saved(run, log);
        Assert.Equal(rules, SaveFile.ReadInfo(new MemoryStream(bytes))!.Rules);
        Assert.Equal("made with checkpoints, slow timer", SaveFile.Load(new MemoryStream(bytes), content, classic, Signature).Refused);
        Assert.Equal("made with checkpoints, slow timer",
            SaveFile.Load(new MemoryStream(bytes), content, classic, Signature, rules: rules with { Timer = TimerRule.Off }).Refused);
        var loaded = SaveFile.Load(new MemoryStream(bytes), content, classic, Signature, rules: rules);
        Assert.Null(loaded.Refused);
        Assert.Equal(rules, loaded.Run!.Logic.Objects!.Rules);
        var replayed = SaveFile.Load(new MemoryStream(Saved(run, log, fingerprint: "0000000000000000")), content, classic, Signature, rules: rules);
        Assert.True(replayed.Replayed);
        AssertRunsAlike(run, replayed.Run!, "level 2 with checkpoints and the slow timer, replayed");
    }

    /// <summary>N18 (decision 0014): version 4 records the lives rule too; another one is refused, the same loads and replays.</summary>
    [SkippableFact]
    public void Saves_keep_the_lives_rule()
    {
        Skip.If(Fixtures.Find(Fixtures.RomPath) == null, "ROM is missing (git-ignored local file)");
        var rom = Rom();
        var content = TestContent.For(rom);
        var classic = TestContent.ClassicFor(rom);
        var rules = new GameRules(false, Lives: LivesRule.Five);
        var (run, log) = Walked(rom, 2, 400, rules);
        var bytes = Saved(run, log);
        Assert.Equal("made with 5 lives", SaveFile.Load(new MemoryStream(bytes), content, classic, Signature).Refused);
        var loaded = SaveFile.Load(new MemoryStream(bytes), content, classic, Signature, rules: rules);
        Assert.Null(loaded.Refused);
        Assert.Equal(rules, loaded.Run!.Logic.Objects!.Rules);
        var replayed = SaveFile.Load(new MemoryStream(Saved(run, log, fingerprint: "0000000000000000")), content, classic, Signature, rules: rules);
        Assert.True(replayed.Replayed);
        AssertRunsAlike(run, replayed.Run!, "level 2 with 5 lives, replayed");
    }

    /// <summary>A version 3 save (N13) has no lives rule: the original's.</summary>
    [Fact]
    public void A_version_3_header_reads_the_original_lives()
    {
        var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write("YONOIDSAVE");
            w.Write(3);
            w.Write("0123456789ABCDEF");
            w.Write(Signature);
            w.Write(5);
            w.Write(false);
            w.Write(false);
            w.Write(true);                   // checkpoints
            w.Write((byte)TimerRule.Slow);
            w.Write(99L);
            w.Write(new DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc).ToBinary());
            w.Write("level 5");
        }
        stream.Position = 0;
        var info = SaveFile.ReadInfo(stream)!;
        Assert.Equal(new GameRules(false, Checkpoints: true, Timer: TimerRule.Slow), info.Rules);
        Assert.Equal(99L, info.Steps);
    }

    /// <summary>A version 2 save (N11) records wide gameplay only: the checkpoints and the timer were the original's.</summary>
    [Fact]
    public void A_version_2_header_reads_wide_gameplay_and_the_original_timer()
    {
        var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write("YONOIDSAVE");
            w.Write(2);
            w.Write("0123456789ABCDEF");
            w.Write(Signature);
            w.Write(5);
            w.Write(false);
            w.Write(true);   // wide gameplay
            w.Write(99L);
            w.Write(new DateTime(2026, 10, 31, 0, 0, 0, DateTimeKind.Utc).ToBinary());
            w.Write("level 5");
        }
        stream.Position = 0;
        var info = SaveFile.ReadInfo(stream)!;
        Assert.Equal(new GameRules(WideGameplay: true), info.Rules);
        Assert.Equal(TimerRule.Original, info.Rules.Timer);
        Assert.False(info.Rules.Checkpoints);
        Assert.Equal(99L, info.Steps);
        Assert.Equal("level 5", info.Where);
    }

    /// <summary>A version 1 save (before N11) has no rules: it was made with the original's.</summary>
    [Fact]
    public void A_version_1_header_reads_as_the_original_rules()
    {
        var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write("YONOIDSAVE");
            w.Write(1);
            w.Write("0123456789ABCDEF");
            w.Write(Signature);
            w.Write(3);
            w.Write(false);
            w.Write(1234L);
            w.Write(new DateTime(2026, 10, 18, 0, 0, 0, DateTimeKind.Utc).ToBinary());
            w.Write("level 3, mode Playing.0");
        }
        stream.Position = 0;
        var info = SaveFile.ReadInfo(stream)!;
        Assert.Equal(GameRules.Original, info.Rules);
        Assert.Equal(3, info.StartLevel);
        Assert.Equal(1234L, info.Steps);
        Assert.Equal("level 3, mode Playing.0", info.Where);
    }

    [Fact]
    public void Input_log_round_trip_and_truncate()
    {
        var log = new InputLog();
        for (int i = 0; i < 5000; i++) log.Add(i % 300 < 200 ? Buttons.Right : (Buttons)(i % 7));
        var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) log.Write(w);
        stream.Position = 0;
        var back = InputLog.Read(new BinaryReader(stream));
        Assert.Equal(log.Count, back.Count);
        for (int i = 0; i < log.Count; i++) Assert.Equal(log[i], back[i]);
        back.Truncate(1234);
        Assert.Equal(1234, back.Count);
        Assert.Equal(StateSerializer.Fingerprint, StateSerializer.Fingerprint);
        Assert.Equal(16, StateSerializer.Fingerprint.Length);
    }
}

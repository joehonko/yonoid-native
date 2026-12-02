using YoNoid.Core.Tests.Content;
using Xunit.Abstractions;
using YoNoid.Core.Objects;
using YoNoid.Core.Player;
using YoNoid.Core.Tests.Classic;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// Frame-by-frame check of the object system (M5): start every play frame from the captured RAM, run the whole
/// ported frame (player, timer and contacts, yo-yo, objects, scroll with spawning and the shift, column tracking)
/// and compare the object table of slots 4-15, the object system's variables and the player's fields with the
/// captured RAM after the frame.
/// </summary>
[Trait("Category", "Rom")]
public class ObjectReplayTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/player-run1.csv")]
    [InlineData("Mesen/captures/level1-full.csv")]
    [InlineData("Mesen/captures/level1-powerups.csv")]
    [InlineData("Mesen/captures/level1-deaths.csv")]
    public void Object_frame_matches_the_original_every_frame(string file)
    {
        var capture = Capture.Require(file);
        string romPath = Fixtures.Require(Fixtures.RomPath);
        var rom = NesRom.Load(romPath);
        var objectTables = new ObjectTables(rom);

        var cells = ClassicState.ObjectColumns(4)
            .Concat(PlayerReplayTests.Compared.Concat(["VideoQueue", "PendingAttributes"]).Select(ClassicState.Get))
            .Concat(ClassicState.World).Concat(ClassicState.Palette).Concat(ClassicState.ScrollBuffers)
            .Concat(ClassicState.Requests.Where(c => c.Name != "SwayRestart")).ToList();
        int compared = 0, mismatched = 0, crashed = 0;
        var byField = new Dictionary<string, int>();
        int queueFrames = 0;
        var jobs = new HashSet<(byte Job, int Size)>();
        foreach (var (start, end) in capture.Segments())
            for (int n = start + 1; n <= end; n++)
            {
                var before = capture.Frames[n - 1];
                var after = capture.Frames[n];
                if (!Gameplay.PlayerLogicRan(before, after)) continue;
                if (Gameplay.IsObjectPending(file, after.Number)) continue;

                var logic = new PlayerLogic(TestContent.For(rom), classic: TestContent.ClassicFor(rom));
                var target = ClassicTarget.Of(logic);
                ClassicState.LoadPlayer(before, target);
                ClassicState.LoadWorld(before, target);
                ClassicState.LoadProbeResults(before, after, logic.Probes);
                try
                {
                    logic.Step((Buttons)after.Ram(0x67), (Buttons)after.Ram(0x65));
                }
                catch (Exception e)
                {
                    if (crashed++ < 5) output.WriteLine($"frame {after.Number}: {e.GetType().Name}: {e.Message}");
                    continue;
                }
                compared++;
                var diffs = cells.Where(c => c.Get(target) != after.Ram(c.Address))
                    .Select(c => (c.Name, Ours: c.Get(target), Theirs: after.Ram(c.Address))).ToList();
                if (logic.Objects!.World.StatusJobs.Count > 0) jobs.Add((logic.Objects.World.StatusJobs[0], after.Ram(0x6C) - logic.Level.VideoQueue));
                {
                    var q = logic.Video.Bytes;
                    if (q.Count > 0) queueFrames++;
                    for (int i = 0; i < q.Count; i++)
                        if (q[i] != after.Ram(0x500 + i)) { diffs.Add(($"Queue[{i}]", q[i], after.Ram(0x500 + i))); break; }
                }
                if (diffs.Count == 0) continue;
                foreach (var d in diffs) byField[d.Name] = byField.GetValueOrDefault(d.Name) + 1;
                if (mismatched++ < 40)
                    output.WriteLine($"frame {after.Number}: ours/original " + string.Join(", ", diffs.Take(12).Select(d => $"{d.Name} {d.Ours:X2}/{d.Theirs:X2}")));
            }
        output.WriteLine($"{file}: {compared} frames compared, {mismatched} with differences, {crashed} crashed");
        output.WriteLine($"frames with queued screen jobs compared byte for byte: {queueFrames}");
        output.WriteLine("status jobs (job, queue difference): " + string.Join(" ", jobs.Select(j => $"{j.Job:X2}:{j.Size:X2}")));
        output.WriteLine("by field: " + string.Join(", ", byField.OrderByDescending(kv => kv.Value).Take(60).Select(kv => $"{kv.Key} {kv.Value}")));
        Assert.True(compared > 1000);
        Assert.Equal(0, crashed);
        Assert.Equal(0, mismatched);
    }
}

/// <summary>
/// The continuous check with objects (M5): from the start of each stretch of play, only the recorded buttons go in;
/// enemies, items, contacts, yo-yo hits, the timer and the camera all run on our own code and our own nametables.
/// The object table (slots 4-15), the object system's variables and the player must equal the original every frame.
/// </summary>
[Trait("Category", "Rom")]
public class ObjectContinuousReplayTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/player-run1.csv")]
    [InlineData("Mesen/captures/level1-full.csv")]
    [InlineData("Mesen/captures/level1-powerups.csv")]
    [InlineData("Mesen/captures/level1-deaths.csv")]
    public void Recorded_buttons_reproduce_the_objects(string file)
    {
        var capture = Capture.Require(file);
        string romPath = Fixtures.Require(Fixtures.RomPath);
        var rom = NesRom.Load(romPath);
        var objectTables = new ObjectTables(rom);
        var levelData = LevelLoader.LoadLevel1(rom);
        var cells = ClassicState.ObjectColumns(4).Concat(PlayerReplayTests.Compared.Select(ClassicState.Get)).Concat(ClassicState.World).ToList();

        int stretches = 0, matched = 0, diverged = 0, resynced = 0;
        foreach (var (segStart, segEnd) in capture.Segments())
        {
            int n = segStart + 1;
            while (n <= segEnd)
            {
                while (n <= segEnd && !Gameplay.PlayerLogicRan(capture.Frames[n - 1], capture.Frames[n])) n++;
                if (n > segEnd) break;
                var first = capture.Frames[n - 1];
                if (first.Ram(0x77) != 0) { n++; continue; }

                PlayerLogic logic = null!;
                Ppu.NesPpu ppu = null!;
                World.ColumnStreamer streamer = null!;
                void Sync(CaptureFrame f)
                {
                    logic = new PlayerLogic(TestContent.For(rom), classic: TestContent.ClassicFor(rom));
                    ClassicState.LoadPlayer(f, ClassicTarget.Of(logic));
                    ClassicState.LoadWorld(f, ClassicTarget.Of(logic));
                    ppu = new Ppu.NesPpu(rom.Chr);
                    streamer = new World.ColumnStreamer(ppu, levelData.TileColumns, levelData.GetTile, levelData.GetBlockColor);
                    streamer.Reset(logic.Level.CameraX);
                }
                Sync(first);
                stretches++;
                bool capturedReads = true;
                int length = 0;
                for (; n <= segEnd && Gameplay.PlayerLogicRan(capture.Frames[n - 1], capture.Frames[n]); n++, length++)
                {
                    var f = capture.Frames[n];
                    logic.Video.Apply(ppu);   // vblank: last frame's queue, then the probe readback
                    if (capturedReads) ClassicState.LoadProbeResults(capture.Frames[n - 1], f, logic.Probes);
                    else logic.Probes.ReadBack(ppu);
                    capturedReads = false;
                    logic.Step((Buttons)f.Ram(0x67), (Buttons)f.Ram(0x65));
                    if (Gameplay.IsObjectPending(file, f.Number))
                    {
                        Sync(f);
                        capturedReads = true;
                        resynced++;
                        continue;
                    }
                    var diffs = ClassicState.Differences(cells, ClassicTarget.Of(logic), f);
                    if (diffs.Count > 0)
                    {
                        diverged++;
                        output.WriteLine($"stretch from frame {first.Number + 1}: diverged at frame {f.Number} after {length} frames: ours/original " + string.Join(", ", diffs.Take(12)));
                        while (n <= segEnd && Gameplay.PlayerLogicRan(capture.Frames[n - 1], capture.Frames[n])) n++;
                        break;
                    }
                    matched++;
                }
                output.WriteLine($"stretch from frame {first.Number + 1}: {length} frames");
            }
        }
        output.WriteLine($"{file}: {stretches} stretches, {matched} frames matched, {diverged} diverged, {resynced} re-synced at pending frames");
        Assert.True(matched > 1000);
        Assert.Equal(0, diverged);
    }
}

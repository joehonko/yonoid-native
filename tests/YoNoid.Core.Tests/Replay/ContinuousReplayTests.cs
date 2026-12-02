using Xunit.Abstractions;
using YoNoid.Core.Tests.Content;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;
using YoNoid.Core.Tests.Classic;
using YoNoid.Core.World;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// The milestone's exit check (roadmap M4): from the start of each unbroken stretch of play, our code runs on its own
/// with only the recorded buttons as input. Collisions read our own nametables (filled by <see cref="ColumnStreamer"/>)
/// through our probe queue. Positions, speeds and the camera must equal the original's on every frame.
/// </summary>
[Trait("Category", "Rom")]
public class ContinuousReplayTests(ITestOutputHelper output)
{
    private static readonly string[] Compared =
    [
        "ScreenX", "ScreenY", "Speed", "FractionX", "Facing", "VerticalSpeed", "FractionY", "AirCounter", "Jumping",
        "Flags", "SpriteFrame", "FineX", "Page", "FineY", "ThrowTimer", .. ClassicState.Yoyo.Select(f => f.Name),
    ];

    [SkippableTheory]
    [InlineData("Mesen/captures/world-run1.csv")]
    [InlineData("Mesen/captures/world-run2.csv")]
    public void Recorded_buttons_reproduce_the_original_run(string file)
    {
        var capture = Capture.Require(file);
        string romPath = Fixtures.Require(Fixtures.RomPath);
        var rom = NesRom.Load(romPath);
        var content = TestContent.For(rom);
        var levelData = LevelLoader.LoadLevel1(rom);

        int stretches = 0, framesMatched = 0, diverged = 0, resynced = 0;
        foreach (var (segStart, segEnd) in capture.Segments())
        {
            int n = segStart + 1;
            while (n <= segEnd)
            {
                // Find the next stretch of play inside the segment.
                while (n <= segEnd && !Gameplay.PlayerLogicRan(capture.Frames[n - 1], capture.Frames[n])) n++;
                if (n > segEnd) break;
                var first = capture.Frames[n - 1];
                if (first.Ram(0x77) != 0) { n++; continue; }   // the other screen (respawn) is not ported

                var logic = new PlayerLogic(content);
                ClassicState.LoadPlayer(first, new ClassicTarget(logic.Player, logic.Level));
                var ppu = new NesPpu(rom.Chr);
                var streamer = new ColumnStreamer(ppu, levelData.TileColumns, levelData.GetTile, levelData.GetBlockColor);
                streamer.Reset(logic.Level.CameraX);
                stretches++;

                int length = 0;
                bool useCapturedReads = true;
                for (; n <= segEnd && Gameplay.PlayerLogicRan(capture.Frames[n - 1], capture.Frames[n]); n++, length++)
                {
                    var f = capture.Frames[n];
                    streamer.Update(logic.Level.CameraX);                       // vblank: new columns first,
                    if (useCapturedReads) ClassicState.LoadProbeResults(capture.Frames[n - 1], f, logic.Probes);  // then the probe readback
                    else logic.Probes.ReadBack(ppu);
                    useCapturedReads = false;
                    logic.ObjectContacts = CaptureContacts.For(capture.Frames[n - 1], f);
                    logic.Step((Buttons)f.Ram(0x67), (Buttons)f.Ram(0x65));

                    if (Gameplay.IsPending(file, f.Number) || Gameplay.PowerUpActive(capture.Frames[n - 1], f))
                    {
                        // Code not ported yet acted in this frame: take the original's state and carry on.
                        ClassicState.LoadPlayer(f, new ClassicTarget(logic.Player, logic.Level));
                        streamer.Reset(logic.Level.CameraX);
                        useCapturedReads = true;
                        resynced++;
                        continue;
                    }
                    var diffs = Compared.Select(ClassicState.Get).Where(fl => fl.Get(new ClassicTarget(logic.Player, logic.Level)) != f.Ram(fl.Address)).ToList();
                    if (diffs.Count > 0)
                    {
                        diverged++;
                        output.WriteLine($"stretch from frame {first.Number + 1}: diverged at frame {f.Number} after {length} frames: ours/original "
                            + string.Join(", ", diffs.Select(d => $"{d.Name} {d.Get(new ClassicTarget(logic.Player, logic.Level)):X2}/{f.Ram(d.Address):X2}")));
                        // skip to the end of this stretch
                        while (n <= segEnd && Gameplay.PlayerLogicRan(capture.Frames[n - 1], capture.Frames[n])) n++;
                        break;
                    }
                    framesMatched++;
                }
                if (length > 0) output.WriteLine($"stretch from frame {first.Number + 1}: {length} frames");
            }
        }
        output.WriteLine($"{file}: {stretches} stretches, {framesMatched} frames matched, {diverged} diverged, {resynced} re-synced at pending frames");
        Assert.True(framesMatched > 1000);
        Assert.Equal(0, diverged);
    }
}

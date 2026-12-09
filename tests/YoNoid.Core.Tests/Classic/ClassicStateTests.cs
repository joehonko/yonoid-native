using Xunit.Abstractions;
using YoNoid.Core.Game;
using YoNoid.Core.Objects;
using YoNoid.Core.Player;
using YoNoid.Core.Tests.Replay;

namespace YoNoid.Core.Tests.Classic;

/// <summary>
/// N6 step 2: the classic adapter's round trip. Every frame of every capture is loaded into fresh logic state and read
/// back as RAM bytes; every mapped byte must come back unchanged. The later N6 steps keep the state's shape free (level
/// positions, typed flags) as long as this round trip and the replays hold.
/// </summary>
[Trait("Category", "Rom")]
public class ClassicStateTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void Every_captured_frame_survives_the_round_trip()
    {
        string? any = Fixtures.Find("Mesen/captures/level3.csv");
        Skip.If(any == null, "Mesen/captures is missing (git-ignored local files)");
        var playerCells = ClassicState.ObjectColumns(0).Concat(ClassicState.Player).Concat(ClassicState.Level).ToList();
        var allCells = playerCells.Concat(ClassicState.World).Concat(ClassicState.Requests).Concat(ClassicState.Palette)
            .Concat(ClassicState.ScrollBuffers).Concat(ClassicState.Flow).Concat(ClassicState.AllScenes).ToList();
        int files = 0, fullFrames = 0, partialFrames = 0;
        foreach (string path in Directory.GetFiles(Path.GetDirectoryName(any!)!, "*.csv").Order())
        {
            if (Path.GetFileName(path) == "sound-1.csv") continue;   // a different format
            files++;
            foreach (var f in Capture.Load(path).Frames)
            {
                bool full = f.HasFullRam;
                var target = full
                    ? new ClassicTarget(new PlayerState(), new LevelState(), new WorldState(), new FlowState(), scenes: new SceneState())
                    : new ClassicTarget(new PlayerState(), new LevelState());
                ClassicState.Load(f, target);
                var diffs = ClassicState.Differences(full ? allCells : playerCells, target, f);
                Assert.True(diffs.Count == 0, $"{Path.GetFileName(path)} frame {f.Number}: ours/original {string.Join(", ", diffs.Take(12))}");
                if (full) fullFrames++;
                else partialFrames++;
            }
        }
        output.WriteLine($"{files} captures: {fullFrames} full-RAM frames ({allCells.Count} cells) and {partialFrames} partial frames ({playerCells.Count} cells) round-trip unchanged");
        Assert.True(fullFrames > 100_000);
    }

    [Fact]
    public void Cells_have_unique_names()
    {
        var all = ClassicState.ObjectColumns(0).Concat(ClassicState.Player).Concat(ClassicState.Level).Concat(ClassicState.Yoyo)
            .Concat(ClassicState.World).Concat(ClassicState.Requests).Concat(ClassicState.Palette).Concat(ClassicState.ScrollBuffers)
            .Concat(ClassicState.Flow).Concat(ClassicState.AllScenes).ToList();
        var repeated = all.GroupBy(c => c.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.Empty(repeated);
    }
}

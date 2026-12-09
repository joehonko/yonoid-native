using YoNoid.Core.Tests.Content;
using Xunit.Abstractions;
using YoNoid.Core.Player;
using YoNoid.Core.Sprites;
using YoNoid.Core.Tests.Classic;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// The ported sprite list builder against the original's list ($0200-$02FF) in a full-RAM capture: for every frame,
/// build from that frame's object table, with the previous frame's list as the starting point (hidden entries keep
/// their old bytes), and compare all 256 bytes and the rotation.
/// </summary>
[Trait("Category", "Rom")]
public class SpriteListTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/player-run1.csv")]
    [InlineData("Mesen/captures/level2-B.csv")]
    [InlineData("Mesen/captures/level3.csv")]
    [InlineData("Mesen/captures/level4.csv")]
    [InlineData("Mesen/captures/level5.csv")]
    [InlineData("Mesen/captures/level6.csv")]
    [InlineData("Mesen/captures/level7.csv")]
    [InlineData("Mesen/captures/level8.csv")]
    public void Sprite_list_matches_the_original_every_frame(string file)
    {
        var capture = Capture.Require(file);
        string romPath = Fixtures.Require(Fixtures.RomPath);
        var builder = new SpriteListBuilder(TestContent.ClassicFor(NesRom.Load(romPath)).SpriteLayouts);

        int compared = 0, mismatched = 0, sideEntries = 0;
        foreach (var (start, end) in capture.Segments())
            for (int n = start + 1; n <= end; n++)
            {
                var before = capture.Frames[n - 1];
                var after = capture.Frames[n];
                var objects = new ObjectTable();
                ClassicState.LoadObjects(after, objects, ClassicState.Flags, ClassicState.X, ClassicState.Y, ClassicState.Frame);
                var state = new SpriteState
                {
                    FirstSlot = after.Ram(0x8C), SecondSlot = after.Ram(0x7B),
                    Rotation = before.Ram(0x6D), LevelSetOverride = after.Ram(0xE5),
                };
                var oam = new byte[256];
                for (int i = 0; i < 256; i++) oam[i] = before.Ram(0x200 + i);

                // The "draw sprites cut at the top" option only adds a side list: the list itself must not change.
                var withSide = (byte[])oam.Clone();
                var side = new Ppu.SpriteOverride[Ppu.NesPpu.SpriteCount];
                var sideState = new SpriteState { FirstSlot = state.FirstSlot, SecondSlot = state.SecondSlot, Rotation = state.Rotation, LevelSetOverride = state.LevelSetOverride };
                builder.Build(objects, sideState, after.Ram(0xA9), withSide, side);
                sideEntries += side.Count(s => s.Active);

                builder.Build(objects, state, after.Ram(0xA9), oam);
                Assert.Equal(oam, withSide);
                Assert.All(side.Where(s => s.Active), s => Assert.InRange(s.Y, -16, -1));

                var bad = Enumerable.Range(0, 256).Where(i => oam[i] != after.Ram(0x200 + i)).ToList();
                bool differs = state.Rotation != after.Ram(0x6D) || bad.Count > 0;
                if (!Gameplay.PlayerLogicRan(before, after))
                {
                    // Mode changes (death, respawn): the original skips the builder for a frame there (M5). Report only.
                    if (differs) output.WriteLine($"frame {after.Number} (mode {after.Ram(0x70):X2}/{after.Ram(0x71):X2}, not play): rotation {state.Rotation:X2}/{after.Ram(0x6D):X2}");
                    continue;
                }
                compared++;
                if (differs)
                {
                    if (mismatched++ < 12)
                        output.WriteLine($"frame {after.Number} mode {after.Ram(0x70):X2}/{after.Ram(0x71):X2}: rotation {state.Rotation:X2}/{after.Ram(0x6D):X2}, "
                            + $"{bad.Count} bytes differ, first: " + string.Join(" ", bad.Take(8).Select(i => $"[{i:X2}] {oam[i]:X2}/{after.Ram(0x200 + i):X2}"))
                            + $" | 8C={after.Ram(0x8C):X2} 7B={after.Ram(0x7B):X2} frames " + string.Join(" ", Enumerable.Range(0, 16).Select(s => $"{after.Ram(0x600 + s):X2}:{after.Ram(0x630 + s):X2}")));
                }
            }
        output.WriteLine($"{file}: {compared} frames compared, {mismatched} with differences, {sideEntries} cut-at-top pieces");
        Assert.True(compared > 1000);
        Assert.Equal(0, mismatched);
    }
}

using Xunit.Abstractions;
using YoNoid.Core.View;
using YoNoid.Render;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N5 step 3: with a 64 px margin the background lists the same changes inside the original's 256 columns as without
/// one, and adds only cells beside the screen. Those come from the nametable ring the logic streams; if the ring did not
/// hold the level there, nearly every margin cell would differ from the map, so their number stays small (the run-time
/// changes: crumbling floor, collected items).
/// </summary>
[Trait("Category", "Rom")]
public class BackgroundMarginTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/level1-full.csv", false)]
    [InlineData("Mesen/captures/level2-B.csv", true)]
    [InlineData("Mesen/captures/level8-hazards.csv", true)]
    [InlineData("Mesen/captures/level13.csv", true)]
    public void Margins_add_only_cells_beside_the_screen(string file, bool fromMapScreen)
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var graphics = BasePack.Graphics(rom);
        var plain = new FrameViewBuilder { BackgroundBase = graphics };
        var wide = new FrameViewBuilder { BackgroundBase = graphics, BackgroundMargin = BackgroundAdapter.MaxMargin };
        var a = new FrameView();
        var b = new FrameView();
        int frames = 0, framesWithMarginChanges = 0;
        long marginChanges = 0;
        FlowReplay.Run(output, file, fromMapScreen, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            byte first = logic.Level.SpriteOrderHint, second = logic.Objects!.World.SecondSpriteSlot, rotation = r.Before.Ram(0x6D);
            plain.Build(a, r.Flow, first, second, rotation);
            wide.Build(b, r.Flow, first, second, rotation);
            if (a.Effects.PictureOff) return;
            frames++;
            Assert.Equal(a.Background.BandCount, b.Background.BandCount);
            Assert.Equal(a.Background.ScreenChanges, b.Background.ScreenChanges);
            Assert.Equal(0, b.Background.Conflicts - a.Background.Conflicts);
            var inside = a.Background.LevelChanges.ToHashSet();
            int firstColumn = a.Camera.CameraX >> 3, lastColumn = (a.Camera.CameraX + 255) >> 3;
            int extra = 0;
            foreach (var cell in b.Background.LevelChanges)
            {
                if (inside.Remove(cell)) continue;
                Assert.True(cell.X < firstColumn || cell.X > lastColumn, $"frame {r.After.Number}: margin cell {cell} inside the screen (columns {firstColumn}-{lastColumn})");
                extra++;
            }
            Assert.True(inside.Count == 0, $"frame {r.After.Number}: {inside.Count} changes lost with the margin");
            if (extra > 0) framesWithMarginChanges++;
            marginChanges += extra;
        });
        double perFrame = frames == 0 ? 0 : (double)marginChanges / frames;
        output.WriteLine($"{file}: {frames} frames, margin changes on {framesWithMarginChanges} ({perFrame:F2} cells per frame)");
        Assert.True(frames > 1000 && perFrame < 8, "margin cells differ from the map far too often: the ring does not hold the level there");
    }
}

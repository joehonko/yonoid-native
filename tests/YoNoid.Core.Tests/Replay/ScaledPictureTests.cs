using Xunit.Abstractions;
using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Core.Sprites;
using YoNoid.Core.View;
using YoNoid.Render;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N4 step 2: the native renderer at a whole scale. With the base pack the picture is exactly the 1x picture enlarged;
/// with an HD tile layer each game pixel shows the layer's sub-pixels. Checked on replayed frames (every few frames,
/// with the options off).
/// </summary>
[Trait("Category", "Rom")]
public class ScaledPictureTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _layer = Path.Combine(Path.GetTempPath(), "yonoid-hd-layer-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_layer)) Directory.Delete(_layer, true);
    }

    /// <summary>Replays a capture and hands every <paramref name="every"/>-th drawable frame view to <paramref name="onView"/>.</summary>
    private void Replay(NesRom rom, PackGraphics graphics, string file, bool fromMapScreen, int every, Action<FrameView> onView)
    {
        var builder = new FrameViewBuilder { BackgroundBase = graphics };
        var view = new FrameView();
        int n = 0;
        FlowReplay.Run(output, file, fromMapScreen, onFrame: r =>
        {
            var flow = r.Flow;
            var logic = flow.Logic;
            byte rotation = r.Before.Ram(0x6D);
            builder.Build(view, flow, logic.Level.SpriteOrderHint, logic.Objects!.World.SecondSpriteSlot, rotation);
            if (n++ % every == 0) onView(view);
        });
    }

    [SkippableTheory]
    [InlineData("Mesen/captures/level1-full.csv", false, 2)]
    [InlineData("Mesen/captures/contest-level1.csv", false, 3)]
    [InlineData("Mesen/captures/level13.csv", true, 4)]
    public void Base_pack_at_scale_is_the_1x_picture_enlarged(string file, bool fromMapScreen, int scale)
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var graphics = BasePack.Graphics(rom);
        var one = new NativeRenderer(graphics);
        var big = new NativeRenderer(graphics) { Scale = scale };
        var small = new byte[256 * 240];
        var large = new byte[big.PictureWidth * big.PictureHeight];
        int checkedFrames = 0;
        Replay(rom, graphics, file, fromMapScreen, every: 7, view =>
        {
            one.Render(view, small);
            big.Render(view, large);
            int w = big.PictureWidth;
            for (int i = 0; i < large.Length; i++)
            {
                int x = i % w / scale, y = i / w / scale;
                if (large[i] != small[y * 256 + x]) Assert.Fail($"{file}: at {scale}x picture pixel ({i % w},{i / w}) is {large[i]:X2}, game pixel ({x},{y}) is {small[y * 256 + x]:X2}");
            }
            checkedFrames++;
        });
        output.WriteLine($"{checkedFrames} frames equal at {scale}x");
        Assert.True(checkedFrames > 100);
    }

    /// <summary>
    /// Time per picture (RGB, as the game window asks for it) at each scale over replayed level 1 play. Reported in the
    /// test output; fails only if 4x is far too slow for 60 pictures a second.
    /// </summary>
    [SkippableFact]
    public void Render_time_per_scale()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var graphics = BasePack.Graphics(rom);
        int[] scales = [1, 2, 4, 8];
        var renderers = scales.Select(s => new NativeRenderer(graphics) { Scale = s }).ToArray();
        var buffers = renderers.Select(r => new int[r.PictureWidth * r.PictureHeight]).ToArray();
        var ticks = new long[scales.Length];
        int frames = 0;
        Replay(rom, graphics, "Mesen/captures/level1-full.csv", false, every: 20, view =>
        {
            if (view.Effects.PictureOff) return;
            for (int i = 0; i < scales.Length; i++)
            {
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                renderers[i].Render(view, buffers[i]);
                ticks[i] += System.Diagnostics.Stopwatch.GetTimestamp() - start;
            }
            frames++;
        });
        double Ms(int i) => ticks[i] * 1000.0 / System.Diagnostics.Stopwatch.Frequency / frames;
        for (int i = 0; i < scales.Length; i++) output.WriteLine($"{scales[i]}x: {Ms(i):F2} ms per picture ({frames} pictures)");
        Assert.True(Ms(Array.IndexOf(scales, 4)) < 12, $"4x takes {Ms(2):F2} ms per picture");
    }

    /// <summary>
    /// A layer with every CHR sheet at 2x: each tile pixel becomes 2x2, with the bottom-right sub-pixel made transparent
    /// (value 0). At 2x the top-left sub-pixel of every game pixel is the 1x picture and the others may differ; at 1x the
    /// renderer samples the top-left sub-pixel, so the picture is the 1x base picture.
    /// </summary>
    [SkippableFact]
    public void Hd_tile_layer_shows_its_sub_pixels()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var baseGraphics = BasePack.Graphics(rom);
        var basePack = baseGraphics.Stack.Base;
        var layer = new PackBuilder("test", null) { IsLayer = true, Name = "2x checker" };
        foreach (string path in basePack.Manifest.Files.Keys.Where(f => f.StartsWith("chr/")))
        {
            var sheet = basePack.LoadImage(path);
            var pixels = new byte[256 * 256];
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 256; x++)
                    pixels[y * 256 + x] = (x & 1) == 1 && (y & 1) == 1 ? (byte)0 : sheet.Indices![(y / 2) * 128 + x / 2];
            layer.AddImage(path, PngImage.CreateIndexed(256, 256, pixels, sheet.Palette!));
        }
        layer.Write(_layer);
        var stack = new PackStack(basePack, [AssetPack.Load(_layer)]);
        Assert.Empty(PackValidator.Validate(stack.Layers[0], new PackStack(basePack)));
        var hd = new PackGraphics(stack);

        var reference = new NativeRenderer(baseGraphics);
        var hdAt1 = new NativeRenderer(hd);
        var hdAt2 = new NativeRenderer(hd) { Scale = 2 };
        var expected = new byte[256 * 240];
        var at1 = new byte[256 * 240];
        var at2 = new byte[512 * 480];
        long differing = 0;
        int frames = 0;
        Replay(rom, baseGraphics, "Mesen/captures/level1-full.csv", false, every: 11, view =>
        {
            reference.Render(view, expected);
            hdAt1.Render(view, at1);
            Assert.True(expected.AsSpan().SequenceEqual(at1), "at 1x the HD layer must sample its top-left sub-pixels");
            hdAt2.Render(view, at2);
            for (int y = 0; y < 240; y++)
                for (int x = 0; x < 256; x++)
                {
                    Assert.Equal(expected[y * 256 + x], at2[(2 * y) * 512 + 2 * x]);
                    if (at2[(2 * y + 1) * 512 + 2 * x + 1] != expected[y * 256 + x]) differing++;
                }
            frames++;
        });
        output.WriteLine($"{frames} frames; {differing} bottom-right sub-pixels differ from the 1x picture");
        Assert.True(differing > frames * 1000L, "the layer's transparent sub-pixels should show");
    }
}

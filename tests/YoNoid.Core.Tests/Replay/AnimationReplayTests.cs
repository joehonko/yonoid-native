using Xunit.Abstractions;
using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Core.View;
using YoNoid.Render;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N4 step 5: animations as pack data, in replayed play. A test layer gives every fixed picture an animation: the
/// picture itself for 3 steps, then an extra full-colour image for 2, looping. The extra image's colour is no system
/// colour, so it can be found in the RGB picture: it must show exactly on the frames where some object is in its
/// extra part (timed from when the object switched to its picture), and never otherwise.
/// </summary>
[Trait("Category", "Rom")]
public class AnimationReplayTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _layer = Path.Combine(Path.GetTempPath(), "yonoid-anim-layer-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_layer)) Directory.Delete(_layer, true);
    }

    [SkippableFact]
    public void Extra_frames_show_on_the_steps_the_animation_says()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var baseGraphics = BasePack.Graphics(rom);
        var basePack = baseGraphics.Stack.Base;
        var layer = new PackBuilder("test", null) { IsLayer = true, Name = "extra frames" };
        layer.AddImage("frames/extra.png", PngImage.CreateArgb(8, 8, Enumerable.Repeat(unchecked((int)0xFFFF00FF), 64).ToArray()));
        layer.Frames.Frames["test.extra"] = new FrameEntry { File = "frames/extra.png", Width = 8, Height = 8, OriginX = 4, OriginY = 8 };
        foreach (string id in basePack.Frames.Layouts.Keys.Where(k => k.StartsWith("fx.", StringComparison.Ordinal)))
            layer.Animations.Animations[id] = new Animation
            {
                Frames = [new AnimationFrame { Image = id, Ticks = 3 }, new AnimationFrame { Image = "test.extra", Ticks = 2 }],
            };
        layer.Write(_layer);
        var stack = new PackStack(basePack, [AssetPack.Load(_layer)]);
        Assert.Empty(PackValidator.Validate(stack.Layers[0], new PackStack(basePack)));
        var graphics = new PackGraphics(stack);
        var renderer = new NativeRenderer(graphics) { WholeFrameSprites = true };
        var system = graphics.SystemColors.ToHashSet();

        var builder = new FrameViewBuilder { BackgroundBase = baseGraphics };
        var view = new FrameView();
        var rgb = new int[256 * 240];
        var since = new Dictionary<int, (int Picture, int Tick)>();
        int shown = 0, notShown = 0, unsure = 0;
        FlowReplay.Run(output, "Mesen/captures/level1-full.csv", false, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            builder.Build(view, r.Flow, logic.Level.SpriteOrderHint, logic.Objects!.World.SecondSpriteSlot, r.Before.Ram(0x6D));
            renderer.Render(view, rgb);
            if (view.Effects.PictureOff) return;
            // The expected state, worked out independently: per object, steps since its picture last changed.
            bool expectInside = false, expectAnywhere = false;
            foreach (var e in view.EntitySpan)
            {
                if (!since.TryGetValue(e.Id, out var s) || s.Picture != e.Picture) since[e.Id] = s = (e.Picture, view.Tick);
                if (e.Picture >= 0x80 || (view.Tick - s.Tick) % 5 < 3) continue;
                expectAnywhere = true;
                int x = NativeRenderer.TrueX(e.X, e.Flags), y = NativeRenderer.TrueY(e.Y, e.Flags);
                if (x is >= 16 and < 240 && y is >= 40 and < 200 && !e.BehindBackground) expectInside = true;
            }
            bool drawn = rgb.Any(c => !system.Contains(c));
            if (expectInside)
            {
                Assert.True(drawn, $"frame {r.After.Number}: an object is in its extra frame but no extra image shows");
                shown++;
            }
            else if (!expectAnywhere)
            {
                Assert.False(drawn, $"frame {r.After.Number}: an extra image shows although no object is in its extra frame");
                notShown++;
            }
            else unsure++;   // in its extra frame but near an edge or under the status bar: may be clipped
        });
        output.WriteLine($"extra image shown on {shown} frames, absent on {notShown}, {unsure} near an edge not judged");
        Assert.True(shown > 500 && notShown > 500);
    }
}

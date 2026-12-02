using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;

namespace YoNoid.Assets.Tests;

/// <summary>Pack animations (N4): timing of loop and hold, loading through the stack, validation.</summary>
public class AnimationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "yonoid-anim-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static Animation Walk(string end) => new()
    {
        End = end,
        Frames = [new AnimationFrame { Image = "fx.17", Ticks = 3 }, new AnimationFrame { Image = "noid.walk.2b", Ticks = 2 }],
    };

    [Theory]
    [InlineData(0, "fx.17"), InlineData(2, "fx.17"), InlineData(3, "noid.walk.2b"), InlineData(4, "noid.walk.2b"), InlineData(5, "fx.17"), InlineData(13, "noid.walk.2b")]
    public void Loop_starts_again(int elapsed, string image) => Assert.Equal(image, Walk(Animation.Loop).FrameAt(elapsed).Image);

    [Theory]
    [InlineData(0, "fx.17"), InlineData(3, "noid.walk.2b"), InlineData(5, "noid.walk.2b"), InlineData(500, "noid.walk.2b")]
    public void Hold_stays_on_the_last_frame(int elapsed, string image) => Assert.Equal(image, Walk(Animation.Hold).FrameAt(elapsed).Image);

    private static PngImage Indexed(int w, int h) => PngImage.CreateIndexed(w, h, new byte[w * h], Enumerable.Range(0, 16).Select(i => unchecked((int)0xFF000000) | i).ToArray());

    private void WriteBase()
    {
        var b = new PackBuilder("test", null);
        b.Palettes.SystemColors = Enumerable.Range(0, 64).Select(i => "#000000").ToList();
        b.Frames.Layouts["fx.17"] = [new FramePiece { Tile = 0x40 }];
        b.Write(Path.Combine(_dir, "base"));
    }

    [Fact]
    public void Layer_animation_loads_and_validates()
    {
        WriteBase();
        var b = new PackBuilder("test", null) { IsLayer = true };
        b.AddImage("frames/extra.png", Indexed(8, 16));
        b.Frames.Frames["noid.walk.2b"] = new FrameEntry { File = "frames/extra.png", Width = 8, Height = 16 };
        b.Animations.Animations["fx.17"] = Walk(Animation.Loop);
        b.Write(Path.Combine(_dir, "layer"));
        var stack = PackStack.Load(Path.Combine(_dir, "base"), [Path.Combine(_dir, "layer")]);
        Assert.Equal(2, stack.Animation("fx.17")!.Frames.Count);
        Assert.Null(stack.Animation("fx.18"));
        Assert.Empty(PackValidator.Validate(stack.Layers[0], new PackStack(stack.Base)));
    }

    [Fact]
    public void Animation_problems_are_reported()
    {
        WriteBase();
        var b = new PackBuilder("test", null) { IsLayer = true };
        b.Animations.Animations["noid"] = Walk(Animation.Loop);
        b.Animations.Animations["fx.17"] = new Animation { End = "bounce", Frames = [new AnimationFrame { Image = "nowhere", Ticks = 0 }] };
        b.Animations.Animations["fx.20"] = new Animation();
        b.Write(Path.Combine(_dir, "layer"));
        var problems = PackValidator.Validate(AssetPack.Load(Path.Combine(_dir, "layer")), PackStack.Load(Path.Combine(_dir, "base")));
        var errors = problems.Where(p => p.Severity == ProblemSeverity.Error).Select(p => p.Message).ToList();
        Assert.Contains(errors, m => m.Contains("'noid' is not a layout id"));
        Assert.Contains(errors, m => m.Contains("end must be"));
        Assert.Contains(errors, m => m.Contains("lasts 0 steps"));
        Assert.Contains(errors, m => m.Contains("image nowhere is in no pack"));
        Assert.Contains(errors, m => m.Contains("fx.20: no frames"));
        Assert.Contains(problems, p => p.Severity == ProblemSeverity.Warning && p.Message.Contains("animation fx.20") && p.Message.Contains("never shows"));
    }
}

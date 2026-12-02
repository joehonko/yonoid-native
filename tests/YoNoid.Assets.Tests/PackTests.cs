using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;

namespace YoNoid.Assets.Tests;

public class PackTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "yonoid-pack-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static PngImage FrameImage(int width = 8, int height = 16)
    {
        var palette = new int[16];
        for (int i = 1; i < 16; i++) palette[i] = unchecked((int)0xFF000000) | (i * 0x101010);
        var pixels = new byte[width * height];
        pixels[0] = 1;
        pixels[^1] = 5;
        return PngImage.CreateIndexed(width, height, pixels, palette);
    }

    /// <summary>A small but complete pack: one frame, palettes, one chr sheet.</summary>
    private PackBuilder BuildPack()
    {
        var b = new PackBuilder("test", "AC488A7A");
        b.Palettes.SystemColors = Enumerable.Range(0, 64).Select(i => $"#{i * 4:X2}{i * 2:X2}{i:X2}").ToList();
        b.Palettes.Screens.Add(Enumerable.Range(0, 32).ToList());
        b.Palettes.SpriteVariants["player.hurt"] = new SpriteVariant { Slot = 1, Colors = [0x12, 0x27, 0x06] };
        string key = new FrameKey(true, 0, 0x17, 25, 3).ToString();
        b.AddImage("frames/a.png", FrameImage());
        b.Frames.Layouts["fx.17"] = [new FramePiece { Dx = -4, Dy = -16, Tile = 0x40, Slot = 1 }];
        b.Frames.Frames[key] = new FrameEntry
        {
            File = "frames/a.png", Width = 8, Height = 16, OriginX = 4, OriginY = 16,
        };
        b.AddImage(AssetPack.ChrBankPath(0), FrameImage(128, 128));
        b.Counts["frames"] = 1;
        return b;
    }

    [Fact]
    public void Written_pack_loads_and_validates()
    {
        var manifest = BuildPack().Write(_dir);
        var pack = AssetPack.Load(_dir);
        Assert.Equal(manifest.Files, pack.Manifest.Files);
        Assert.Equal("AC488A7A", pack.Manifest.SourceRomCrc32);
        Assert.Equal(0x000000, pack.Palettes.Rgb(0));
        Assert.Equal("#040201", pack.Palettes.SystemColors[1]);
        var frame = pack.Frames.Frames["fx.17@25-3"];
        Assert.Equal(16, pack.LoadImage(frame.File).Height);
        Assert.Empty(PackValidator.Validate(pack));
    }

    [Fact]
    public void Writing_twice_gives_identical_files()
    {
        BuildPack().Write(_dir);
        string second = _dir + "-2";
        try
        {
            BuildPack().Write(second);
            foreach (string f in Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories))
                Assert.Equal(File.ReadAllBytes(f), File.ReadAllBytes(Path.Combine(second, Path.GetRelativePath(_dir, f))));
        }
        finally { if (Directory.Exists(second)) Directory.Delete(second, true); }
    }

    [Fact]
    public void Changed_missing_and_unlisted_files_are_reported()
    {
        BuildPack().Write(_dir);
        File.AppendAllText(Path.Combine(_dir, "palettes.json"), " ");
        File.Delete(Path.Combine(_dir, "chr", "bank00.png"));
        File.WriteAllText(Path.Combine(_dir, "extra.txt"), "x");
        var problems = PackValidator.Validate(AssetPack.Load(_dir)).Select(p => p.ToString()).ToList();
        Assert.Contains(problems, p => p.Contains("palettes.json does not match its hash"));
        Assert.Contains(problems, p => p.Contains("chr/bank00.png is listed in the manifest but missing"));
        Assert.Contains(problems, p => p.Contains("Warning") && p.Contains("extra.txt"));
    }

    [Fact]
    public void Bad_palettes_and_frames_are_reported()
    {
        var b = BuildPack();
        b.Palettes.SystemColors[3] = "red";
        b.Palettes.Screens.Add([1, 2, 3]);
        b.Palettes.SpriteVariants["bad"] = new SpriteVariant { Slot = 7, Colors = [1] };
        b.AddImage("frames/wrong-size.png", FrameImage(8, 8));
        b.Frames.Frames["fx.18@25-3"] = new FrameEntry { File = "frames/wrong-size.png", Width = 8, Height = 16 };
        b.Frames.Layouts["fx.18"] = [new FramePiece { Slot = 9 }];
        b.Frames.Frames["nonsense"] = new FrameEntry { File = "frames/a.png", Width = 8, Height = 16 };
        b.Frames.Frames["fx.19@25-3"] = new FrameEntry { File = "frames/nope.png", Width = 8, Height = 16 };
        b.Write(_dir);
        var errors = PackValidator.Validate(AssetPack.Load(_dir)).Where(p => p.Severity == ProblemSeverity.Error).Select(p => p.Message).ToList();
        Assert.Contains(errors, e => e.Contains("system colour 3"));
        Assert.Contains(errors, e => e.Contains("screen palette 1"));
        Assert.Contains(errors, e => e.Contains("sprite variant bad"));
        Assert.Contains(errors, e => e.Contains("frame fx.18@25-3") && e.Contains("8x8"));
        Assert.Contains(errors, e => e.Contains("slot 9"));
        Assert.Contains(errors, e => e.Contains("'nonsense' is not a valid frame key"));
        Assert.Contains(errors, e => e.Contains("fx.19@25-3") && e.Contains("missing"));
    }

    [Fact]
    public void Unsupported_format_and_missing_manifest_are_refused()
    {
        Directory.CreateDirectory(_dir);
        Assert.Throws<FileNotFoundException>(() => AssetPack.Load(_dir));
        File.WriteAllText(Path.Combine(_dir, "manifest.json"), "{\"format\": 99}");
        File.WriteAllText(Path.Combine(_dir, "palettes.json"), "{}");
        Assert.Contains("99", Assert.Throws<NotSupportedException>(() => AssetPack.Load(_dir)).Message);
    }

    [Fact]
    public void Builder_rejects_bad_paths_and_conflicting_duplicates()
    {
        var b = new PackBuilder("t", null);
        Assert.Throws<ArgumentException>(() => b.Add("../x.png", [1]));
        Assert.Throws<ArgumentException>(() => b.Add("manifest.json", [1]));
        b.Add("a.bin", [1, 2]);
        b.Add("a.bin", [1, 2]);   // the same content twice is fine (shared frame images)
        Assert.Throws<InvalidOperationException>(() => b.Add("a.bin", [3]));
    }

    [Theory]
    [InlineData("fx.17@25-3", true, 0, 0x17, 25, 3)]
    [InlineData("ls0a.85@31-0", false, 0x0A, 0x85, 31, 0)]
    [InlineData("ls10.ff@1-2", false, 0x10, 0xFF, 1, 2)]
    public void Frame_keys_round_trip(string text, bool isFixed, int set, int picture, int sprite, int background)
    {
        Assert.True(FrameKey.TryParse(text, out var key));
        Assert.Equal(new FrameKey(isFixed, set, picture, sprite, background), key);
        Assert.Equal(text, key.ToString());
    }

    [Theory]
    [InlineData("fx.17")]
    [InlineData("fx.17@25")]
    [InlineData("fx.7@25-3")]      // not the canonical two-digit form
    [InlineData("zz.17@25-3")]
    [InlineData("fx.17@a-3")]
    public void Bad_frame_keys_are_refused(string text) => Assert.False(FrameKey.TryParse(text, out _));
}

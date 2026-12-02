using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;

namespace YoNoid.Assets.Tests;

/// <summary>The art workflow tools (N4): exporting a starter layer and sealing a layer after editing it.</summary>
public class ArtToolsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "yonoid-art-test-" + Guid.NewGuid().ToString("N"));
    private string Base => Path.Combine(_dir, "base");
    private string Art => Path.Combine(_dir, "art");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static PngImage Indexed(int w, int h, byte value)
    {
        var palette = Enumerable.Range(0, 16).Select(i => unchecked((int)0xFF000000) | i * 0x0F0F0F).ToArray();
        var pixels = new byte[w * h];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = (byte)(i % 3 == 0 ? value : 0);
        return PngImage.CreateIndexed(w, h, pixels, palette);
    }

    private AssetPack WriteBase()
    {
        var b = new PackBuilder("test", null);
        b.Palettes.SystemColors = Enumerable.Range(0, 64).Select(i => "#000000").ToList();
        b.Frames.Layouts["fx.17"] = [new FramePiece { Dx = -4, Dy = -16, Tile = 0x40, Slot = 1 }];
        b.Frames.Layouts["fx.18"] = [new FramePiece { Dx = -4, Dy = -16, Tile = 0x42, Slot = 1 }];
        b.Frames.Layouts["ls0a.85"] = [new FramePiece { Dx = -4, Dy = -16, Tile = 0x44, Slot = 2 }];
        b.AddImage("frames/common.png", Indexed(8, 16, 5));
        b.AddImage("frames/rare.png", Indexed(8, 16, 6));
        // fx.17: two bank combinations share the common image, one has another.
        b.Frames.Frames["fx.17@1-1"] = new FrameEntry { File = "frames/rare.png", Width = 8, Height = 16, OriginX = 4, OriginY = 16 };
        b.Frames.Frames["fx.17@25-3"] = new FrameEntry { File = "frames/common.png", Width = 8, Height = 16, OriginX = 4, OriginY = 16 };
        b.Frames.Frames["fx.17@25-4"] = new FrameEntry { File = "frames/common.png", Width = 8, Height = 16, OriginX = 4, OriginY = 16 };
        b.Frames.Frames["fx.18@25-3"] = new FrameEntry { File = "frames/rare.png", Width = 8, Height = 16, OriginX = 4, OriginY = 16 };
        b.Frames.Frames["ls0a.85@25-3"] = new FrameEntry { File = "frames/rare.png", Width = 8, Height = 16, OriginX = 4, OriginY = 16 };
        b.AddImage(AssetPack.ChrBankPath(0), Indexed(128, 128, 1));
        b.AddImage(AssetPack.ChrBankPath(1), Indexed(128, 128, 2));
        b.Counts["chrBanks"] = 2;
        b.Write(Base);
        return AssetPack.Load(Base);
    }

    [Fact]
    public void Export_writes_a_valid_layer_with_enlarged_images()
    {
        var basePack = WriteBase();
        var (frames, sheets) = ArtTools.ExportStarter(basePack, Art, 4, ["fx.*"], [1], "my art");
        Assert.Equal((2, 1), (frames, sheets));
        var layer = AssetPack.Load(Art);
        Assert.True(layer.Manifest.IsLayer);
        Assert.Equal("my art", layer.Manifest.Name);
        Assert.Empty(PackValidator.Validate(layer, new PackStack(basePack)));
        Assert.Equal(["fx.17", "fx.18"], layer.Frames.Frames.Keys);
        var entry = layer.Frames.Frames["fx.17"];
        Assert.Equal((32, 64, 16, 64, 4), (entry.Width, entry.Height, entry.OriginX, entry.OriginY, entry.Scale));
        // The most shared image was chosen, and enlarged pixel by pixel.
        var image = layer.LoadImage(entry.File);
        var source = basePack.LoadImage("frames/common.png");
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 32; x++) Assert.Equal(source.Indices![y / 4 * 8 + x / 4], image.Indices![y * 32 + x]);
        Assert.Equal(512, layer.LoadImage(AssetPack.ChrBankPath(1)).Width);
        Assert.False(layer.Has(AssetPack.ChrBankPath(0)));
    }

    [Fact]
    public void Export_never_overwrites_and_needs_a_match()
    {
        var basePack = WriteBase();
        Directory.CreateDirectory(Art);
        File.WriteAllText(Path.Combine(Art, "mine.txt"), "my drawing");
        Assert.Throws<InvalidOperationException>(() => ArtTools.ExportStarter(basePack, Art, 2, null, []));
        Assert.Equal("my drawing", File.ReadAllText(Path.Combine(Art, "mine.txt")));
        Assert.Throws<ArgumentException>(() => ArtTools.ExportStarter(basePack, Path.Combine(_dir, "none"), 2, ["fx.99"], []));
        Assert.Throws<ArgumentException>(() => ArtTools.ExportStarter(basePack, Path.Combine(_dir, "none2"), 2, null, [7]));
    }

    [Theory]
    [InlineData("fx.17", "fx.17", true), InlineData("fx.17", "fx.1*", true), InlineData("ls0a.85", "fx.*", false), InlineData("ls0a.85", "*", true), InlineData("fx.17", "fx.1", false)]
    public void Patterns_match_layout_ids(string id, string pattern, bool matches) => Assert.Equal(matches, ArtTools.Matches(id, pattern));

    [Fact]
    public void Seal_lists_edited_added_and_removed_files()
    {
        var basePack = WriteBase();
        ArtTools.ExportStarter(basePack, Art, 2, ["fx.17", "fx.18"], []);
        // Edit one image, add a new one by hand (with its frames.json entry), delete another.
        PngCodec.Save(Path.Combine(Art, "frames", "fx.17.png"), Indexed(16, 32, 9));
        PngCodec.Save(Path.Combine(Art, "frames", "extra.png"), PngImage.CreateArgb(16, 32, new int[16 * 32]));
        File.Delete(Path.Combine(Art, "frames", "fx.18.png"));
        string framesJson = Path.Combine(Art, AssetPack.FramesFileName);
        var frames = System.Text.Json.JsonSerializer.Deserialize<FramesFile>(File.ReadAllText(framesJson), PackJson.Options)!;
        frames.Frames.Remove("fx.18");
        frames.Frames["noid.extra"] = new FrameEntry { File = "frames/extra.png", Width = 16, Height = 32, OriginX = 8, OriginY = 32, Scale = 2 };
        File.WriteAllText(framesJson, System.Text.Json.JsonSerializer.Serialize(frames, PackJson.Options));
        Assert.NotEmpty(PackValidator.Validate(AssetPack.Load(Art), new PackStack(basePack)));

        var manifest = ArtTools.Seal(Art);
        Assert.Equal(["frames.json", "frames/extra.png", "frames/fx.17.png"], manifest.Files.Keys);
        Assert.True(manifest.IsLayer);
        Assert.Empty(PackValidator.Validate(AssetPack.Load(Art), new PackStack(basePack)));
    }
}

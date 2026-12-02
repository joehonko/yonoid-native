using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;

namespace YoNoid.Assets.Tests;

/// <summary>Layer packs and the pack stack (N4): loading without palettes, lookups top first, validation of layer content.</summary>
public class LayerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "yonoid-layer-test-" + Guid.NewGuid().ToString("N"));
    private string Base => Path.Combine(_dir, "base");
    private string Layer(int n) => Path.Combine(_dir, "layer" + n);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static PngImage Indexed(int width, int height, byte value = 1, int entries = 16)
    {
        var palette = new int[entries];
        for (int i = 1; i < entries; i++) palette[i] = unchecked((int)0xFF000000) | (i * 0x101010);
        var pixels = new byte[width * height];
        Array.Fill(pixels, value);
        return PngImage.CreateIndexed(width, height, pixels, palette);
    }

    private static PngImage Argb(int width, int height) => PngImage.CreateArgb(width, height, Enumerable.Repeat(unchecked((int)0xFF336699), width * height).ToArray());

    private void WriteBase()
    {
        var b = new PackBuilder("test", "AC488A7A");
        b.Palettes.SystemColors = Enumerable.Range(0, 64).Select(i => $"#{i:X2}0000").ToList();
        b.Palettes.Screens.Add(Enumerable.Range(0, 32).ToList());
        b.Frames.Layouts["fx.17"] = [new FramePiece { Dx = -4, Dy = -16, Tile = 0x40, Slot = 1 }];
        b.Frames.Layouts["fx.18"] = [new FramePiece { Dx = -4, Dy = -16, Tile = 0x42, Slot = 1 }];
        b.AddImage("frames/a.png", Indexed(8, 16));
        b.AddImage("frames/b.png", Indexed(8, 16, 2));
        b.Frames.Frames["fx.17@25-3"] = new FrameEntry { File = "frames/a.png", Width = 8, Height = 16, OriginX = 4, OriginY = 16 };
        b.Frames.Frames["fx.18@25-3"] = new FrameEntry { File = "frames/b.png", Width = 8, Height = 16, OriginX = 4, OriginY = 16 };
        b.AddImage(AssetPack.ChrBankPath(0), Indexed(128, 128, 1, 4));
        b.AddImage(AssetPack.ChrBankPath(1), Indexed(128, 128, 2, 4));
        b.Counts["chrBanks"] = 2;
        b.Write(Base);
    }

    /// <summary>A layer with a 4x image for picture $17 (any banks), an RGBA free-named image and a 2x CHR sheet for bank 1.</summary>
    private void WriteLayer(int n)
    {
        var b = new PackBuilder("test", null) { IsLayer = true, Name = "hd test " + n };
        b.AddImage("frames/noid-4x.png", Indexed(32, 64));
        b.Frames.Frames["fx.17"] = new FrameEntry { File = "frames/noid-4x.png", Width = 32, Height = 64, OriginX = 16, OriginY = 64, Scale = 4 };
        b.AddImage("frames/extra.png", Argb(32, 64));
        b.Frames.Frames["noid.walk.2b"] = new FrameEntry { File = "frames/extra.png", Width = 32, Height = 64, OriginX = 16, OriginY = 64, Scale = 4, Behind = true };
        b.AddImage(AssetPack.ChrBankPath(1), Indexed(256, 256, 3, 4));
        b.Write(Layer(n));
    }

    [Fact]
    public void Layer_without_palettes_loads_and_the_stack_reads_through_it()
    {
        WriteBase();
        WriteLayer(1);
        var layer = AssetPack.Load(Layer(1));
        Assert.True(layer.Manifest.IsLayer);
        Assert.Equal("hd test 1", layer.Manifest.Name);
        Assert.False(layer.HasPalettes);
        Assert.False(File.Exists(Path.Combine(Layer(1), AssetPack.PalettesFileName)));

        var stack = PackStack.Load(Base, [Layer(1)]);
        Assert.Same(stack.Base.Palettes, stack.Palettes);
        Assert.Equal(0x010000, stack.Palettes.Rgb(1));
        // A file the layer holds comes from the layer, others from the base.
        Assert.Same(stack.Layers[0], stack.Owner(AssetPack.ChrBankPath(1)));
        Assert.Same(stack.Base, stack.Owner(AssetPack.ChrBankPath(0)));
        Assert.Equal(256, stack.LoadImage(AssetPack.ChrBankPath(1)).Width);
        Assert.Null(stack.Owner("chr/bank05.png"));
        // Layouts still come from the base.
        Assert.Equal(0x40, stack.Layout("fx.17")![0].Tile);
        Assert.Null(stack.Layout("fx.99"));
    }

    [Fact]
    public void Frames_are_found_top_first_by_key_then_layout_id()
    {
        WriteBase();
        WriteLayer(1);
        var stack = PackStack.Load(Base, [Layer(1)]);
        // The layer's layout-id image replaces the base's exact key for any banks.
        var found = stack.FindFrame(new FrameKey(true, 0, 0x17, 25, 3))!.Value;
        Assert.Same(stack.Layers[0], found.Pack);
        Assert.Equal(4, found.Entry.ScaleOrOne);
        Assert.Same(stack.Layers[0], stack.FindFrame(new FrameKey(true, 0, 0x17, 7, 9))!.Value.Pack);
        // A picture the layer does not touch comes from the base.
        var other = stack.FindFrame(new FrameKey(true, 0, 0x18, 25, 3))!.Value;
        Assert.Same(stack.Base, other.Pack);
        Assert.Equal(1, other.Entry.ScaleOrOne);
        // The base only answers exact keys.
        Assert.Null(stack.FindFrame(new FrameKey(true, 0, 0x18, 7, 9)));
        Assert.True(stack.FindImage("noid.walk.2b")!.Value.Entry.Behind);
    }

    [Fact]
    public void Later_layer_wins_and_an_exact_key_in_it_beats_its_own_layout_id()
    {
        WriteBase();
        WriteLayer(1);
        var b = new PackBuilder("test", null) { IsLayer = true };
        b.AddImage("frames/x.png", Indexed(16, 32));
        b.Frames.Frames["fx.17@25-3"] = new FrameEntry { File = "frames/x.png", Width = 16, Height = 32, OriginX = 8, OriginY = 32, Scale = 2 };
        b.Frames.Frames["fx.17"] = new FrameEntry { File = "frames/x.png", Width = 16, Height = 32, OriginX = 8, OriginY = 32, Scale = 1 };
        b.Write(Layer(2));
        var stack = PackStack.Load(Base, [Layer(1), Layer(2)]);
        Assert.Equal(2, stack.FindFrame(new FrameKey(true, 0, 0x17, 25, 3))!.Value.Entry.Scale);
        Assert.Equal(1, stack.FindFrame(new FrameKey(true, 0, 0x17, 1, 1))!.Value.Entry.Scale);
        Assert.Equal([stack.Layers[1], stack.Layers[0], stack.Base], stack.TopDown);
    }

    [Fact]
    public void Base_and_layer_roles_are_checked()
    {
        WriteBase();
        WriteLayer(1);
        Assert.Throws<FormatException>(() => PackStack.Load(Layer(1)));
        Assert.Throws<FormatException>(() => PackStack.Load(Base, [Base]));
    }

    [Fact]
    public void A_good_layer_validates_clean()
    {
        WriteBase();
        WriteLayer(1);
        var below = PackStack.Load(Base);
        Assert.Empty(PackValidator.Validate(AssetPack.Load(Base)));
        Assert.Empty(PackValidator.Validate(AssetPack.Load(Layer(1)), below));
    }

    [Fact]
    public void Layer_problems_are_reported()
    {
        WriteBase();
        var b = new PackBuilder("test", null) { IsLayer = true };
        b.AddImage("frames/a.png", Indexed(8, 16));
        b.Frames.Frames["fx.5a"] = new FrameEntry { File = "frames/a.png", Width = 8, Height = 16 };              // no such picture below
        b.Frames.Frames["Bad Name!"] = new FrameEntry { File = "frames/a.png", Width = 8, Height = 16 };
        b.Frames.Frames["fx.17"] = new FrameEntry { File = "frames/a.png", Width = 8, Height = 16, Scale = 9 };
        b.AddImage("frames/wrong.png", Indexed(8, 16, 1, 4));
        b.Frames.Frames["fx.18"] = new FrameEntry { File = "frames/wrong.png", Width = 8, Height = 16 };
        b.AddImage(AssetPack.ChrBankPath(0), Indexed(200, 200, 1, 4));
        b.AddImage(AssetPack.ChrBankPath(1), Argb(128, 128));
        b.Write(Layer(1));
        var problems = PackValidator.Validate(AssetPack.Load(Layer(1)), PackStack.Load(Base));
        var errors = problems.Where(p => p.Severity == ProblemSeverity.Error).Select(p => p.Message).ToList();
        var warnings = problems.Where(p => p.Severity == ProblemSeverity.Warning).Select(p => p.Message).ToList();
        Assert.Contains(warnings, m => m.Contains("fx.5a") && m.Contains("never shows"));
        Assert.Contains(errors, m => m.Contains("'Bad Name!' is not a valid frame key"));
        Assert.Contains(errors, m => m.Contains("scale 9"));
        Assert.Contains(errors, m => m.Contains("fx.18") && m.Contains("expected 16"));
        Assert.Contains(errors, m => m.Contains("bank00.png is 200x200"));
        Assert.Contains(errors, m => m.Contains("bank01.png must be an indexed image"));
        Assert.Equal(5, errors.Count);
    }

    [Fact]
    public void Base_pack_rules_stay_strict()
    {
        var b = new PackBuilder("test", null);
        b.Palettes.SystemColors = Enumerable.Range(0, 64).Select(i => "#000000").ToList();
        b.Frames.Layouts["fx.17"] = [new FramePiece { Tile = 0x40 }];
        b.AddImage("frames/a.png", Argb(8, 16));
        b.Frames.Frames["fx.17"] = new FrameEntry { File = "frames/a.png", Width = 8, Height = 16 };
        b.Frames.Frames["fx.17@25-3"] = new FrameEntry { File = "frames/a.png", Width = 8, Height = 16, Scale = 2 };
        b.AddImage(AssetPack.ChrBankPath(0), Indexed(256, 256, 1, 4));
        b.Write(Base);
        var errors = PackValidator.Validate(AssetPack.Load(Base)).Where(p => p.Severity == ProblemSeverity.Error).Select(p => p.Message).ToList();
        Assert.Contains(errors, m => m.Contains("'fx.17' is not a valid frame key"));
        Assert.Contains(errors, m => m.Contains("layer packs only"));
        Assert.Contains(errors, m => m.Contains("must be an indexed image"));
        Assert.Contains(errors, m => m.Contains("base pack's sheets are 128x128"));
    }
}

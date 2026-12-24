using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Core.Tests.Content;
using YoNoid.Render;

namespace YoNoid.Core.Tests;

/// <summary>What the game does with packs that are not as they should be, on a made-up base pack (no ROM needed).</summary>
public sealed class SyntheticPackTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "yonoid-synthetic-" + Guid.NewGuid().ToString("N"));
    private string Base => Path.Combine(_dir, "base");
    private string Layer => Path.Combine(_dir, "layer");

    public SyntheticPackTests() => SyntheticContent.WritePack(Base, "test");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void The_made_up_base_pack_validates_and_loads()
    {
        var pack = AssetPack.Load(Base);
        Assert.Empty(PackValidator.Validate(pack));
        var content = ContentFiles.Load(new PackStack(pack));
        Assert.Equal(0x100, content.Kinds.Length);
    }

    [Fact]
    public void Files_beside_the_tile_sheets_of_a_layer_are_no_sheets()
    {
        var b = new PackBuilder("test", null) { IsLayer = true };
        b.AddImage(AssetPack.ChrBankPath(3), PngImage.CreateIndexed(256, 256, new byte[256 * 256], [0, 1, 2, 3]));
        b.Write(Layer);
        // What an art program and a file manager leave there; --seal lists every file of the folder.
        File.WriteAllText(Path.Combine(Layer, "chr", "bank03.psd"), "8BPS");
        File.WriteAllText(Path.Combine(Layer, "chr", ".DS_Store"), "x");
        ArtTools.Seal(Layer);

        var stack = new PackStack(AssetPack.Load(Base));
        var layer = AssetPack.Load(Layer);
        Assert.Empty(PackValidator.Validate(layer, stack));
        Assert.Equal(2, new PackGraphics(new PackStack(stack.Base, [layer])).ArtScale);
    }
}

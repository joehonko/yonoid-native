using YoNoid.Core.Content;

namespace YoNoid.Assets.Pack;

/// <summary>
/// The original's graphics data read as it is (decision 0007, item 8), as raw files of the generated pack:
/// <c>classic/prg0.bin</c> (program bank 0: the sprite layouts) and <c>classic/chr.bin</c> (all tiles). Made by the
/// converter from the user's ROM; like the rest of the generated pack, never committed.
/// </summary>
public static class ClassicFiles
{
    public const string Chr = "classic/chr.bin", SpriteLayouts = "classic/prg0.bin";

    public static void Write(ClassicData data, PackBuilder pack)
    {
        pack.Add(SpriteLayouts, data.SpriteLayouts.Bytes);
        pack.Add(Chr, data.Chr);
    }

    public static bool Has(PackStack stack) => stack.Has(Chr) && stack.Has(SpriteLayouts);

    public static ClassicData Load(PackStack stack)
    {
        byte[] Read(string path) => File.ReadAllBytes((stack.Owner(path) ?? throw new FileNotFoundException($"No pack holds {path}.")).PathOf(path));
        return new ClassicData(Read(SpriteLayouts), Read(Chr));
    }
}

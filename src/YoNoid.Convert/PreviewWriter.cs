using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;

namespace YoNoid.Converter;

/// <summary>
/// Pictures for looking at a pack: each level's whole map and a contact sheet of the sprite frames of each level in the
/// level's own colours. Built from the pack's files with the pack loader only (no ROM), which also shows the pack is enough to draw from.
/// </summary>
public static class PreviewWriter
{
    private const int Background = unchecked((int)0xFF303030);

    public static void Write(string packDirectory, string outputDirectory)
    {
        var pack = AssetPack.Load(packDirectory);
        Directory.CreateDirectory(outputDirectory);
        foreach (int level in pack.LevelNumbers)
        {
            var grid = pack.LoadLevel(level, out var file);
            PngCodec.Save(Path.Combine(outputDirectory, $"level{level:D2}.png"), LevelPicture(pack, grid, file));
            PngCodec.Save(Path.Combine(outputDirectory, $"frames-level{level:D2}.png"), FrameSheet(pack, file));
        }
    }

    public static PngImage LevelPicture(AssetPack pack, LevelGrid grid, LevelFile file)
    {
        var tileset = pack.LoadImage(file.Tileset);
        int width = grid.Columns * 32, height = grid.Rows * 32;
        var argb = new int[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int block = grid.BlockAt(x / 32, y / 32);
                argb[y * width + x] = tileset.Argb![(block / TiledMap.TilesetColumns * 32 + y % 32) * tileset.Width + block % TiledMap.TilesetColumns * 32 + x % 32];
            }
        return PngImage.CreateArgb(width, height, argb);
    }

    /// <summary>Every frame the level can show (fixed pictures and its set) with the level's CHR banks, recoloured with the level's sprite palette.</summary>
    public static PngImage FrameSheet(AssetPack pack, LevelFile level)
    {
        string bankSuffix = $"@{level.SpriteBank}-{level.BackgroundBank}";
        string set = "ls" + level.SpriteSet.ToString("x2");
        var frames = pack.Frames.Frames
            .Where(f => f.Key.EndsWith(bankSuffix) && (f.Key.StartsWith("fx.") || f.Key.StartsWith(set + ".")))
            .ToList();
        var screenPalette = pack.Palettes.Screens[level.PaletteNumber];
        int Colour(int value) => unchecked((int)0xFF000000) | pack.Palettes.Rgb(screenPalette[16 + value]);

        int maxLeft = frames.Max(f => f.Value.OriginX), maxAbove = frames.Max(f => f.Value.OriginY);
        int maxRight = frames.Max(f => f.Value.Width - f.Value.OriginX), maxBelow = frames.Max(f => f.Value.Height - f.Value.OriginY);
        int cellW = maxLeft + maxRight + 4, cellH = maxAbove + maxBelow + 4;
        const int columns = 16;
        int rows = (frames.Count + columns - 1) / columns;
        int width = columns * cellW, height = rows * cellH;
        var argb = new int[width * height];
        Array.Fill(argb, Background);

        for (int i = 0; i < frames.Count; i++)
        {
            var entry = frames[i].Value;
            var image = pack.LoadImage(entry.File);
            int left = i % columns * cellW + 2 + maxLeft - entry.OriginX, top = i / columns * cellH + 2 + maxAbove - entry.OriginY;
            for (int y = 0; y < image.Height; y++)
                for (int x = 0; x < image.Width; x++)
                {
                    int v = image.Indices![y * image.Width + x];
                    if (v != 0) argb[(top + y) * width + left + x] = Colour(v);
                }
        }
        return PngImage.CreateArgb(width, height, argb);
    }
}

namespace YoNoid.RomTools;

/// <summary>Draws a whole level to a flat pixel buffer (debug viewer and tests).</summary>
public static class LevelImage
{
    /// <summary>
    /// Renders every tile row of the level (28 rows = 224 px, including the bottom block row the game only
    /// partly shows) into a buffer of 0xRRGGBB values, <see cref="LevelData.WidthPixels"/> wide.
    /// </summary>
    /// <param name="backgroundBank">The 4 KB pattern bank the level's tile numbers index into (256 tiles).</param>
    public static int[] Render(LevelData level, ReadOnlySpan<byte> backgroundBank, NesPalette palette)
    {
        int width = level.WidthPixels, height = level.HeightPixels;
        var image = new int[width * height];
        Span<byte> px = stackalloc byte[64];
        var colors = new int[16];
        for (int i = 0; i < 16; i++) colors[i] = palette[level.BackgroundPalette[i]];

        for (int ty = 0; ty < LevelData.TileRows; ty++)
        {
            for (int tx = 0; tx < level.TileColumns; tx++)
            {
                int tile = level.GetTile(tx, ty);
                int pal = level.GetPaletteNumber(tx, ty);
                TileDecoder.DecodeTile(backgroundBank.Slice(tile * TileDecoder.TileBytes, TileDecoder.TileBytes), px);
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                    {
                        // Pixel value 0 is always the shared background colour (palette entry 0).
                        int v = px[y * 8 + x];
                        image[(ty * 8 + y) * width + tx * 8 + x] = colors[v == 0 ? 0 : pal * 4 + v];
                    }
            }
        }
        return image;
    }
}

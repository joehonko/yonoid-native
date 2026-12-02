namespace YoNoid.RomTools;

/// <summary>Decodes the console's 2 bits-per-pixel 8x8 tiles.</summary>
public static class TileDecoder
{
    public const int TileBytes = 16;
    public const int TileSize = 8;

    /// <summary>
    /// Decodes one tile (16 bytes: eight rows of the low bit plane, then eight rows of the high bit plane)
    /// into 64 pixel values 0-3, row by row. In each row byte the leftmost pixel is the most significant bit.
    /// </summary>
    public static void DecodeTile(ReadOnlySpan<byte> tile, Span<byte> pixels)
    {
        if (tile.Length < TileBytes) throw new ArgumentException("A tile needs 16 bytes.", nameof(tile));
        if (pixels.Length < 64) throw new ArgumentException("Output needs 64 pixels.", nameof(pixels));
        for (int y = 0; y < 8; y++)
        {
            byte lo = tile[y], hi = tile[y + 8];
            for (int x = 0; x < 8; x++)
            {
                int bit = 7 - x;
                pixels[y * 8 + x] = (byte)(((lo >> bit) & 1) | (((hi >> bit) & 1) << 1));
            }
        }
    }

    /// <summary>
    /// Draws a 4 KB bank (256 tiles) as a 16x16 grid of tiles into a 128x128 ARGB-less RGB buffer (0xRRGGBB),
    /// using four colours for pixel values 0-3.
    /// </summary>
    public static int[] RenderBankSheet(ReadOnlySpan<byte> bank, ReadOnlySpan<int> fourColors)
    {
        if (fourColors.Length < 4) throw new ArgumentException("Need four colours.", nameof(fourColors));
        const int sheet = 128;
        var image = new int[sheet * sheet];
        Span<byte> px = stackalloc byte[64];
        int tiles = Math.Min(256, bank.Length / TileBytes);
        for (int t = 0; t < tiles; t++)
        {
            DecodeTile(bank.Slice(t * TileBytes, TileBytes), px);
            int ox = (t % 16) * 8, oy = (t / 16) * 8;
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                    image[(oy + y) * sheet + ox + x] = fourColors[px[y * 8 + x]];
        }
        return image;
    }
}

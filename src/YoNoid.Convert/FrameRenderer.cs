using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.RomTools;

namespace YoNoid.Converter;

/// <summary>
/// Draws one sprite layout as an indexed image. Pixel value = palette slot * 4 + pattern value (0 = transparent). The
/// image is uncut and unclipped; pieces are composited in layout order with the first on top, which is what the
/// picture hardware does for sprites that overlap (the lowest list entry wins). Priority against the background is not
/// applied here; the pieces keep it.
/// </summary>
public static class FrameRenderer
{
    public readonly record struct Frame(PngImage Image, int OriginX, int OriginY, List<FramePiece> Pieces);

    /// <param name="chr">All CHR data.</param>
    /// <param name="spriteBank">4 KB bank the even tiles of 8x16 sprites come from.</param>
    /// <param name="backgroundBank">4 KB bank the odd tiles come from.</param>
    public static Frame Render(SpriteLayout layout, ReadOnlySpan<byte> chr, int spriteBank, int backgroundBank)
    {
        var pieces = layout.Pieces.Select(p => new FramePiece
        {
            Dx = p.Dx, Dy = p.Dy + 1,   // the sprite's top line is the list Y + 1
            Tile = p.Tile, Slot = p.Attribute & 3,
            FlipX = (p.Attribute & 0x40) != 0, FlipY = (p.Attribute & 0x80) != 0, Behind = (p.Attribute & 0x20) != 0,
        }).ToList();

        int minX = pieces.Min(p => p.Dx), minY = pieces.Min(p => p.Dy);
        int width = pieces.Max(p => p.Dx) + 8 - minX, height = pieces.Max(p => p.Dy) + 16 - minY;
        var pixels = new byte[width * height];

        for (int i = pieces.Count - 1; i >= 0; i--)   // last piece first, so earlier pieces end up on top
        {
            var p = pieces[i];
            int bank = (p.Tile & 1) == 0 ? spriteBank : backgroundBank;
            int top = (p.Tile & 0xFE) * TileDecoder.TileBytes + bank * Mmc1Banks.ChrBankSize;
            for (int row = 0; row < 16; row++)
            {
                int sourceRow = p.FlipY ? 15 - row : row;
                int rowAt = top + (sourceRow >> 3) * TileDecoder.TileBytes + (sourceRow & 7);
                byte lo = chr[rowAt], hi = chr[rowAt + 8];
                for (int col = 0; col < 8; col++)
                {
                    int bit = p.FlipX ? col : 7 - col;
                    int value = ((lo >> bit) & 1) | (((hi >> bit) & 1) << 1);
                    if (value == 0) continue;
                    pixels[(p.Dy - minY + row) * width + (p.Dx - minX + col)] = (byte)(p.Slot * 4 + value);
                }
            }
        }
        return new Frame(PngImage.CreateIndexed(width, height, pixels, PreviewPalette), -minX, -minY, pieces);
    }

    /// <summary>
    /// Colours for looking at a frame image on its own (any real colours come from a screen palette or a sprite variant):
    /// each slot has its own tint, the three pattern values get brighter.
    /// </summary>
    public static readonly int[] PreviewPalette = BuildPreviewPalette();

    private static int[] BuildPreviewPalette()
    {
        int[] tint = [0xFFFFFF, 0xFF6050, 0x50C060, 0x6080FF];
        var palette = new int[16];
        for (int slot = 0; slot < 4; slot++)
            for (int k = 1; k <= 3; k++)
            {
                int scale = 85 * k;
                int r = (tint[slot] >> 16 & 0xFF) * scale / 255, g = (tint[slot] >> 8 & 0xFF) * scale / 255, b = (tint[slot] & 0xFF) * scale / 255;
                palette[slot * 4 + k] = unchecked((int)0xFF000000) | r << 16 | g << 8 | b;
            }
        return palette;
    }
}

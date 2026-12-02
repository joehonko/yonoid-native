using YoNoid.RomTools;

namespace YoNoid.RomTools.Tests;

public class DecoderTests
{
    [Fact]
    public void Tile_decoding_combines_the_two_bit_planes()
    {
        var tile = new byte[16];
        tile[0] = 0b1000_0001; // row 0, low plane: leftmost and rightmost pixels set
        tile[8] = 0b1100_0000; // row 0, high plane: two leftmost pixels set
        var px = new byte[64];
        TileDecoder.DecodeTile(tile, px);
        Assert.Equal(3, px[0]); // both planes
        Assert.Equal(2, px[1]); // high plane only
        Assert.Equal(0, px[2]);
        Assert.Equal(1, px[7]); // low plane only
        Assert.All(px[8..], p => Assert.Equal(0, p));
    }

    [Fact]
    public void Tile_sheet_places_tile_n_in_a_16_wide_grid()
    {
        var bank = new byte[4096];
        bank[17 * 16] = 0x80; // tile 17: top-left pixel = 1
        int[] image = TileDecoder.RenderBankSheet(bank, [0x000000, 0xFF0000, 0x00FF00, 0x0000FF]);
        Assert.Equal(0xFF0000, image[1 * 8 * 128 + 1 * 8]); // tile 17 is column 1, row 1
        Assert.Equal(0x000000, image[0]);
    }

    [Theory]
    [InlineData(0b11_10_01_00, 0, 0, 0)] // top-left
    [InlineData(0b11_10_01_00, 2, 0, 1)] // top-right
    [InlineData(0b11_10_01_00, 1, 3, 2)] // bottom-left
    [InlineData(0b11_10_01_00, 3, 2, 3)] // bottom-right
    public void Attribute_byte_quadrants(int attribute, int tx, int ty, int expected)
    {
        Assert.Equal(expected, LevelData.PaletteFromAttribute((byte)attribute, tx, ty));
    }

    [Fact]
    public void Bank_offsets_match_the_verified_status_bar_bank()
    {
        // CHR bank 9 (4 KB) starts at file offset 0x29010 in the reference ROM (rom-notes.md).
        Assert.Equal(0x29010, Mmc1Banks.ChrFileOffset(128 * 1024, 9));
        Assert.Equal(0x4010, Mmc1Banks.PrgFileOffset(1));
        Assert.Equal(1, Mmc1Banks.PrgBankOfFileOffset(0x4036));
    }

    [Fact]
    public void Palette_grey_ramp_and_black_and_white()
    {
        var pal = new NesPalette();
        Assert.Equal(0x000000, pal[0x0F]);
        Assert.Equal(0xFFFFFF, pal[0x30]);
        static int Grey(int rgb) => (rgb >> 8) & 0xFF;
        Assert.True(Grey(pal[0x00]) < Grey(pal[0x10]));
        Assert.True(Grey(pal[0x10]) < Grey(pal[0x20]));
        Assert.Equal(pal[0x00], pal[0x40]); // only the low 6 bits count
    }

    [Theory]
    [InlineData(0x16, 'R')] // red
    [InlineData(0x2A, 'G')] // green
    [InlineData(0x12, 'B')] // blue
    public void Palette_hues_are_dominated_by_the_expected_channel(int index, char channel)
    {
        var (r, g, b) = NesPalette.Unpack(new NesPalette()[index]);
        int max = Math.Max(r, Math.Max(g, b));
        int dominant = channel switch { 'R' => r, 'G' => g, _ => b };
        Assert.Equal(max, dominant);
    }
}

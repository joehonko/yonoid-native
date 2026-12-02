using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.RomTools;

namespace YoNoid.Converter;

/// <summary>chr/bankNN.png: every 4 KB CHR bank as a 128x128 indexed sheet (16x16 tiles), pixel value 0-3 as in the ROM.</summary>
public static class ChrExporter
{
    public const int SheetSize = 128;
    private static readonly int[] Grey = [unchecked((int)0xFF000000), unchecked((int)0xFF555555), unchecked((int)0xFFAAAAAA), unchecked((int)0xFFFFFFFF)];

    public static void Export(NesRom rom, PackBuilder pack)
    {
        int banks = rom.ChrSize / Mmc1Banks.ChrBankSize;
        for (int b = 0; b < banks; b++)
            pack.AddImage(AssetPack.ChrBankPath(b), Sheet(rom.Chr.Span.Slice(b * Mmc1Banks.ChrBankSize, Mmc1Banks.ChrBankSize)));
        pack.Counts["chrBanks"] = banks;
    }

    public static PngImage Sheet(ReadOnlySpan<byte> bank)
    {
        var pixels = new byte[SheetSize * SheetSize];
        Span<byte> tile = stackalloc byte[64];
        for (int t = 0; t < 256; t++)
        {
            TileDecoder.DecodeTile(bank.Slice(t * TileDecoder.TileBytes, TileDecoder.TileBytes), tile);
            int ox = t % 16 * 8, oy = t / 16 * 8;
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                    pixels[(oy + y) * SheetSize + ox + x] = tile[y * 8 + x];
        }
        return PngImage.CreateIndexed(SheetSize, SheetSize, pixels, Grey);
    }

    /// <summary>The inverse of <see cref="Sheet"/>: the 4 KB of CHR bytes a sheet stands for (used to prove the export is lossless).</summary>
    public static byte[] ToChrBytes(PngImage sheet)
    {
        var bytes = new byte[256 * TileDecoder.TileBytes];
        for (int t = 0; t < 256; t++)
        {
            int ox = t % 16 * 8, oy = t / 16 * 8;
            for (int y = 0; y < 8; y++)
            {
                int lo = 0, hi = 0;
                for (int x = 0; x < 8; x++)
                {
                    int v = sheet.Indices![(oy + y) * SheetSize + ox + x];
                    lo = lo << 1 | (v & 1);
                    hi = hi << 1 | (v >> 1);
                }
                bytes[t * 16 + y] = (byte)lo;
                bytes[t * 16 + y + 8] = (byte)hi;
            }
        }
        return bytes;
    }
}

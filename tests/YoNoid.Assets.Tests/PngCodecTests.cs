using System.IO.Compression;
using YoNoid.Assets.Png;
using YoNoid.RomTools;

namespace YoNoid.Assets.Tests;

public class PngCodecTests
{
    [Fact]
    public void Indexed_image_round_trips_with_alpha_and_text()
    {
        int[] palette = [0x00000000, unchecked((int)0xFF204080), unchecked((int)0x80FF0000), unchecked((int)0xFFFFFFFF)];
        byte[] pixels = [0, 1, 2, 3, 3, 2, 1, 0, 1, 1, 0, 0];
        var image = PngImage.CreateIndexed(4, 3, pixels, palette);
        image.Text["origin"] = "12,34";
        var back = PngCodec.Decode(PngCodec.Encode(image));
        Assert.True(back.IsIndexed);
        Assert.Equal((4, 3), (back.Width, back.Height));
        Assert.Equal(pixels, back.Indices);
        Assert.Equal(palette, back.Palette);
        Assert.Equal("12,34", back.Text["origin"]);
    }

    [Fact]
    public void Argb_image_round_trips()
    {
        var argb = Enumerable.Range(0, 5 * 4).Select(i => unchecked((int)(0xFF000000 | (uint)(i * 0x0D0B07)))).ToArray();
        argb[3] = 0x40102030;   // translucent
        var back = PngCodec.Decode(PngCodec.Encode(PngImage.CreateArgb(5, 4, argb)));
        Assert.False(back.IsIndexed);
        Assert.Equal(argb, back.Argb);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Every_row_filter_decodes(int filter)
    {
        const int w = 7, h = 5, bpp = 4;
        var pixels = new byte[w * h * bpp];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = (byte)(i * 37 + i / 3);
        var raw = new List<byte>();
        for (int y = 0; y < h; y++)
        {
            raw.Add((byte)filter);
            for (int i = 0; i < w * bpp; i++)
            {
                int a = i >= bpp ? pixels[y * w * bpp + i - bpp] : 0;
                int b = y > 0 ? pixels[(y - 1) * w * bpp + i] : 0;
                int c = i >= bpp && y > 0 ? pixels[(y - 1) * w * bpp + i - bpp] : 0;
                int predicted = filter switch { 1 => a, 2 => b, 3 => (a + b) / 2, _ => Paeth(a, b, c) };
                raw.Add((byte)(pixels[y * w * bpp + i] - predicted));
            }
        }
        var png = Build(w, h, 8, 6, 0, [.. raw]);
        var back = PngCodec.Decode(png);
        for (int i = 0; i < w * h; i++)
        {
            int o = i * 4;
            Assert.Equal((pixels[o + 3] << 24) | (pixels[o] << 16) | (pixels[o + 1] << 8) | pixels[o + 2], back.Argb![i]);
        }
    }

    [Fact]
    public void Two_bit_indexed_image_unpacks()
    {
        // 5 pixels per row, 2 bits each: values 0,1,2,3,1 then 3,2,1,0,2.
        byte[] raw = [0, 0b00_01_10_11, 0b01_000000, 0, 0b11_10_01_00, 0b10_000000];
        var palette = new byte[] { 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255 };
        var png = Build(5, 2, 2, 3, 0, raw, ("PLTE", palette));
        var back = PngCodec.Decode(png);
        Assert.Equal(new byte[] { 0, 1, 2, 3, 1, 3, 2, 1, 0, 2 }, back.Indices);
    }

    [Fact]
    public void Corrupt_checksum_is_refused()
    {
        var png = PngCodec.Encode(PngImage.CreateIndexed(2, 2, [0, 1, 1, 0], [0, 1]));
        png[^20] ^= 0xFF;   // inside the image data
        Assert.Throws<FormatException>(() => PngCodec.Decode(png));
    }

    [Fact]
    public void Interlaced_and_unsupported_formats_are_refused_with_a_message()
    {
        var interlaced = Build(2, 2, 8, 6, 1, new byte[2 * (1 + 8)]);
        Assert.Contains("nterlaced", Assert.Throws<NotSupportedException>(() => PngCodec.Decode(interlaced)).Message);
        var grey = Build(2, 2, 8, 0, 0, new byte[2 * (1 + 2)]);
        Assert.Throws<NotSupportedException>(() => PngCodec.Decode(grey));
        Assert.Throws<FormatException>(() => PngCodec.Decode([1, 2, 3]));
    }

    [Fact]
    public void Existing_romtools_rgb_writer_output_can_be_read()
    {
        int[] rgb = [0xFF0000, 0x00FF00, 0x0000FF, 0x123456];
        var back = PngCodec.Decode(PngWriter.Encode(rgb, 2, 2));
        Assert.Equal(rgb.Select(c => unchecked((int)0xFF000000) | c), back.Argb);
    }

    [Fact]
    public void Damaged_files_are_refused_with_a_format_exception()
    {
        // A size that overflows, one that asks for gigabytes, a colour outside the palette, image data that is no zlib stream.
        Assert.Throws<FormatException>(() => PngCodec.Decode(Build(65536, 65536, 8, 6, 0, new byte[9])));
        Assert.Throws<FormatException>(() => PngCodec.Decode(Build(int.MaxValue, int.MaxValue, 8, 6, 0, new byte[9])));
        Assert.Throws<FormatException>(() => PngCodec.Decode(Build(20000, 20000, 8, 6, 0, new byte[9])));
        Assert.Throws<FormatException>(() => PngCodec.Decode(Build(1, 1, 8, 3, 0, [0, 5], ("PLTE", new byte[6]))));
        Assert.Throws<FormatException>(() => PngCodec.Decode(Build(1, 1, 8, 3, 0, [0, 0], ("PLTE", []))));
        Assert.Throws<FormatException>(() => PngCodec.Decode(Build(1, 1, 8, 6, 0, new byte[5], ("IDAT", [0xFF, 0xFF, 0xFF, 0xFF]))));
        var longChunk = Build(1, 1, 8, 6, 0, new byte[5]);
        (longChunk[8], longChunk[9], longChunk[10], longChunk[11]) = (0x7F, 0xFF, 0xFF, 0xFF);
        Assert.Throws<FormatException>(() => PngCodec.Decode(longChunk));

        // Any single changed byte: the picture, or a refusal the callers know.
        var good = PngCodec.Encode(PngImage.CreateIndexed(8, 16, new byte[128], new int[16]));
        for (int i = 0; i < good.Length; i++)
        {
            var bad = (byte[])good.Clone();
            bad[i] ^= 0x41;
            try { PngCodec.Decode(bad); }
            catch (Exception e) when (e is FormatException or NotSupportedException) { }
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static byte[] Build(int w, int h, int bitDepth, int colorType, int interlace, byte[] rawRows, params (string Type, byte[] Data)[] extra)
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        WriteInt(header, 0, w);
        WriteInt(header, 4, h);
        header[8] = (byte)bitDepth;
        header[9] = (byte)colorType;
        header[12] = (byte)interlace;
        Chunk(ms, "IHDR", header);
        foreach (var (type, data) in extra) Chunk(ms, type, data);
        using var z = new MemoryStream();
        using (var zl = new ZLibStream(z, CompressionLevel.Optimal, leaveOpen: true)) zl.Write(rawRows);
        Chunk(ms, "IDAT", z.ToArray());
        Chunk(ms, "IEND", []);
        return ms.ToArray();
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4];
        WriteInt(len, 0, data.Length);
        s.Write(len);
        var body = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++) body[i] = (byte)type[i];
        data.CopyTo(body, 4);
        s.Write(body);
        var crc = new byte[4];
        WriteInt(crc, 0, (int)Crc32.Compute(body));
        s.Write(crc);
    }

    private static void WriteInt(byte[] b, int o, int v)
    {
        b[o] = (byte)(v >> 24);
        b[o + 1] = (byte)(v >> 16);
        b[o + 2] = (byte)(v >> 8);
        b[o + 3] = (byte)v;
    }
}

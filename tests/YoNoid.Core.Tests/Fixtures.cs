using System.IO.Compression;

namespace YoNoid.Core.Tests;

/// <summary>Finds git-ignored local files (the user's ROM, Mesen snapshots) so dependent tests can run or be reported as skipped.</summary>
public static class Fixtures
{
    public const string RomPath = "Mesen/Yo! Noid (USA).nes";
    public const string Frame1 = "Mesen/snapshots/frame1";   // .txt (state) and .png (Mesen screenshot)
    public const string Level2 = "Mesen/snapshots/level2";   // a level 2 frame (status bar split $CE)
    public const string QuakeNegative = "Mesen/snapshots/quake-negative";   // the earthquake at a vertical scroll of 240-255
    public const string ContestBoard = "Mesen/snapshots/contest-board";       // the pizza contest, cards on screen (split $8A)
    public const string ContestMessage = "Mesen/snapshots/contest-message";   // the contest with a message box
    public const string Story1 = "Mesen/snapshots/story-text";
    public const string Story2 = "Mesen/snapshots/story-text2";
    public const string Story3 = "Mesen/snapshots/story-text3";

    public static string? Find(string relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    /// <summary>The file's path, or the test is reported as skipped (never as passed) when it is missing.</summary>
    public static string Require(string relative)
    {
        string? path = Find(relative);
        Skip.If(path == null, $"{relative} is missing (git-ignored local file)");
        return path!;
    }

    /// <summary>Reads an 8-bit RGB (or RGBA) non-interlaced PNG into 0xRRGGBB values.</summary>
    public static int[] ReadPng(string path, out int width, out int height)
    {
        byte[] f = File.ReadAllBytes(path);
        width = height = 0;
        int channels = 0, pos = 8;
        var idat = new MemoryStream();
        while (pos < f.Length)
        {
            int len = (f[pos] << 24) | (f[pos + 1] << 16) | (f[pos + 2] << 8) | f[pos + 3];
            string type = System.Text.Encoding.ASCII.GetString(f, pos + 4, 4);
            int data = pos + 8;
            if (type == "IHDR")
            {
                width = (f[data] << 24) | (f[data + 1] << 16) | (f[data + 2] << 8) | f[data + 3];
                height = (f[data + 4] << 24) | (f[data + 5] << 16) | (f[data + 6] << 8) | f[data + 7];
                if (f[data + 8] != 8 || f[data + 12] != 0) throw new NotSupportedException("Only 8-bit non-interlaced PNG.");
                channels = f[data + 9] switch { 2 => 3, 6 => 4, _ => throw new NotSupportedException("Only RGB/RGBA PNG.") };
            }
            else if (type == "IDAT") idat.Write(f, data, len);
            pos = data + len + 4;
        }
        idat.Position = 2;                      // skip the zlib header
        using var inflate = new DeflateStream(idat, CompressionMode.Decompress);
        int stride = width * channels;
        var raw = new byte[(stride + 1) * height];
        inflate.ReadExactly(raw);
        var px = new byte[stride * height];
        for (int y = 0; y < height; y++)
        {
            int filter = raw[y * (stride + 1)];
            for (int i = 0; i < stride; i++)
            {
                int cur = raw[y * (stride + 1) + 1 + i];
                int a = i >= channels ? px[y * stride + i - channels] : 0;
                int b = y > 0 ? px[(y - 1) * stride + i] : 0;
                int c = (y > 0 && i >= channels) ? px[(y - 1) * stride + i - channels] : 0;
                int pred = filter switch
                {
                    0 => 0, 1 => a, 2 => b, 3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => throw new InvalidDataException("Bad PNG filter."),
                };
                px[y * stride + i] = (byte)(cur + pred);
            }
        }
        var rgb = new int[width * height];
        for (int i = 0; i < rgb.Length; i++)
            rgb[i] = (px[i * channels] << 16) | (px[i * channels + 1] << 8) | px[i * channels + 2];
        return rgb;
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}

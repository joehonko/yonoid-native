namespace YoNoid.Game;

/// <summary>A 3x5 pixel font of our own (capitals, digits and a few marks) for short on-screen messages.</summary>
public static class TinyFont
{
    // Each glyph: five rows of three bits (top bit = left pixel), packed as 15 bits, row 0 first.
    private static readonly Dictionary<char, string[]> Glyphs = new()
    {
        ['A'] = ["010", "101", "111", "101", "101"], ['B'] = ["110", "101", "110", "101", "110"],
        ['C'] = ["011", "100", "100", "100", "011"], ['D'] = ["110", "101", "101", "101", "110"],
        ['E'] = ["111", "100", "110", "100", "111"], ['F'] = ["111", "100", "110", "100", "100"],
        ['G'] = ["011", "100", "101", "101", "011"], ['H'] = ["101", "101", "111", "101", "101"],
        ['I'] = ["111", "010", "010", "010", "111"], ['J'] = ["001", "001", "001", "101", "010"],
        ['K'] = ["101", "101", "110", "101", "101"], ['L'] = ["100", "100", "100", "100", "111"],
        ['M'] = ["101", "111", "111", "101", "101"], ['N'] = ["110", "101", "101", "101", "101"],
        ['O'] = ["010", "101", "101", "101", "010"], ['P'] = ["110", "101", "110", "100", "100"],
        ['Q'] = ["010", "101", "101", "110", "011"], ['R'] = ["110", "101", "110", "101", "101"],
        ['S'] = ["011", "100", "010", "001", "110"], ['T'] = ["111", "010", "010", "010", "010"],
        ['U'] = ["101", "101", "101", "101", "111"], ['V'] = ["101", "101", "101", "101", "010"],
        ['W'] = ["101", "101", "111", "111", "101"], ['X'] = ["101", "101", "010", "101", "101"],
        ['Y'] = ["101", "101", "010", "010", "010"], ['Z'] = ["111", "001", "010", "100", "111"],
        ['0'] = ["111", "101", "101", "101", "111"], ['1'] = ["010", "110", "010", "010", "111"],
        ['2'] = ["110", "001", "010", "100", "111"], ['3'] = ["110", "001", "010", "001", "110"],
        ['4'] = ["101", "101", "111", "001", "001"], ['5'] = ["111", "100", "110", "001", "110"],
        ['6'] = ["011", "100", "110", "101", "010"], ['7'] = ["111", "001", "010", "010", "010"],
        ['8'] = ["010", "101", "010", "101", "010"], ['9'] = ["010", "101", "011", "001", "110"],
        ['%'] = ["101", "001", "010", "100", "101"], [':'] = ["000", "010", "000", "010", "000"],
        ['-'] = ["000", "000", "111", "000", "000"], ['.'] = ["000", "000", "000", "000", "010"],
        ['/'] = ["001", "001", "010", "100", "100"], ['<'] = ["001", "010", "100", "010", "001"],
        ['>'] = ["100", "010", "001", "010", "100"], ['+'] = ["000", "010", "111", "010", "000"],
        ['('] = ["001", "010", "010", "010", "001"], [')'] = ["100", "010", "010", "010", "100"],
        ['?'] = ["110", "001", "010", "000", "010"], ['!'] = ["010", "010", "010", "000", "010"],
        [','] = ["000", "000", "000", "010", "100"], ['\''] =["010", "010", "000", "000", "000"],
        ['\\'] = ["100", "100", "010", "001", "001"], ['_'] = ["000", "000", "000", "000", "111"],   // N15: folder paths
        ['~'] = ["000", "011", "110", "000", "000"], ['='] = ["000", "111", "000", "111", "000"],
    };

    public const int Height = 5;

    public static int Width(string text) => text.Length * 4 - 1;

    /// <summary>Draws <paramref name="text"/> (letters are upper-cased) with a dark outline, top-left at (x, y); each font pixel is <paramref name="scale"/> x <paramref name="scale"/> picture pixels (x and y are in font pixels).</summary>
    public static void Draw(Span<int> rgb, int stride, int x, int y, string text, int colour = 0xFFFFFF, int scale = 1) =>
        DrawAt(rgb, stride, 0, 0, x, y, text, colour, scale);

    /// <summary>As <see cref="Draw"/>, with (x, y) counted from (<paramref name="originX"/>, <paramref name="originY"/>) picture pixels (the options menu).</summary>
    public static void DrawAt(Span<int> rgb, int stride, int originX, int originY, int x, int y, string text, int colour = 0xFFFFFF, int scale = 1)
    {
        text = text.ToUpperInvariant();
        for (int pass = 0; pass < 2; pass++)   // pass 0: outline, pass 1: letters
            for (int i = 0; i < text.Length; i++)
            {
                if (!Glyphs.TryGetValue(text[i], out var g)) continue;
                for (int r = 0; r < Height; r++)
                    for (int c = 0; c < 3; c++)
                    {
                        if (g[r][c] != '1') continue;
                        int px = x + i * 4 + c, py = y + r;
                        if (pass == 0)
                        {
                            for (int dy = -1; dy <= 1; dy++)
                                for (int dx = -1; dx <= 1; dx++)
                                    Put(rgb, stride, originX, originY, px + dx, py + dy, 0x000000, scale);
                        }
                        else Put(rgb, stride, originX, originY, px, py, colour, scale);
                    }
            }
    }

    private static void Put(Span<int> rgb, int stride, int originX, int originY, int x, int y, int colour, int scale)
    {
        for (int sy = 0; sy < scale; sy++)
            for (int sx = 0; sx < scale; sx++)
            {
                int px = originX + x * scale + sx, py = originY + y * scale + sy;
                if (px < 0 || py < 0 || px >= stride) continue;
                int i = py * stride + px;
                if (i < rgb.Length) rgb[i] = colour;
            }
    }
}

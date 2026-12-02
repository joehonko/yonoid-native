namespace YoNoid.RomTools;

/// <summary>
/// The console's 64-colour system palette, generated from the NTSC video signal model described on the
/// nesdev wiki ("NTSC video"): each colour is a square wave switching between a low and a high voltage,
/// and a TV decodes it into luma (Y) and two colour axes (I, Q). Nothing here comes from the ROM.
/// Colours are packed 0xRRGGBB.
/// </summary>
public sealed class NesPalette
{
    // Terminated voltage levels from the wiki: four "low" levels, then four "high" levels, one per luma row.
    private static readonly double[] Low = [0.228, 0.312, 0.552, 0.880];
    private static readonly double[] High = [0.616, 0.840, 1.100, 1.100];
    private const double BlackLevel = 0.312;
    private const double WhiteLevel = 1.100;

    private readonly int[] _colors = new int[64];

    /// <param name="saturation">1.0 = as decoded; lower is paler. The default 0.8 brings the colours within about 2 of Mesen's (M2 check, decision 0003).</param>
    /// <param name="hueOffsetDegrees">Rotates all hues. The default 120 was chosen so that $16 is red, $12 blue and $2A green; TVs differ.</param>
    public NesPalette(double saturation = 0.8, double hueOffsetDegrees = 120.0)
    {
        for (int i = 0; i < 64; i++)
            _colors[i] = Generate(i, saturation, hueOffsetDegrees);
    }

    /// <summary>Packed 0xRRGGBB for a palette byte; only the low 6 bits matter, as on the console.</summary>
    public int this[int index] => _colors[index & 0x3F];

    public static (byte R, byte G, byte B) Unpack(int rgb) => ((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>Loads a user-supplied .pal file (at least 64 RGB triples). Extra entries (emphasis variants) are ignored.</summary>
    public static NesPalette FromPalFile(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        if (data.Length < 64 * 3)
            throw new InvalidDataException(".pal file must hold at least 64 RGB triples (192 bytes).");
        var palette = new NesPalette(1.0, 0.0);
        for (int i = 0; i < 64; i++)
            palette._colors[i] = (data[i * 3] << 16) | (data[i * 3 + 1] << 8) | data[i * 3 + 2];
        return palette;
    }

    private static int Generate(int index, double saturation, double hueOffsetDegrees)
    {
        int hue = index & 0x0F;
        int level = (index >> 4) & 3;
        if (hue > 13) level = 1; // $xE and $xF output the black level whatever the row says

        double low = Low[level], high = High[level];
        if (hue == 0) low = high;   // grey: only the high level
        if (hue > 12) high = low;   // dark grey / black: only the low level

        // Sample the wave at 12 phases and extract average brightness plus the two colour components.
        double y = 0, i = 0, q = 0;
        double offset = hueOffsetDegrees * Math.PI / 180.0;
        for (int p = 0; p < 12; p++)
        {
            bool inPhase = (hue + p) % 12 < 6;
            double s = ((inPhase ? high : low) - BlackLevel) / (WhiteLevel - BlackLevel);
            double angle = Math.PI * p / 6.0 + offset;
            y += s;
            i += s * Math.Cos(angle);
            q += s * Math.Sin(angle);
        }
        y /= 12.0;
        i = i / 6.0 * saturation;
        q = q / 6.0 * saturation;

        double r = y + 0.956 * i + 0.621 * q;
        double g = y - 0.272 * i - 0.647 * q;
        double b = y - 1.106 * i + 1.703 * q;
        return (ToByte(r) << 16) | (ToByte(g) << 8) | ToByte(b);
    }

    private static int ToByte(double v) => (int)Math.Round(Math.Clamp(v, 0.0, 1.0) * 255.0);
}

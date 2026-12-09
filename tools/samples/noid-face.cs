#:project ../../src/YoNoid.Convert/YoNoid.Convert.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
// N17 step 3: Noid's face. Writes two sheets to packs/generated/preview/ (not committed):
// noid-face.png: Noid in his main poses (on foot, skateboard, pogo, propeller) as the original, then each face variant
// (A = the current colours, B, C) in Natural and Shaded, at 4x. Variants change only the colours of named parts of
// the Noid tables (ColourTable.WithRules), so the face rules (Face, AtFace, EyeZone) are the same in all.
// noid-poses.png: every picture of Noid on foot in level 1's banks, Original over Natural, to check the face is found
// in each pose. Run from the repo root:  dotnet run -c Release tools/samples/noid-face.cs
using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Converter.Colours;

var pack = AssetPack.Load(Path.Combine("packs", "generated", "base"));
var spriteBank = ColourTables.SpriteBanks(pack);
var variants = new (string Name, Dictionary<string, int> Parts)[]
{
    ("A", []),                                                                       // as now: skin face, dark red mouth
    ("B", new() { ["face"] = 0xFFDCC0, ["mouth"] = 0x8C1C30 }),                      // lighter, warmer skin, redder mouth
    ("C", new() { ["face"] = 0xFAF4EC, ["mouth"] = 0x701426 }),                      // white face, as the original draws it
};
IReadOnlyList<ColourTable> TablesFor(Dictionary<string, int> parts) =>
    [.. ColourTables.All.Select(t => t.Name.StartsWith("noid", StringComparison.Ordinal)
        ? t.WithRules(r => parts.TryGetValue(r.Part, out int c) ? r with { Rgb = c } : r) : t)];

// Pose, level whose banks draw it.
var poses = new (string Id, int Level)[]
{
    ("fx.00", 1), ("fx.02", 1), ("fx.04", 1), ("fx.07", 1), ("fx.0a", 1), ("fx.0c", 1), ("fx.0e", 1), ("fx.66", 1),
    ("fx.5a", 3), ("ls02.c4", 4), ("ls06.c4", 8),
};
Frame? Load(string id, int level)
{
    var lf = pack.LoadLevelFile(level);
    string key = $"{id}@{lf.SpriteBank}-{lf.BackgroundBank}";
    if (!pack.Frames.Frames.ContainsKey(key)) return null;
    var e = pack.Frames.Frames[key];
    var img = pack.LoadImage(e.File);
    if (!img.Indices!.Any(v => v != 0)) return null;
    FrameKey.TryParse(key, out var fk);
    var screen = pack.Palettes.Screens[lf.PaletteNumber];
    return new Frame(id, fk, img.Width, img.Height, img.Indices!, v => unchecked((int)0xFF000000) | pack.Palettes.Rgb(screen[16 + v]));
}
const int Zoom = 4, Gap = 8, LabelW = 110;
string preview = Path.Combine("packs", "generated", "preview");
Directory.CreateDirectory(preview);

// Sheet 1: the variants.
var frames = poses.Select(p => Load(p.Id, p.Level)).OfType<Frame>().ToList();
var rows = new List<(string Label, Func<Frame, int[]> Draw)> { ("ORIGINAL", f => f.Original()) };
foreach (var (name, parts) in variants)
{
    var tables = TablesFor(parts);
    foreach (bool shaded in new[] { false, true })
        rows.Add(($"{name} {(shaded ? "SHADED" : "NATURAL")}", f => ColourTables.For(f.Key, spriteBank, tables)!.Colour(f.W, f.H, f.Idx, shaded, out _, f.Id)));
}
Draw(Path.Combine(preview, "noid-face.png"), frames, rows);

// Sheet 2: every picture of Noid on foot in level 1, Original over Natural (current colours).
var all = Enumerable.Range(0, 0x20).Select(i => $"fx.{i:x2}").Concat(["fx.66", "fx.67", "fx.76", "fx.77"])
    .Select(id => Load(id, 1)).OfType<Frame>().Where(f => ColourTables.For(f.Key, spriteBank)?.Name == "noid").ToList();
for (int start = 0, part = 1; start < all.Count; start += 12, part++)
    Draw(Path.Combine(preview, $"noid-poses-{part}.png"), all.Skip(start).Take(12).ToList(),
        [("ORIGINAL", f => f.Original()), ("NATURAL", f => ColourTables.For(f.Key, spriteBank)!.Colour(f.W, f.H, f.Idx, false, out _, f.Id))]);
Console.WriteLine($"Wrote {preview}{Path.DirectorySeparatorChar}noid-face.png and noid-poses-N.png ({all.Count} poses).");

void Draw(string path, List<Frame> fs, List<(string Label, Func<Frame, int[]> Draw)> rs)
{
    int cellW = fs.Max(f => f.W) * Zoom + Gap, cellH = fs.Max(f => f.H) * Zoom + Gap;
    var sheet = new Canvas(LabelW + fs.Count * cellW, rs.Count * cellH + 8, unchecked((int)0xFF5A6070));
    for (int r = 0; r < rs.Count; r++)
    {
        int y = 4 + r * cellH;
        if (r % 2 == 1) sheet.Fill(0, y - 4, sheet.W, cellH, unchecked((int)0xFF4E5462));
        sheet.Text(4, y + cellH / 2 - 6, rs[r].Label, unchecked((int)0xFFFFFF80), 2);
        for (int i = 0; i < fs.Count; i++)
            sheet.Blit(LabelW + i * cellW, y + (cellH - Gap - fs[i].H * Zoom), fs[i].W, fs[i].H, rs[r].Draw(fs[i]), Zoom);
    }
    PngCodec.Save(path, PngImage.CreateArgb(sheet.W, sheet.H, sheet.Px));
}

sealed record Frame(string Id, FrameKey Key, int W, int H, byte[] Idx, Func<int, int> Nes)
{
    public int[] Original() => Idx.Select(v => v == 0 ? 0 : Nes(v)).ToArray();
}

sealed class Canvas(int w, int h, int bg)
{
    public int W => w;
    public int H => h;
    public int[] Px { get; } = Enumerable.Repeat(bg, w * h).ToArray();
    public void Fill(int x0, int y0, int fw, int fh, int c)
    {
        for (int y = y0; y < y0 + fh; y++) for (int x = x0; x < x0 + fw; x++) if (x >= 0 && y >= 0 && x < w && y < h) Px[y * w + x] = c;
    }
    public void Blit(int x0, int y0, int fw, int fh, int[] src, int zoom)
    {
        for (int y = 0; y < fh * zoom; y++)
            for (int x = 0; x < fw * zoom; x++)
            {
                int c = src[y / zoom * fw + x / zoom];
                if ((c >>> 24) != 0 && x0 + x < w && y0 + y < h) Px[(y0 + y) * w + x0 + x] = c;
            }
    }
    // A 3x5 font for the labels (capitals, digits, space).
    static readonly Dictionary<char, string> Glyphs = new()
    {
        ['A'] = "010101111101101", ['B'] = "110101110101110", ['P'] = "110101110100100", ['C'] = "011100100100011", ['D'] = "110101101101110", ['E'] = "111100110100111",
        ['G'] = "011100101101011", ['I'] = "111010010010111", ['L'] = "100100100100111", ['M'] = "101111111101101",
        ['N'] = "110101101101101", ['O'] = "010101101101010", ['R'] = "110101110101101", ['S'] = "011100010001110",
        ['T'] = "111010010010010", ['U'] = "101101101101111", ['X'] = "101101010101101", ['Z'] = "111001010100111",
        ['H'] = "101101111101101", ['2'] = "110001010100111", ['1'] = "010110010010111", ['V'] = "101101101101010", [' '] = "000000000000000",
    };
    public void Text(int x0, int y0, string s, int c, int size)
    {
        foreach (char ch in s)
        {
            if (Glyphs.TryGetValue(ch, out var g))
                for (int i = 0; i < 15; i++) if (g[i] == '1') Fill(x0 + i % 3 * size, y0 + i / 3 * size, size, size, c);
            x0 += 4 * size;
        }
    }
}

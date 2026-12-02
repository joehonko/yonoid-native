#:project ../../src/YoNoid.Convert/YoNoid.Convert.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
// N8 step 7a: sample sheet for the "modernised sprite colours". Draws Noid and two level 1 enemies (the harpoon sailor,
// the seagull) as the original, as "Natural" (a colour table per character: each palette shade gets its own colour per
// body part, with area rules where one shade is shared by several parts) and as "Shaded" (Natural plus light and
// shadow generated from the shapes, light from the top left). Since step 7b the rule engine and the tables live in the
// converter (src/YoNoid.Convert/Colours/); this sheet uses them. Reads the base pack only; writes
// packs/generated/colour-sample.png (not committed). Run from the repo root:  dotnet run tools/samples/colour-sample.cs
using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Converter.Colours;

var pack = AssetPack.Load(Path.Combine("packs", "generated", "base"));
var level = pack.LoadLevelFile(1);
var screen = pack.Palettes.Screens[level.PaletteNumber];
int Nes(int entry) => unchecked((int)0xFF000000) | pack.Palettes.Rgb(screen[entry]);
string banks = $"@{level.SpriteBank}-{level.BackgroundBank}";

// The step 7a pictures of the three characters, coloured with the converter's tables.
var characters = new (string Name, string[] Frames)[]
{
    ("NOID", ["fx.00", "fx.02", "fx.04", "fx.0e", "fx.0c"]),
    ("SAILOR", ["fx.68", "fx.69", "fx.6a", "fx.6b"]),
    ("SEAGULL", ["ls00.a0", "ls00.a1", "ls00.a2", "ls00.a3"]),
};
ColourTable TableOf(string picture) => ColourTables.All.First(t => t.Covers(picture));

// ---- Sheet: per character a block of three rows (original, natural, shaded) at 4x, and beside it the three looks at
// 2x on a piece of level 1 (the game's own size at a 2x window).
const int Zoom = 4, Small = 2, Gap = 8, LabelW = 90, Ground = 184, SourceX = 1024;
var levelGrid = pack.LoadLevel(1, out var levelFile);
var tiles = pack.LoadImage(levelFile.Tileset);
int LevelPixel(int x, int y)
{
    int block = levelGrid.BlockAt(x / 32 % levelGrid.Columns, Math.Clamp(y / 32, 0, levelGrid.Rows - 1));
    return tiles.Argb![(block / TiledMap.TilesetColumns * 32 + y % 32) * tiles.Width + block % TiledMap.TilesetColumns * 32 + x % 32];
}
var blocks = new List<(string Label, ColourTable C, List<Frame> Frames)>();
foreach (var c in characters)
    blocks.Add((c.Name, TableOf(c.Frames[0]), c.Frames.Select(k => Frame.Load(pack, k + banks)).ToList()));

int cellW = blocks.Max(b => b.Frames.Max(f => f.W)) * Zoom + Gap, cellH = blocks.Max(b => b.Frames.Max(f => f.H)) * Zoom + Gap;
int framesMax = blocks.Max(b => b.Frames.Count);
int groupW = 2 * 40;                                    // two frames per look, in level pixels
int panelW = 3 * groupW * Small, panelH = levelGrid.Rows * 32 * Small;
int sheetW = LabelW + framesMax * cellW + Gap + panelW + 4;
int blockH = 16 + 3 * cellH;
int sheetH = blocks.Count * (blockH + Gap) + 4;
var sheet = new Canvas(sheetW, sheetH, unchecked((int)0xFF404040));
int white = unchecked((int)0xFFE0E0E0), yellow = unchecked((int)0xFFFFFF80);

int y0 = 4;
string[] looks = ["ORIGINAL", "NATURAL", "SHADED"];
foreach (var (label, c, frames) in blocks)
{
    sheet.Text(4, y0, label, yellow, 2);
    int sx = LabelW + framesMax * cellW + Gap, sy = y0 + 16 + 3 * cellH - panelH;
    sheet.Text(sx, sy - 16, "IN LEVEL 1 AT 2X", yellow, 2);
    // The level piece, whole height.
    int levelTop = 0;
    for (int y = 0; y < panelH; y++)
        for (int x = 0; x < panelW; x++)
            sheet.Px[(sy + y) * sheet.W + sx + x] = LevelPixel(SourceX + x / Small, levelTop + y / Small);
    for (int look = 0; look < 3; look++)
    {
        int ry = y0 + 16 + look * cellH;
        sheet.Text(4, ry + cellH / 2 - 5, looks[look], white, 2);
        sheet.Fill(sx + look * groupW * Small + 2, sy + 2, looks[look].Length * 8 + 4, 14, unchecked((int)0xC0000000));
        sheet.Text(sx + look * groupW * Small + 4, sy + 4, looks[look], white, 2);
        for (int i = 0; i < frames.Count; i++)
        {
            var px = look switch { 0 => frames[i].Original(Nes), _ => c.Colour(frames[i].W, frames[i].H, frames[i].Idx, look == 2, out _) };
            sheet.Blit(LabelW + i * cellW, ry, frames[i].W, frames[i].H, px, Zoom);
            if (i < 2)
                sheet.Blit(sx + (look * groupW + i * 40 + 4) * Small, sy + (Ground - levelTop - frames[i].H) * Small,
                    frames[i].W, frames[i].H, px, Small);
        }
    }
    y0 += blockH + Gap;
}
string outPath = Path.Combine("packs", "generated", "colour-sample.png");
PngCodec.Save(outPath, PngImage.CreateArgb(sheet.W, sheet.H, sheet.Px));
Console.WriteLine($"Wrote {outPath} ({sheet.W}x{sheet.H}).");

// ===================================================================================================================

sealed class Frame
{
    public required int W, H;
    public required byte[] Idx;
    public static Frame Load(AssetPack pack, string key)
    {
        var e = pack.Frames.Frames[key];
        var img = pack.LoadImage(e.File);
        return new Frame { W = img.Width, H = img.Height, Idx = img.Indices! };
    }
    public int[] Original(Func<int, int> nes) => Idx.Select(v => v == 0 ? 0 : nes(16 + v)).ToArray();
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
        ['A'] = "010101111101101", ['C'] = "011100100100011", ['D'] = "110101101101110", ['E'] = "111100110100111",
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

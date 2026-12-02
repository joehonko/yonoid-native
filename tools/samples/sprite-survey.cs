#:project ../../src/YoNoid.Convert/YoNoid.Convert.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
// N9 step 1: which objects each level draws, for the sprite colour tables. Reads the Mesen captures (Mesen/captures/
// *.csv, RAM of every frame) and the base pack: per level (RAM $A9), every drawn object of slots 7-15 (flags $0600 bits
// 0-1, picture $0630, kind $0670) in order of appearance, with its pictures (the level's set, or the contest's set $10
// when $E5 overrides it), how many frames each was seen, its image size and palette shades, and the colour table that
// colours it in that level (sprite bank). Prints the list and writes one sheet per level, packs/generated/preview/
// survey-NN.png (one row per kind, its pictures at 3x in the level's own colours and banks; contest pictures left out).
// Run from the repo root:  dotnet run tools/samples/sprite-survey.cs
using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Converter.Colours;

var pack = AssetPack.Load(Path.Combine("packs", "generated", "base"));
var levels = pack.LevelNumbers.ToDictionary(n => n, pack.LoadLevelFile);
var spriteBank = ColourTables.SpriteBanks(pack);
var seen = new SortedDictionary<int, Dictionary<int, Dictionary<string, int>>>();   // level -> kind -> picture -> frames
var firstSeen = new Dictionary<(int Level, int Kind), long>();
long order = 0;
foreach (var file in Directory.GetFiles(Path.Combine("Mesen", "captures"), "*.csv").Order(StringComparer.Ordinal))
    foreach (var line in File.ReadLines(file))
    {
        var p = line.Split(',', 4);
        if (p.Length < 4 || p[1] != "s") continue;
        var ram = Convert.FromHexString(p[3]);
        if (ram.Length is not (0x800 or 0x200)) continue;
        byte At(int a) => ram.Length == 0x800 ? ram[a] : a < 0x100 ? ram[a] : ram[0x100 + a - 0x600];   // world captures: $00xx then $06xx
        int level = At(0xA9), set = At(0xE5);
        if (!levels.ContainsKey(level)) continue;
        for (int s = 7; s < 16; s++)
        {
            int flags = At(0x600 + s), picture = At(0x630 + s), kind = At(0x670 + s);
            if ((flags & 3) != 3 || picture is >= 0x7C and < 0x80) continue;
            string id = picture < 0x80 ? $"fx.{picture:x2}" : $"ls{(set != 0 ? set : levels[level].SpriteSet):x2}.{picture:x2}";
            if (!seen.TryGetValue(level, out var kinds)) seen[level] = kinds = [];
            if (!kinds.TryGetValue(kind, out var pictures)) kinds[kind] = pictures = [];
            pictures[id] = pictures.GetValueOrDefault(id) + 1;
            firstSeen.TryAdd((level, kind), order++);
        }
    }

string KeyIn(int level, string id) => $"{id}@{levels[level].SpriteBank}-{levels[level].BackgroundBank}";
const int Zoom = 3;
string output = Path.Combine("packs", "generated", "preview");
Directory.CreateDirectory(output);
foreach (var (level, kinds) in seen)
{
    var lf = levels[level];
    var screen = pack.Palettes.Screens[lf.PaletteNumber];
    Console.WriteLine($"== level {level} (set {lf.SpriteSet:x2}, banks {lf.SpriteBank}-{lf.BackgroundBank})");
    var rows = new List<List<PngImage>>();
    foreach (var (kind, pictures) in kinds.OrderBy(k => firstSeen[(level, k.Key)]))
    {
        Console.WriteLine($"  kind {kind,3}:");
        var images = new List<PngImage>();
        foreach (var (id, frames) in pictures.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            string key = pack.Frames.Frames.ContainsKey(KeyIn(level, id)) ? KeyIn(level, id) : id;
            if (!pack.Frames.Frames.TryGetValue(key, out var entry))
            {
                Console.WriteLine($"    {id,-8} {frames,6} frames  (no image)");
                continue;
            }
            var source = pack.LoadImage(entry.File);
            var shades = source.Indices!.Where(v => v != 0).Distinct().Order();
            string table = FrameKey.TryParse(key, out var frame) ? ColourTables.For(frame, spriteBank)?.Name ?? "-" : "-";
            Console.WriteLine($"    {id,-8} {frames,6} frames  {source.Width}x{source.Height}  shades {string.Join(" ", shades),-12} table: {table}");
            if (id.StartsWith("ls10", StringComparison.Ordinal) || shades.Count() == 0) continue;
            images.Add(PngImage.CreateArgb(source.Width, source.Height,
                source.Indices!.Select(v => v == 0 ? 0 : unchecked((int)0xFF000000) | pack.Palettes.Rgb(screen[16 + v])).ToArray()));
        }
        if (images.Count > 0) rows.Add(images);
    }
    if (rows.Count == 0) continue;
    // One row per kind (alternating shades), the row number as dots at the left (1-10, then again).
    var heights = rows.Select(r => r.Max(i => i.Height) * Zoom + 8).ToList();
    int width = Math.Max(200, rows.Max(r => r.Sum(i => i.Width * Zoom + 6)) + 40), height = heights.Sum();
    var argb = new int[width * height];
    Array.Fill(argb, unchecked((int)0xFF404858));
    for (int r = 0, top = 0; r < rows.Count; top += heights[r], r++)
    {
        if (r % 2 == 1)
            for (int y = top; y < top + heights[r]; y++)
                for (int x = 30; x < width; x++) argb[y * width + x] = unchecked((int)0xFF4A5468);
        for (int m = 0; m <= r % 10; m++)
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++) argb[(top + 4 + y + m / 5 * 4) * width + 4 + m % 5 * 4 + x] = -1;
        int left = 34;
        foreach (var image in rows[r])
        {
            for (int y = 0; y < image.Height * Zoom; y++)
                for (int x = 0; x < image.Width * Zoom; x++)
                {
                    int c = image.Argb![y / Zoom * image.Width + x / Zoom];
                    if ((uint)c >> 24 >= 0x80) argb[(top + 4 + y) * width + left + x] = c;
                }
            left += image.Width * Zoom + 6;
        }
    }
    PngCodec.Save(Path.Combine(output, $"survey-{level:D2}.png"), PngImage.CreateArgb(width, height, argb));
}
Console.WriteLine($"Sheets: {output}{Path.DirectorySeparatorChar}survey-NN.png");

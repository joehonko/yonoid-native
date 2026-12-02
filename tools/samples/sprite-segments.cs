#:project ../../src/YoNoid.Convert/YoNoid.Convert.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
// N9: for writing colour tables. Per picture (as drawn in level LEVEL): the shade grid (hex digit per pixel: slot x 4 +
// value) beside the segment map (a letter per segment, # for outline pixels; see PixelInfo.Segment), then each
// segment's size, box (relative to the drawn area, as the rules see it) and shades.
// Run from the repo root:  dotnet run tools/samples/sprite-segments.cs LEVEL ls00.94 fx.68 ...
using YoNoid.Assets.Pack; using YoNoid.Converter.Colours;
var pack = AssetPack.Load(Path.Combine("packs", "generated", "base"));
int level = int.Parse(args[0]);
var lf = pack.LoadLevelFile(level);
var screen = pack.Palettes.Screens[lf.PaletteNumber];
Console.WriteLine("colours: " + string.Join(" ", Enumerable.Range(1, 15).Where(v => v % 4 != 0).Select(v => $"{v}=#{pack.Palettes.Rgb(screen[16 + v]):X6}")));
foreach (var id in args.Skip(1))
{
    string key = $"{id}@{lf.SpriteBank}-{lf.BackgroundBank}";
    if (!pack.Frames.Frames.TryGetValue(key, out var e)) { Console.WriteLine($"{key}: none"); continue; }
    var img = pack.LoadImage(e.File);
    int w = img.Width, h = img.Height;
    var cap = new PixelInfo?[w * h];
    var rules = Enumerable.Range(1, 15).Select(v => new ColourRule(v, "x", 0, p => { cap[p.Y * w + p.X] = p; return true; })).ToArray();
    new ColourTable("probe", level, [id], rules).Colour(w, h, img.Indices!, false, out _, id);
    Console.WriteLine($"-- {key} {w}x{h}");
    const string L = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
    for (int y = 0; y < h; y++)
    {
        var a = new string(Enumerable.Range(0, w).Select(x => img.Indices![y * w + x] is var v && v == 0 ? '.' : "0123456789ABCDEF"[v]).ToArray());
        if (a.Trim('.').Length == 0) continue;
        var b = new string(Enumerable.Range(0, w).Select(x => cap[y * w + x] is not { } p ? '.' : p.Segment == 0 ? '#' : L[(p.Segment - 1) % L.Length]).ToArray());
        Console.WriteLine($"{y,2} {a}  {b}");
    }
    foreach (var g in cap.Where(p => p is { Segment: > 0 }).GroupBy(p => p!.Segment).Where(g => g.Count() >= 3))
    {
        var p = g.First()!;
        Console.WriteLine($"   {L[(g.Key - 1) % L.Length]}: size {p.SegmentSize} rows {p.SegmentTop:0.00}-{p.SegmentBottom:0.00} cols {p.SegmentLeft:0.00}-{p.SegmentRight:0.00} shades {string.Join(",", g.GroupBy(q => q!.Value).Select(s => $"{s.Key}x{s.Count()}"))}");
    }
}

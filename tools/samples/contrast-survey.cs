#:project ../../src/YoNoid.Convert/YoNoid.Convert.csproj
#:project ../../src/YoNoid.Render/YoNoid.Render.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
// N17 step 1: how well the sprite colours stand out from the level behind them. Builds the colour layers from the
// current tables (ColourLayer.Write, in a scratch folder), then plays each level 1-14 from the base pack with two fixed
// walks. Every few steps of normal play the native renderer (whole-frame sprites) draws the picture in Original, Natural
// and Shaded, once without objects (the background alone) and once per object alone (its shape). An object's edge
// pixel (next to a background pixel) is compared with that background pixel by OKLab distance (colour and lightness
// together; 0 = same, 1 = black against white); under the threshold it is "weak" (the outline measure). The fill
// measure compares the pixel one step further in (the body colour inside the outline) with the same background pixel.
// Objects whose origin is below the status bar's split are left out (whole-frame sprites take the bar's banks there).
// Per picture and level the share of
// weak edge pixels in each look is reported (only pictures a colour table colours; the others keep the original's
// colours). Writes packs/generated/preview/contrast.txt (ranked per level), contrast-NN.png (one row per listed
// picture, same order as the text: its worst Natural moment as Original | Natural | Shaded | Natural with the weak edge
// pixels in magenta, at 3x) and contrast-noid.png (Noid's worst moment in each level, one row per level).
// Pictures the captures show in a level but the walks never drew are listed as "not seen".
// Run from the repo root:  dotnet run -c Release tools/samples/contrast-survey.cs [threshold, default 0.10] [--levels 7,9]
using System.Globalization;
using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Converter.Colours;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.View;
using YoNoid.Render;

// Arguments: [threshold] [--levels 7,9] (only those levels: quicker while tuning a batch).
int levelsAt = Array.IndexOf(args, "--levels");
var only = levelsAt >= 0 ? args[levelsAt + 1].Split(',').Select(int.Parse).ToHashSet() : null;
var numbers = args.Where((a, i) => i != levelsAt && i != levelsAt + 1 || levelsAt < 0).ToArray();
double threshold = numbers.Length > 0 ? double.Parse(numbers[0], CultureInfo.InvariantCulture) : 0.10;
const int Every = 3, Steps = 2400, Zoom = 3, Pad = 6, MinEdges = 10;
const double ListShare = 0.15, WorseBy = 0.05, ListFill = 0.40, FillWorseBy = 0.10;
const int W = NativeRenderer.Width, H = NativeRenderer.Height;

var basePack = AssetPack.Load(Path.Combine("packs", "generated", "base"));
string scratch = Path.Combine(Path.GetTempPath(), "yonoid-contrast-" + Guid.NewGuid().ToString("N"));
Console.WriteLine("Building the colour layers from the current tables...");
ColourLayer.Write(basePack, scratch);
string[] looks = ["original", "natural", "shaded"];
var graphics = new[]
{
    new PackGraphics(new PackStack(basePack)),
    new PackGraphics(new PackStack(basePack, [AssetPack.Load(Path.Combine(scratch, "natural"))])),
    new PackGraphics(new PackStack(basePack, [AssetPack.Load(Path.Combine(scratch, "shaded"))])),
};
var renderers = graphics.Select(g => new NativeRenderer(g) { WholeFrameSprites = true }).ToArray();
var content = ContentFiles.Load(new PackStack(basePack));
var classic = ClassicFiles.Load(new PackStack(basePack));
var spriteBank = ColourTables.SpriteBanks(basePack);
var levelFiles = basePack.LevelNumbers.ToDictionary(n => n, basePack.LoadLevelFile);

// Two walks: the tests' walk (StateCopyTests.Walk), and longer jumps with the yo-yo at another rhythm.
Func<GameRun, int, Buttons>[] walks =
[
    (r, f) => r.Logic.Level.IsPlaying
        ? Buttons.Right | (f % 40 < 20 ? Buttons.A : Buttons.None) | (f % 25 < 3 ? Buttons.B : Buttons.None)
        : f % 30 < 3 ? Buttons.Start : Buttons.None,
    (r, f) => r.Logic.Level.IsPlaying
        ? Buttons.Right | (f % 90 < 45 ? Buttons.A : Buttons.None) | (f % 33 < 3 ? Buttons.B : Buttons.None)
        : f % 30 < 3 ? Buttons.Start : Buttons.None,
];

var stats = new Dictionary<(int Level, string Id), Stat>();
var noidWorst = new Dictionary<int, Moment>();
var full = looks.Select(_ => new int[W * H]).ToArray();
var bg = looks.Select(_ => new int[W * H]).ToArray();
var alone = new[] { new int[W * H], new int[W * H] };
var owners = new[] { new int[W * H], new int[W * H] };
var ents = new EntityView[FrameView.MaxEntities];
var start = DateTime.Now;

foreach (int level in levelFiles.Keys.Order().Where(l => only == null || only.Contains(l)))
{
    int samples = 0;
    foreach (var walk in walks)
    {
        var run = new GameRun(content, classic, level);
        run.ViewBuilder.BackgroundBase = graphics[0];
        for (int f = 0; f < Steps; f++)
        {
            run.Step(walk(run, f));
            if (!run.ViewBuilt || f % Every != 0) continue;
            var view = run.View;
            if (view.Scene != SceneKind.Play || view.Effects.Paused || view.Effects.PictureOff || view.Level.Level != level) continue;
            Sample(view, level);
            samples++;
        }
    }
    Console.WriteLine($"level {level,2}: {samples} pictures measured ({(DateTime.Now - start).TotalSeconds:F0} s)");
}

void Sample(FrameView view, int level)
{
    int n = view.EntityCount;
    int sequential = view.Order.SequentialCount;
    view.EntitySpan.CopyTo(ents);
    for (int l = 0; l < looks.Length; l++) renderers[l].Render(view, full[l]);
    view.EntityCount = 0;
    view.Order.SequentialCount = 0;
    for (int l = 0; l < looks.Length; l++) renderers[l].Render(view, bg[l]);
    // Each object's shape, drawn alone: the pixels that differ from the background. Original keeps its own shape;
    // Natural and Shaded share the colour layer's (the same images, coloured two ways).
    Array.Fill(owners[0], -1);
    Array.Fill(owners[1], -1);
    for (int i = 0; i < n; i++)
    {
        view.Entities[0] = ents[i];
        view.EntityCount = 1;
        view.Order.SequentialCount = Math.Min(1, sequential);
        for (int shape = 0; shape < 2; shape++)
        {
            renderers[shape].Render(view, alone[shape]);
            var o = owners[shape];
            for (int p = 0; p < W * H; p++)
                if (alone[shape][p] != bg[shape][p]) o[p] = o[p] == -1 ? i : -2;   // -2: objects overlap
        }
    }
    ents.AsSpan(0, n).CopyTo(view.Entities);
    view.EntityCount = n;
    view.Order.SequentialCount = sequential;

    var file = levelFiles[level];
    for (int i = 0; i < n; i++)
    {
        var e = ents[i];
        if (e.BehindBackground) continue;
        // Below the status bar's split the whole-frame sprites take the status bar's banks (noted in n17.md): left out.
        if (view.Camera.SplitOn && e.Y >= view.Camera.SplitLine) continue;
        string? id = ClassicSpriteList.LayoutIdOf(view, e, graphics[0].LevelSpriteSet);
        if (id == null) continue;
        bool isFixed = id.StartsWith("fx", StringComparison.Ordinal);
        var key = new FrameKey(isFixed, isFixed ? 0 : Convert.ToInt32(id[2..4], 16), e.Picture & 0xFF, file.SpriteBank, file.BackgroundBank);
        var table = ColourTables.For(key, spriteBank);
        if (table == null) continue;

        var edges = new int[looks.Length];
        var weak = new int[looks.Length];
        var fills = new int[looks.Length];
        var weakFill = new int[looks.Length];
        var weakNatural = new List<int>();
        var weakColours = new List<int>();   // the Natural colours of the weak pixels (outline: the edge pixel; fill: the one inside)
        int left = W, right = -1, top = H, bottom = -1;
        for (int l = 0; l < looks.Length; l++)
        {
            var o = owners[l == 0 ? 0 : 1];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int p = y * W + x;
                    if (o[p] != i) continue;
                    if (l == 1) { left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
                    // The nearest background colour among the 4 neighbours (the weakest side counts). "Fill": the
                    // pixel one step further in (inside the outline: the body colour) against that same background.
                    double best = double.MaxValue, bestFill = double.MaxValue;
                    int fillColour = 0;
                    foreach (var (dx, dy) in Neighbours)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= W || ny >= H || o[ny * W + nx] != -1) continue;
                        int back = bg[l][ny * W + nx];
                        best = Math.Min(best, OkDistance(full[l][p], back));
                        int ix = x - dx, iy = y - dy;
                        if (ix >= 0 && iy >= 0 && ix < W && iy < H && o[iy * W + ix] == i)
                        {
                            double d = OkDistance(full[l][iy * W + ix], back);
                            if (d < bestFill) { bestFill = d; fillColour = full[l][iy * W + ix]; }
                        }
                    }
                    if (best == double.MaxValue) continue;
                    edges[l]++;
                    if (best < threshold) { weak[l]++; if (l == 1) { weakNatural.Add(p); weakColours.Add(full[1][p]); } }
                    if (bestFill == double.MaxValue) continue;
                    fills[l]++;
                    if (bestFill < threshold) { weakFill[l]++; if (l == 1) { weakNatural.Add(p); weakColours.Add(fillColour); } }
                }
        }
        if (edges[1] < MinEdges) continue;
        var k = (level, id);
        if (!stats.TryGetValue(k, out var s)) stats[k] = s = new Stat(table.Name, e.Role, e.Kind);
        s.Samples++;
        for (int l = 0; l < looks.Length; l++)
        {
            s.Edges[l] += edges[l]; s.Weak[l] += weak[l];
            s.Fills[l] += fills[l]; s.WeakFill[l] += weakFill[l];
        }
        foreach (int c in weakColours) s.WeakColours[c & 0xFFFFFF] = s.WeakColours.GetValueOrDefault(c & 0xFFFFFF) + 1;
        double share = (double)(weak[1] + weakFill[1]) / (edges[1] + fills[1]);
        var box = (Math.Max(0, left - Pad), Math.Max(0, top - Pad), Math.Min(W - 1, right + Pad), Math.Min(H - 1, bottom + Pad));
        if (s.Worst == null || share > s.Worst.Share) s.Worst = Cut(box, share, weakNatural);
        if (e.Role == EntityRole.Player && (!noidWorst.TryGetValue(level, out var nw) || share > nw.Share))
            noidWorst[level] = s.Worst.Share == share ? s.Worst : Cut(box, share, weakNatural);
    }
}

Moment Cut((int L, int T, int R, int B) box, double share, List<int> weakPixels)
{
    int w = box.R - box.L + 1, h = box.B - box.T + 1;
    var panels = new int[4][];
    for (int l = 0; l < 3; l++)
    {
        panels[l] = new int[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) panels[l][y * w + x] = full[l][(box.T + y) * W + box.L + x];
    }
    panels[3] = (int[])panels[1].Clone();
    foreach (int p in weakPixels)
    {
        int x = p % W - box.L, y = p / W - box.T;
        if (x >= 0 && y >= 0 && x < w && y < h) panels[3][y * w + x] = 0xFF00FF;
    }
    return new Moment(share, w, h, panels);
}

// Pictures the captures show per level (as sprite-survey.cs reads them) that have a table but were never measured.
var captured = new HashSet<(int Level, string Id)>();
foreach (var csv in Directory.GetFiles(Path.Combine("Mesen", "captures"), "*.csv"))
    foreach (var line in File.ReadLines(csv))
    {
        var p = line.Split(',', 4);
        if (p.Length < 4 || p[1] != "s") continue;
        var ram = Convert.FromHexString(p[3]);
        if (ram.Length is not (0x800 or 0x200)) continue;
        byte At(int a) => ram.Length == 0x800 ? ram[a] : a < 0x100 ? ram[a] : ram[0x100 + a - 0x600];
        int level = At(0xA9), set = At(0xE5);
        if (!levelFiles.TryGetValue(level, out var lf) || set != 0) continue;   // contest pictures left out
        for (int s = 0; s < 16; s++)
        {
            int flags = At(0x600 + s), picture = At(0x630 + s);
            if ((flags & 3) != 3 || picture is >= 0x7C and < 0x80) continue;
            bool isFixed = picture < 0x80;
            var key = new FrameKey(isFixed, isFixed ? 0 : lf.SpriteSet, picture, lf.SpriteBank, lf.BackgroundBank);
            if (ColourTables.For(key, spriteBank) != null) captured.Add((level, key.LayoutId));
        }
    }

// Report and sheets.
string preview = Path.Combine("packs", "generated", "preview");
Directory.CreateDirectory(preview);
var text = new List<string>
{
    $"N17 contrast survey {DateTime.Now:yyyy-MM-dd HH:mm}: OKLab threshold {threshold.ToString(CultureInfo.InvariantCulture)}; weak = share of edge pixels under it (Original / Natural / Shaded).",
    $"Listed (numbered rows of contrast-NN.png): Natural or Shaded outline weak >= {ListShare:P0} or worse than Original by {WorseBy:P0}; or fill weak >= {ListFill:P0} or worse than Original by {FillWorseBy:P0}. Outline = the edge pixel against the background next to it; fill = the pixel inside it (the body colour) against that background.",
};
foreach (int level in levelFiles.Keys.Order().Where(l => only == null || only.Contains(l)))
{
    var all = stats.Where(s => s.Key.Level == level).Select(s => (s.Key.Id, Stat: s.Value))
        .OrderByDescending(s => Math.Max(s.Stat.Share(1), s.Stat.Share(2)) + 0.5 * Math.Max(s.Stat.FillShare(1), s.Stat.FillShare(2))).ToList();
    var listed = all.Where(s => Math.Max(s.Stat.Share(1), s.Stat.Share(2)) >= ListShare
        || s.Stat.Share(1) - s.Stat.Share(0) >= WorseBy || s.Stat.Share(2) - s.Stat.Share(0) >= WorseBy
        || Math.Max(s.Stat.FillShare(1), s.Stat.FillShare(2)) >= ListFill
        || Math.Max(s.Stat.FillShare(1), s.Stat.FillShare(2)) - s.Stat.FillShare(0) >= FillWorseBy).ToList();
    text.Add("");
    text.Add($"== level {level}: {all.Count} coloured pictures measured, {listed.Count} listed");
    int row = 0;
    foreach (var (id, s) in all)
    {
        bool isListed = listed.Any(x => x.Id == id);
        text.Add($"  {(isListed ? $"{++row,3}" : "   ")} {id,-8} {s.Table,-22} {s.Role,-6} kind {s.Kind,3}  edges {s.Edges[1],7}  outline O {s.Share(0),4:P0} N {s.Share(1),4:P0} S {s.Share(2),4:P0}  fill O {s.FillShare(0),4:P0} N {s.FillShare(1),4:P0} S {s.FillShare(2),4:P0}  worst N {s.Worst!.Share,4:P0}  weak colours {string.Join(" ", s.WeakColours.OrderByDescending(c => c.Value).Take(3).Select(c => $"{c.Key:X6}"))}");
    }
    var unseen = captured.Where(c => c.Level == level && !stats.ContainsKey(c)).Select(c => c.Id).Order(StringComparer.Ordinal).ToList();
    if (unseen.Count > 0) text.Add($"  not seen by the walks (in the captures): {string.Join(" ", unseen)}");
    if (listed.Count > 0) Sheet(Path.Combine(preview, $"contrast-{level:D2}.png"), [.. listed.Select(s => s.Stat.Worst!)]);
    else File.Delete(Path.Combine(preview, $"contrast-{level:D2}.png"));
}
if (noidWorst.Count > 0) Sheet(Path.Combine(preview, "contrast-noid.png"), [.. noidWorst.OrderBy(n => n.Key).Select(n => n.Value)]);
File.WriteAllLines(Path.Combine(preview, "contrast.txt"), text);
foreach (var line in text) Console.WriteLine(line);
Console.WriteLine($"Written: {preview}{Path.DirectorySeparatorChar}contrast.txt, contrast-NN.png, contrast-noid.png ({(DateTime.Now - start).TotalSeconds:F0} s)");
try { Directory.Delete(scratch, true); } catch (IOException) { }

// One row per moment: row number as dots at the left (1-10, then again), then the four panels at 3x.
void Sheet(string path, List<Moment> rows)
{
    var heights = rows.Select(r => r.H * Zoom + 8).ToList();
    int width = Math.Max(200, rows.Max(r => 4 * (r.W * Zoom + 6)) + 40), height = heights.Sum();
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
        var row = rows[r];
        for (int panel = 0; panel < 4; panel++)
        {
            int left = 34 + panel * (row.W * Zoom + 6);
            for (int y = 0; y < row.H * Zoom; y++)
                for (int x = 0; x < row.W * Zoom; x++)
                    argb[(top + 4 + y) * width + left + x] = unchecked((int)0xFF000000) | row.Panels[panel][y / Zoom * row.W + x / Zoom];
        }
    }
    PngCodec.Save(path, PngImage.CreateArgb(width, height, argb));
}

static double OkDistance(int a, int b)
{
    var (l1, a1, b1) = OkLab(a);
    var (l2, a2, b2) = OkLab(b);
    return Math.Sqrt((l1 - l2) * (l1 - l2) + (a1 - a2) * (a1 - a2) + (b1 - b2) * (b1 - b2));
}

static (double L, double A, double B) OkLab(int rgb)
{
    static double Lin(int c) { double v = c / 255.0; return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
    double r = Lin((rgb >> 16) & 0xFF), g = Lin((rgb >> 8) & 0xFF), b = Lin(rgb & 0xFF);
    double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
    double m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
    double s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
    return (0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
}

partial class Program
{
    static readonly (int Dx, int Dy)[] Neighbours = [(-1, 0), (1, 0), (0, -1), (0, 1)];
}

sealed record Moment(double Share, int W, int H, int[][] Panels);

sealed class Stat(string table, EntityRole role, byte kind)
{
    public string Table => table;
    public EntityRole Role => role;
    public byte Kind => kind;
    public long[] Edges = new long[3];
    public int Samples;
    public long[] Weak = new long[3];
    public long[] Fills = new long[3], WeakFill = new long[3];
    public Dictionary<int, int> WeakColours = [];
    public Moment? Worst;
    public double Share(int look) => Edges[look] == 0 ? 0 : (double)Weak[look] / Edges[look];
    public double FillShare(int look) => Fills[look] == 0 ? 0 : (double)WeakFill[look] / Fills[look];
}

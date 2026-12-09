#:project ../../src/YoNoid.Convert/YoNoid.Convert.csproj
#:project ../../src/YoNoid.Render/YoNoid.Render.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
// N23 step 1: where the original's camera stops or runs by itself, and where Noid then stands in the 384 px wide picture.
// Numbers come from real play: every full-RAM capture in Mesen/captures (play frames only: mode 2, sub-mode 7). Pictures
// come from fixed walks played from the base pack. Each level's steps are sorted into kinds:
//   start     camera less than 64 px from the level's start (the wide picture shows nothing left of it)
//   end       camera in the last page: it no longer follows, the wide picture shows nothing right of the level
//   self      the screen scrolls by itself (level 7)
//   vertical  level 13 and the climbs of levels 6 and 9 (no level beside the screen)
//   follow    everything else: the camera follows Noid
// Writes packs/generated/preview/widescreen.txt and widescreen-NN.png (2x; one row per moment: today's wide picture, then
// the shifted one; the yellow lines mark the original's screen).
// Run from the repo root:  dotnet run -c Release tools/samples/widescreen-survey.cs
using System.Text;
using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.View;
using YoNoid.Render;

const int M = NativeRenderer.MaxMargin, W = 256 + 2 * M, H = 240, Zoom = 2, Pad = 8;
var pack = AssetPack.Load(Path.Combine("packs", "generated", "base"));
var stack = new PackStack(pack);
var graphics = new PackGraphics(stack);
var content = ContentFiles.Load(stack);
var classic = ClassicFiles.Load(stack);
string preview = Path.Combine("packs", "generated", "preview");
Directory.CreateDirectory(preview);
var text = new StringBuilder();
void Say(string s) { Console.WriteLine(s); text.AppendLine(s); }

string Kind(int level, int camera, int page, int limit, bool vertical, bool self) =>
    vertical ? "vertical" : self ? "self" : camera < M ? "start" : page == limit ? "end" : "follow";

// 1. The captures: Noid's screen x per level and kind.
var xs = new SortedDictionary<(int Level, string Kind), int[]>();
foreach (string file in Directory.GetFiles(Path.Combine("Mesen", "captures"), "*.csv").Order())
    foreach (string line in File.ReadLines(file))
    {
        var p = line.Split(',', 4);
        if (p.Length < 4 || p[1] != "s" || p[3].Length < 0x1000) continue;
        int Ram(int a) => Convert.ToInt32(p[3].Substring(a * 2, 2), 16);
        if (Ram(0x70) != 2 || Ram(0x71) != 7 || (Ram(0x77) & 0x40) != 0 || (Ram(0x600) & 0x80) != 0) continue;
        int level = Ram(0xA9), page = Ram(0x92);
        var key = (level, Kind(level, page * 256 + Ram(0x62), page, Ram(0x90), (Ram(0x77) & 0x80) != 0, (Ram(0xD3) & 0x40) != 0));
        if (!xs.TryGetValue(key, out var h)) xs[key] = h = new int[256];
        h[Ram(0x610)]++;
    }
Say("Noid's screen x in the captures (wide picture: add 64, its width is 384)");
Say("level kind      steps   lowest  5%  middle  95%  highest | steps under 44, over 212");
foreach (var ((level, kind), h) in xs)
{
    int n = h.Sum();
    int At(double share) { int left = (int)(share * (n - 1)); for (int x = 0; ; x++) if ((left -= h[x]) < 0) return x; }
    Say($"{level,5} {kind,-8} {n,6}   {At(0),5} {At(0.05),4} {At(0.5),6} {At(0.95),5} {At(1),7} | {h.Take(44).Sum(),6} {h.Skip(213).Sum(),6}");
}

// 2. Walks: the moment furthest from the picture's useful zone per kind, today and shifted.
Say("");
Say("Pictures (widescreen-NN.png, rows from the top)");
foreach (int level in pack.LevelNumbers.Order())
{
    var rows = new Dictionary<string, (int Score, int[] Now, int[] Shifted, string Note)>();
    foreach (int walk in new[] { 0, 1, 2 })
    {
        var run = new GameRun(content, classic, level, rules: new GameRules(false, Lives: LivesRule.Infinite));
        run.ViewBuilder.BackgroundBase = graphics;
        run.ViewBuilder.BackgroundMargin = BackgroundAdapter.RingReach;
        var native = new NativeRenderer(graphics) { Margin = M };
        for (int f = 0; f < 5000; f++)
        {
            var l = run.Logic.Level;
            // 0: right, jumping; 1: mostly right with pauses (level 7: drifts to the left edge); 2: longer jumps.
            Buttons held = !l.IsPlaying ? f % 30 < 3 ? Buttons.Start : Buttons.None
                : walk == 1 && f % 600 > 300 ? Buttons.Left | (f % 40 < 20 ? Buttons.A : Buttons.None)
                : Buttons.Right | (f % (walk == 2 ? 90 : 40) < (walk == 2 ? 45 : 20) ? Buttons.A : Buttons.None) | (f % 25 < 3 ? Buttons.B : Buttons.None);
            run.Step(held);
            if (run.Frozen != null) break;
            var v = run.View;
            if (!run.ViewBuilt || f % 2 != 0 || v.Scene != SceneKind.Play || v.Effects.PictureOff || v.Level.Level != level) continue;
            var player = run.Logic.Player;
            if ((player.ObjectFlags & 0x80) != 0 || v.Background.BandCount == 0 || v.Background.Bands[0].Layer != LayerKind.Level) continue;
            int camera = v.Camera.CameraX, x = player.ScreenX;
            bool self = (run.Logic.Objects!.World.WorldFlags & 0x40) != 0;
            string kind = Kind(level, camera, l.Page, l.PageLimit, v.Camera.VerticalScrolling, self);
            if (kind == "self") kind = x < 100 ? "self, left" : "self, right";
            int width = graphics.LevelWidth(level);
            int shift = kind switch
            {
                "vertical" => 0,
                "start" => M - camera,
                "end" => -Math.Max(0, camera + 256 + M - width),
                "self, left" => Math.Min(0, x - 76),
                "self, right" => Math.Max(0, x - 180),
                _ => 0,
            };
            shift = Math.Clamp(shift, -M, M);
            int score = Math.Abs(shift) * 1000 + (v.EntityCount + v.WaitingCount);
            if (rows.TryGetValue(kind, out var best) && best.Score >= score) continue;
            int[] now = new int[W * H], moved = new int[W * H];
            native.Shift = 0;
            native.Render(v, now);
            native.Shift = shift;
            native.Render(v, moved);
            for (int y = 0; y < 200; y += 2)
            {
                now[y * W + M] = now[y * W + M + 255] = 0xFFFF00;
                moved[y * W + M - shift] = moved[y * W + M - shift + 255] = 0xFFFF00;
            }
            rows[kind] = (score, now, moved, $"{kind}: camera {camera}, area {run.Logic.Objects.World.AreaPart}, Noid x {x}, shift {shift}");
        }
    }
    var order = rows.OrderBy(r => r.Key).ToList();
    Say($"level {level}: " + string.Join(" | ", order.Select(r => r.Value.Note)));
    if (order.Count == 0) continue;
    int sw = (2 * W + Pad) * Zoom, sh = (order.Count * (H + Pad) - Pad) * Zoom;
    var sheet = new int[sw * sh];
    Array.Fill(sheet, unchecked((int)0xFF808080));
    for (int r = 0; r < order.Count; r++)
        for (int y = 0; y < H * Zoom; y++)
            for (int x = 0; x < W * Zoom; x++)
            {
                int o = (r * (H + Pad) * Zoom + y) * sw + x, i = y / Zoom * W + x / Zoom;
                sheet[o] = unchecked((int)0xFF000000) | order[r].Value.Now[i];
                sheet[o + (W + Pad) * Zoom] = unchecked((int)0xFF000000) | order[r].Value.Shifted[i];
            }
    PngCodec.Save(Path.Combine(preview, $"widescreen-{level:00}.png"), PngImage.CreateArgb(sw, sh, sheet));
}
File.WriteAllText(Path.Combine(preview, "widescreen.txt"), text.ToString());

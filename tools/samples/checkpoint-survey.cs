#:project ../../src/YoNoid.Assets/YoNoid.Assets.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
// N13 step 1: where each level's checkpoints (restart points) could go. A restart is a camera position (one 32 px column,
// or a whole page of 240 px in level 13) and the x where Noid drops in from the top of the screen (the original drops him at x 48, x 26 in
// levels 10 and 11; a checkpoint may choose another x, 32-200). A spot is safe when there is solid ground at one height
// (an 8 px step allowed for slopes) from 24 px left to 24 px right of Noid, so a first step either way keeps him on
// the platform, and no object of the level list starts within 64 px
// of him (the restart creates the screen's objects as if scrolled there, N13 step 6). In the swimming level (8) and in
// level 14 (no solid tiles) Noid needs open space instead of ground. The tool picks the safe spot nearest to 1/3 and
// 2/3 of the level (1/2 for short levels), within a sixth of the level, and writes one sheet per level,
// packs/generated/preview/checkpoints-NN.png: the whole level at 1/4 with the restart screens outlined, then each
// restart screen at 2x with Noid's drop line (yellow), where he lands (red) and the objects near (green squares).
// Level 9's second part (behind its area change) is not in the Tiled export: its restart is the area change's landing.
// Run from the repo root:  dotnet run tools/samples/checkpoint-survey.cs
using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;

var pack = AssetPack.Load(Path.Combine("packs", "generated", "base"));
string preview = Path.Combine("packs", "generated", "preview");
Directory.CreateDirectory(preview);
const int Screen = 256, ScreenH = 224, Margin = 2, Near = 64;

var Harmless = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(pack.Directory, "content", "kinds.json"))).RootElement
    .EnumerateArray().Where(k => (k.GetProperty("properties").GetInt32() & 0x20) != 0).Select(k => k.GetProperty("id").GetInt32()).ToHashSet();

foreach (int level in pack.LevelNumbers.Order())
{
    var file = pack.LoadLevelFile(level);
    var (columns, rows, blocks) = TiledMap.Read(File.ReadAllText(Path.Combine(pack.Directory, file.Map)));
    var grid = new LevelGrid(file, blocks);
    int originalX = level is 10 or 11 ? 26 : 48;
    bool floats = level is 8 or 14;
    int hazardBelow = level == 8 ? 0xA8 : 0;   // level 8: solid tiles below $A8 hurt (classic rom-notes, Hypothesis)
    bool Solid(int tile) => tile >= file.SolidFrom && tile < file.SolidBefore && tile >= hazardBelow;
    bool Blocked(int tile) => tile >= file.SolidFrom && tile < file.SolidBefore;   // walls and the mines alike
    var objects = LevelEdits.ObjectsOf(file);   // level positions (x, y) in pixels
    // Level 13's climb is crowded with items and conveyors: there only objects that hurt count (kind property bit 5 =
    // harmless, content/kinds.json; N13 step 6). The other levels keep the rule their approved points were chosen by.
    if (level == 13) objects = [.. objects.Where(o => (Harmless.Contains(o.Kind)) == false)];

    // The vertical level stores 8 block rows (256 px) per page but shows 240 px of each (rom-notes N2): a camera Y
    // (page x 240 + fine) plus a screen y is this map y.
    int MapY(int camY, int y) => file.Vertical ? (camY + y) / 240 * 256 + (camY + y) % 240 : camY + y;

    // Where Noid lands (screen y) dropping at screen x from the top of a screen at camera (camX, camY); null = unsafe.
    int? Landing(int camX, int camY, int x, int reach)
    {
        int tileX(int dx) => (camX + x + dx) / 8;
        int? landing = null;
        if (floats)
        {
            // A wide clear area: level 8's solid tiles are mines that hurt, and the screen keeps moving (user, 2026-11-21).
            for (int dx = -48; dx <= 48; dx += 4)
                for (int y = 0; y <= 112; y += 4)
                    if (Blocked(grid.TileAt(tileX(dx), MapY(camY, y) / 8))) return null;
            landing = 48;
        }
        else
        {
            // Ground at the same height (one 8 px step for slopes) from 24 px left to 24 px right of Noid: his box is 11 px
            // a side, so a first step either way does not take him over an edge (user, 2026-11-21).
            int top = int.MaxValue, bottom = int.MinValue;
            for (int dx = -reach; dx <= reach; dx += 8)
            {
                int? found = null;
                for (int y = 16; y < ScreenH && found == null; y += 8)
                {
                    int ty = MapY(camY, y) / 8;
                    if (ty >= grid.TileRows) break;
                    if (Solid(grid.TileAt(tileX(dx), ty))) found = y;
                }
                if (found is not int f) return null;
                top = Math.Min(top, f);
                bottom = Math.Max(bottom, f);
            }
            if (bottom - top > 8) return null;
            landing = top;
        }
        int px = camX + x, py = MapY(camY, landing!.Value);
        foreach (var o in objects)
            if (Math.Abs(o.X - px) < Near && Math.Abs(o.Y - py) < Near + 32) return null;
        return landing;
    }
    // The safe drop x on a screen with the most ground on both sides (up to 64 px a side: Noid near the middle of his
    // platform); among equals the original's x first, then nearer the left edge.
    (int X, int Y)? Spot(int c, int reach)
    {
        int camX = file.Vertical ? 0 : c * 32, camY = file.Vertical ? c * 240 : 0;
        (int X, int Y, int Room)? best = null;
        foreach (int x in new[] { originalX }.Concat(Enumerable.Range(4, 22).Select(i => i * 8)).Distinct())
        {
            if (Landing(camX, camY, x, reach) is not int y) continue;
            int room = reach;
            while (room < 64 && Landing(camX, camY, x, room + 8) == y) room += 8;
            if (best == null || room > best.Value.Room) best = (x, y, room);
        }
        return best is { } b ? (b.X, b.Y) : null;
    }

    int along = file.Vertical ? rows : columns, screenSpan = (file.Vertical ? ScreenH : Screen) / 32;
    // Level 13 climbs from its start (camera Y 2640, page 11) to the top. Its restarts stand at whole pages (camera Y =
    // page x 240), where the set-up's map pointer and row counters move in whole steps (N13 step 6).
    int last = file.Vertical ? 2640 / 240 : along - screenSpan;
    int unit = file.Vertical ? 240 : 32;
    double[] targets = last * (file.Vertical ? 240 : 32) >= 2560 ? [1 / 3.0, 2 / 3.0] : [0.5];
    var chosen = new List<(int C, int X, int Y)>();
    foreach (double t in targets)
    {
        int target = (int)Math.Round(file.Vertical ? last * (1 - t) : last * t);
        (int C, int X, int Y)? best = null;
        // 24 px a side within a sixth of the level of the target; where there is none (narrow platforms), 16 px a side
        // within a quarter.
        foreach (var (reach, window) in new[] { (24, Math.Max(1, last / 6)), (16, file.Vertical ? last : last / 4) })
            for (int d = 0; d <= window && best == null; d++)
                foreach (int c in new[] { target - d, target + d })
                    if (best == null && c >= (file.Vertical ? 1 : Margin) && c <= last - (file.Vertical ? 1 : Margin) && chosen.All(k => k.C != c) && Spot(c, reach) is var (x, y))
                        best = (c, x, y);
        if (best is { } b) chosen.Add(b);
        Console.WriteLine(best is not { } s
            ? $"level {level,2}: no safe spot near {t:P0}"
            : $"level {level,2}: {t,4:P0} -> {(file.Vertical ? "page" : "column")} {s.C,3} (camera {(file.Vertical ? "Y" : "X")} {s.C * unit,4} of {last * unit}), drop x {s.X,3}, lands at y {s.Y,3}");
    }

    // The sheet.
    var map = PngCodec.Load(Path.Combine(preview, $"level{level:D2}.png"));
    int smallW = map.Width / 4, smallH = map.Height / 4, zoomW = Screen * 2, zoomH = ScreenH * 2;
    int width = (file.Vertical ? smallW + 8 : 0) + Math.Max(file.Vertical ? 0 : smallW, (zoomW + 8) * Math.Max(1, chosen.Count)) + 8;
    int height = file.Vertical ? Math.Max(smallH, zoomH) + 8 : smallH + 8 + zoomH + 8;
    var argb = Enumerable.Repeat(unchecked((int)0xFF202020), width * height).ToArray();
    void Put(int x, int y, int c) { if (x >= 0 && y >= 0 && x < width && y < height) argb[y * width + x] = c; }
    for (int y = 0; y < smallH; y++)
        for (int x = 0; x < smallW; x++) Put(4 + x, 4 + y, map.ColorAt(x * 4, y * 4));
    const int Red = unchecked((int)0xFFFF3030), Yellow = unchecked((int)0xFFFFE040), Green = unchecked((int)0xFF30FF60);
    for (int k = 0; k < chosen.Count; k++)
    {
        var (c, dropX, land) = chosen[k];
        int camX = file.Vertical ? 0 : c * 32, camY = file.Vertical ? c * 240 : 0;
        int sx = 4 + camX / 4, sy = 4 + MapY(camY, 0) / 4, sw = Screen / 4, sh = ScreenH / 4;
        for (int i = 0; i < sw; i++) { Put(sx + i, sy, Red); Put(sx + i, sy + sh - 1, Red); }
        for (int i = 0; i < sh; i++) { Put(sx, sy + i, Red); Put(sx + sw - 1, sy + i, Red); }
        int ox = (file.Vertical ? smallW + 12 : 4) + k * (zoomW + 8), oy = file.Vertical ? 4 : 4 + smallH + 8;
        void Zoom(int x, int y, int colour) { for (int j = 0; j < 4; j++) Put(ox + x * 2 + j % 2, oy + y * 2 + j / 2, colour); }
        for (int y = 0; y < ScreenH; y++)
            for (int x = 0; x < Screen; x++)
            {
                int mx = camX + x, my = MapY(camY, y);
                int colour = mx < map.Width && my < map.Height ? map.ColorAt(mx, my) : unchecked((int)0xFF000000);
                if (x == dropX && y < land && y % 4 < 2) colour = Yellow;
                if (Math.Abs(x - dropX) <= 8 && y == land - 1) colour = Red;
                Zoom(x, y, colour);
            }
        foreach (var o in objects)
        {
            int x = o.X - camX, y = o.Y - MapY(camY, 0);
            if (x < -8 || x > Screen + 8 || y < -8 || y > ScreenH + 8) continue;
            for (int i = -4; i <= 4; i++) { Zoom(x + i, y - 4, Green); Zoom(x + i, y + 4, Green); Zoom(x - 4, y + i, Green); Zoom(x + 4, y + i, Green); }
        }
    }
    PngCodec.Save(Path.Combine(preview, $"checkpoints-{level:D2}.png"), PngImage.CreateArgb(width, height, argb));
}

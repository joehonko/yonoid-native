#:project ../../src/YoNoid.Assets/YoNoid.Assets.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
// Writes the sample content layer packs/samples/new-enemy (N7 step 9): a new enemy, "enemy.hopper", with its own
// kind values, behaviour script and four pictures drawn here (original art, nothing from the ROM), placed in level 1.
// Run from the repo root:  dotnet run tools/samples/new-enemy.cs
using System.Text;
using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;

string dir = Path.Combine("packs", "samples", "new-enemy");
if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
var pack = new PackBuilder("tools/samples/new-enemy.cs", null) { IsLayer = true, Name = "sample: new enemy (hopper)" };

// ---- Pictures: a round green hopper, 24x24, feet at the bottom. Picture +0/+1 face left (two leg phases), +2/+3 right.
const int W = 24, H = 24;
uint body = 0xFF3FA34D, belly = 0xFFB8E07A, dark = 0xFF1E5A2A, eye = 0xFFFFFFFF, pupil = 0xFF101010, mouth = 0xFFC0392B;
for (int n = 0; n < 4; n++)
{
    bool right = (n & 2) != 0, stretched = (n & 1) != 0;
    var px = new uint[W * H];
    void Set(int x, int y, uint c)
    {
        if (right) x = W - 1 - x;   // drawn facing left, mirrored for right
        if (x is >= 0 and < W && y is >= 0 and < H) px[y * W + x] = c;
    }
    int top = stretched ? 3 : 6;   // the body sits higher in the hopping phase
    // Body: an ellipse with a dark outline.
    double cx = 12, cy = top + 8, rx = 9.5, ry = 7.5;
    for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            double d = (x + 0.5 - cx) * (x + 0.5 - cx) / (rx * rx) + (y + 0.5 - cy) * (y + 0.5 - cy) / (ry * ry);
            if (d <= 1) Set(x, y, d > 0.72 ? dark : y > cy + 1 && Math.Abs(x + 0.5 - cx) < 5 ? belly : body);
        }
    // Eyes (looking left), mouth.
    foreach (var (ex, ey) in new[] { (6, top + 3), (11, top + 2) })
    {
        for (int y = 0; y < 4; y++) for (int x = 0; x < 3; x++) Set(ex + x, ey + y, eye);
        Set(ex, ey + 2, pupil); Set(ex, ey + 1, pupil);
    }
    for (int x = 4; x < 10; x++) Set(x, top + 9, mouth);
    // Legs: tucked, or stretched down to the ground.
    int legTop = (int)(cy + ry) - 1, legEnd = H - 1;
    foreach (int lx in new[] { 6, 16 })
    {
        if (stretched)
            for (int y = legTop; y <= legEnd; y++) { Set(lx, y, dark); Set(lx + 1, y, body); }
        else
            for (int x = -1; x < 4; x++) { Set(lx + x, legEnd, dark); Set(lx + x, legEnd - 1, body); }
    }
    var image = PngImage.CreateArgb(W, H, px.Select(p => unchecked((int)p)).ToArray());
    string file = $"frames/hopper-{n}.png";
    pack.AddImage(file, image);
    pack.Frames.Frames[$"hopper.{n}"] = new FrameEntry { File = file, Width = W, Height = H, OriginX = 12, OriginY = H };
}

// ---- Behaviour: walk toward the player, hop, again.
pack.Add("content/scripts/hopper.txt", Encoding.UTF8.GetBytes("""
    # enemy.hopper (sample content, N7): heads for the player, walks a little, hops, and starts again.
    start:
    head-player
    speed 6
    move $18
    jump 3 $28
    yield
    goto start

    """.Replace("\r", "")));

// ---- The additions: the picture group, the script, the kind, and a placement in level 1 (column 17, a free one).
pack.Add(ContentAdditions.File, Encoding.UTF8.GetBytes("""
    {
      "pictures": [ { "name": "hopper" } ],
      "scripts": [ { "name": "hopper-walk", "file": "content/scripts/hopper.txt" } ],
      "kinds": [
        {
          "name": "enemy.hopper",
          "startScript": "hopper-walk",
          "defeatScript": 114,
          "picture": "hopper",
          "score": 2,
          "properties": 0,
          "animation": 6,
          "toughness": 2,
          "halfWidth": 10,
          "height": 22,
          "topHalfWidth": 10
        }
      ],
      "placements": [ { "level": 1, "x": 544, "y": 96, "kind": "enemy.hopper" } ]
    }

    """.Replace("\r", "")));

pack.Write(dir);
Console.WriteLine($"Wrote {dir}");

using YoNoid.Core.Tests.Content;
using Xunit.Abstractions;
using YoNoid.Core.Player;
using YoNoid.Core.Sprites;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N2 step 4: the offline layout decoder against the sprite list builder. For every layout the captures ever used, the
/// decoded pieces, placed at many object positions with the ordinary "on screen" flags, must give exactly the entries
/// the builder writes for that object alone.
/// </summary>
[Trait("Category", "Rom")]
public class SpriteLayoutTests(ITestOutputHelper output)
{
    private static readonly int[] Xs = [0, 3, 8, 100, 200, 240, 247, 248, 255];
    private static readonly int[] Ys = [0, 5, 16, 100, 200, 230, 231, 232, 250, 255];

    private static PrgView Bank0() => new(NesRom.Load(Fixtures.Require(Fixtures.RomPath)), switchableBank: 0);

    [SkippableFact]
    public void Every_captured_layout_decodes_and_matches_the_builders_output()
    {
        var bank0 = Bank0();
        var layouts = new SpriteLayouts(bank0);
        var builder = new SpriteListBuilder(TestContent.ClassicFor(NesRom.Load(Fixtures.Require(Fixtures.RomPath))).SpriteLayouts);
        var used = CapturedPictures.All(bank0);
        Assert.True(used.Count > 300, $"only {used.Count} layouts found in the captures");

        int checkedPlacements = 0, pieceCount = 0;
        foreach (var (use, levels) in used.OrderBy(u => u.Key.Fixed ? 0 : 1).ThenBy(u => u.Key.Set).ThenBy(u => u.Key.Picture))
        {
            var layout = layouts.Get(use.Fixed, use.Set, use.Picture, out string? problem);
            Assert.True(layout != null, $"{(use.Fixed ? "fixed" : $"set {use.Set:X2}")} picture {use.Picture:X2} (levels {string.Join(",", levels)}) does not decode: {problem}");
            pieceCount += layout!.Pieces.Count;
            foreach (int x in Xs)
                foreach (int y in Ys)
                {
                    var objects = new ObjectTable();
                    objects[0].Show();
                    objects[0].X = (byte)x;
                    objects[0].Y = (byte)y;
                    objects[0].Frame = (byte)use.Picture;
                    var state = new SpriteState { FirstSlot = 0, SecondSlot = 0xFF, LevelSetOverride = (byte)use.Set };
                    var oam = new byte[256];
                    builder.Build(objects, state, 1, oam);   // level 1 -> set 0, so a set of 0 needs no override

                    for (int i = 0; i < layout.Pieces.Count; i++)
                    {
                        var p = layout.Pieces[i];
                        int sy = y + p.Dy, sx = x + p.Dx;
                        bool yVisible = p.Dy < 0 ? sy >= 0 : sy < 0xE8;
                        bool xVisible = p.Dx < 0 ? sx >= 0 : sx < 0xF8;
                        int at = 4 + i * 4;
                        string where = $"{(use.Fixed ? "fixed" : $"set {use.Set:X2}")} picture {use.Picture:X2} at ({x},{y}), piece {i}";
                        if (!yVisible || !xVisible)
                        {
                            Assert.True(oam[at] == 0xF4, $"{where}: should be hidden, builder wrote Y={oam[at]:X2}");
                            continue;
                        }
                        Assert.True(oam[at] == (byte)sy && oam[at + 1] == p.Tile && oam[at + 2] == p.Attribute && oam[at + 3] == (byte)sx,
                            $"{where}: expected {(byte)sy:X2} {p.Tile:X2} {p.Attribute:X2} {(byte)sx:X2}, builder wrote {oam[at]:X2} {oam[at + 1]:X2} {oam[at + 2]:X2} {oam[at + 3]:X2}");
                    }
                    checkedPlacements++;
                }
        }
        output.WriteLine($"{used.Count} captured layouts ({pieceCount} pieces), {checkedPlacements} placements compared");
    }

    [SkippableFact]
    public void Layout_tables_are_mostly_real_and_rejections_have_reasons()
    {
        var layouts = new SpriteLayouts(Bank0());
        int fixedOk = 0;
        var reasons = new Dictionary<string, int>();
        for (int p = 0; p < 0x7C; p++)
        {
            if (layouts.Get(true, 0, p, out string? problem) != null) fixedOk++;
            else reasons[problem!] = reasons.GetValueOrDefault(problem!) + 1;
        }
        output.WriteLine($"fixed pictures: {fixedOk} of {0x7C} decode; rejected: " + string.Join("; ", reasons.Select(r => $"{r.Key} x{r.Value}")));
        Assert.InRange(fixedOk, 100, 0x7C);

        foreach (int set in layouts.SetsOfLevels().Concat([0x0A, 0x0C, 0x0E, 0x10]).Distinct().Order())
        {
            int ok = 0;
            for (int p = 0x80; p <= 0xFF; p++) if (layouts.Get(false, set, p, out _) != null) ok++;
            output.WriteLine($"set {set:X2}: {ok} of 128 pictures decode");
            Assert.True(ok > 20);
        }
    }
}

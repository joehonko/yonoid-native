using YoNoid.Core.Ppu;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>
/// Compares our renderer with a Mesen screenshot of the same frame. Needs the user's ROM and a snapshot made with
/// tools/mesen/snapshot-frame.lua (both git-ignored); reported as skipped when either is missing.
/// </summary>
[Trait("Category", "Rom")]
public class SnapshotRenderTests
{
    private static (NesPpu ppu, int[] shot) Load(string name = Fixtures.Frame1)
    {
        string rom = Fixtures.Require(Fixtures.RomPath);
        string txt = Fixtures.Require(name + ".txt"), png = Fixtures.Require(name + ".png");
        var ppu = FrameSnapshot.Load(txt, NesRom.Load(rom).Chr);
        int[] shot = Fixtures.ReadPng(png, out int w, out int h);
        Assert.Equal((256, 240), (w, h));
        return (ppu, shot);
    }

    [SkippableTheory]
    [InlineData(Fixtures.Frame1)]
    [InlineData(Fixtures.Level2)]
    [InlineData(Fixtures.QuakeNegative)]
    [InlineData(Fixtures.ContestBoard)]
    [InlineData(Fixtures.ContestMessage)]
    [InlineData(Fixtures.Story1)]
    [InlineData(Fixtures.Story2)]
    [InlineData(Fixtures.Story3)]
    public void Colour_indices_map_one_to_one_onto_Mesen_colours(string name)
    {
        // Geometry check that does not depend on our palette: if every pixel that we draw with the same NES colour
        // has the same Mesen colour (and vice versa), we put the right tiles in the right places.
        var (ppu, shot) = Load(name);
        var idx = new byte[256 * 240];
        ppu.RenderIndexed(idx);

        var byIndex = new Dictionary<int, Dictionary<int, int>>();
        for (int i = 0; i < idx.Length; i++)
        {
            // Known: a mid-line address write at the first split garbles the end of that line on the hardware (not modelled).
            if (i / 256 == ppu.Oam[0] + 1 && i % 256 >= 224) continue;
            // Known: in the contest the background bank switches in the middle of line 168 (from x = 208), which is not modelled.
            if (ppu.Oam[0] == 0x8A && i / 256 == 168 && i % 256 >= 208) continue;
            if (!byIndex.TryGetValue(idx[i], out var d)) byIndex[idx[i]] = d = new();
            d[shot[i]] = d.GetValueOrDefault(shot[i]) + 1;
        }
        var bad = byIndex.Where(kv => kv.Value.Count > 1).Select(kv =>
            $"index {kv.Key:X2} -> " + string.Join(", ", kv.Value.Select(c => $"{c.Key:X6}x{c.Value}"))).ToList();
        Assert.True(bad.Count == 0, "Pixels with one NES colour but several Mesen colours:\n" + string.Join("\n", bad));
    }

    [SkippableFact]
    public void Generated_palette_is_close_to_Mesen()
    {
        var (ppu, shot) = Load();
        var idx = new byte[256 * 240];
        ppu.RenderIndexed(idx);
        var palette = new NesPalette();
        double worst = 0;
        string report = "";
        foreach (int index in idx.Distinct().OrderBy(i => i))
        {
            int pos = Array.IndexOf(idx, (byte)index);
            var (er, eg, eb) = NesPalette.Unpack(shot[pos]);
            var (gr, gg, gb) = NesPalette.Unpack(palette[index]);
            double dist = Math.Sqrt(Math.Pow(er - gr, 2) + Math.Pow(eg - gg, 2) + Math.Pow(eb - gb, 2));
            worst = Math.Max(worst, dist);
            report += $"{index:X2}: mesen {er},{eg},{eb} ours {gr},{gg},{gb} (off by {dist:F0})\n";
        }
        Assert.True(worst < 8, report);
    }

    /// <summary>
    /// The bands the game window sets (the playfield from line 0 with its scroll, then <see cref="StatusBands"/> for the
    /// split line) draw the same whole picture as the snapshot's own replay of the original's register writes, also at a
    /// vertical scroll of 240-255 (the earthquake magic). With the pixel check above, this ties the game's rendering to Mesen.
    /// </summary>
    [SkippableTheory]
    [InlineData(Fixtures.Frame1)]
    [InlineData(Fixtures.Level2)]
    [InlineData(Fixtures.QuakeNegative)]
    [InlineData(Fixtures.ContestBoard)]
    [InlineData(Fixtures.ContestMessage)]
    [InlineData(Fixtures.Story1)]
    [InlineData(Fixtures.Story2)]
    [InlineData(Fixtures.Story3)]
    public void Status_bands_match_the_original_split(string name)
    {
        var ppu = Load(name).ppu;
        var theirs = new byte[256 * 240];
        ppu.RenderIndexed(theirs);
        int split = ppu.Oam[0];
        ppu.SetBand(0, ppu.Lines[0]);
        StatusBands.Apply(ppu, ppu.Lines[0], split);
        var ours = new byte[256 * 240];
        ppu.RenderIndexed(ours);
        var bad = Enumerable.Range(0, 240)
            .Where(y => Enumerable.Range(0, 256).Any(x => ours[y * 256 + x] != theirs[y * 256 + x])).ToList();
        Assert.True(bad.Count == 0, $"split ${split:X2}: lines differ: " + string.Join(", ", bad));
    }
}

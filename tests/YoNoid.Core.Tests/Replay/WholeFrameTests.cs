using Xunit.Abstractions;
using YoNoid.Core.View;
using YoNoid.Render;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N4 step 4: the "whole-frame sprites" option. Objects are drawn whole at their true position in drawing order; with
/// the base pack that must equal the original's sprite list wherever the two can agree: no limit per line (the "no
/// flicker" option), nothing overlapping (the original interleaves overlapping objects' pieces), nothing at an edge
/// (the original hides pieces there). The other frames are counted and their differences reported.
/// </summary>
public class WholeFrameTests(ITestOutputHelper output)
{
    /// <summary>The true position agrees with the original's placing rules wherever the original shows a piece.</summary>
    [Fact]
    public void True_position_matches_the_original_placing_rules()
    {
        int shownX = 0, shownY = 0, cut = 0;
        for (int flags = 0; flags < 0x100; flags += 0x10)
            for (int obj = 0; obj < 256; obj++)
                for (int d = -48; d <= 48; d++)
                {
                    if (ClassicSpriteList.PlaceX(d, (byte)flags, obj, out byte px))
                    {
                        Assert.Equal(px, NativeRenderer.TrueX((byte)obj, (byte)flags) + d);
                        shownX++;
                    }
                    if (ClassicSpriteList.PlaceY(d, (byte)flags, obj, out int listY, out bool cutAtTop))
                    {
                        Assert.Equal((listY & 0xFF) + 1, NativeRenderer.TrueY((byte)obj, (byte)flags) + d);
                        shownY++;
                    }
                    else if (cutAtTop)
                    {
                        Assert.Equal(listY - 256 + 1, NativeRenderer.TrueY((byte)obj, (byte)flags) + d);
                        cut++;
                    }
                }
        output.WriteLine($"{shownX} shown X placements, {shownY} shown Y placements, {cut} cut at the top: all at the true position");
        Assert.True(shownX > 50_000 && shownY > 50_000 && cut > 1000);
    }

    [Trait("Category", "Rom")]
    [SkippableTheory]
    [InlineData("Mesen/captures/level1-full.csv", false)]
    [InlineData("Mesen/captures/level1-powerups.csv", false)]
    [InlineData("Mesen/captures/contest-level1.csv", false)]
    [InlineData("Mesen/captures/level8-hazards.csv", true)]
    [InlineData("Mesen/captures/level13.csv", true)]
    public void Whole_frames_equal_the_sprite_list_where_they_can(string file, bool fromMapScreen)
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var graphics = BasePack.Graphics(rom);
        var builder = new FrameViewBuilder { BackgroundBase = graphics };
        var view = new FrameView();
        var pieces = new NativeRenderer(graphics) { SpriteLimit = 64 };
        var whole = new NativeRenderer(graphics) { WholeFrameSprites = true };
        var a = new byte[256 * 240];
        var b = new byte[256 * 240];
        int exact = 0;
        var others = new SortedDictionary<string, (int Frames, int Differing, long Pixels)>(StringComparer.Ordinal);
        FlowReplay.Run(output, file, fromMapScreen, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            builder.Build(view, r.Flow, logic.Level.SpriteOrderHint, logic.Objects!.World.SecondSpriteSlot, r.Before.Ram(0x6D));
            pieces.Render(view, a);
            whole.Render(view, b);
            int differing = 0;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) differing++;
            string? cause = view.Effects.PictureOff ? null : Cause(view, graphics);
            if (cause == null)
            {
                Assert.True(differing == 0, $"{file}: frame {r.After.Number} ({view.Scene}, level {logic.Level.Level}): {differing} pixels differ although nothing overlaps or touches an edge");
                exact++;
                return;
            }
            var s = others.GetValueOrDefault(cause);
            others[cause] = (s.Frames + 1, s.Differing + (differing > 0 ? 1 : 0), s.Pixels + differing);
        });
        Assert.Empty(pieces.Sprites.Missing);
        Assert.Empty(whole.Sprites.Missing);
        output.WriteLine($"{file}: {exact} frames equal as required");
        foreach (var (cause, s) in others)
            output.WriteLine($"  {cause}: {s.Frames} frames, {s.Differing} of them differ (avg {(double)s.Pixels / s.Frames:F1} pixels)");
        Assert.True(exact > others.Values.Sum(s => s.Frames) / 10, "too few frames could be compared exactly");
    }

    /// <summary>
    /// Why the two drawings may differ on this frame, or null if they must not: "edge" (an object flagged off-screen,
    /// or a piece the original hides at an edge: left outside 0-247, top outside 1-232), else "overlap" (two pieces,
    /// the status bar marker included, overlap: the original interleaves the objects' pieces).
    /// </summary>
    private static string? Cause(FrameView view, PackGraphics graphics)
    {
        var rects = new List<(int X, int Y)>();
        var o = view.Order;
        if (o.MarkerY + 1 < 240) rects.Add((o.MarkerX, o.MarkerY + 1));
        bool overlap = false;
        foreach (var e in view.EntitySpan)
        {
            if ((e.Flags & 0xF0) != 0) return "edge";
            string? id = ClassicSpriteList.LayoutIdOf(view, e, graphics.LevelSpriteSet);
            var layout = id == null ? null : graphics.Layout(id);
            if (layout == null) return "no layout";
            foreach (var p in layout)
            {
                int x = e.X + p.Dx, y = e.Y + p.Dy;
                if (x is < 0 or >= 248 || y is < 1 or > 232) return "edge";
                foreach (var (rx, ry) in rects)
                    if (Math.Abs(rx - x) < 8 && Math.Abs(ry - y) < 16) overlap = true;
                rects.Add((x, y));
            }
        }
        return overlap ? "overlap" : null;
    }
}

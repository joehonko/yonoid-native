using Xunit.Abstractions;
using YoNoid.Core.Player;
using YoNoid.Core.View;
using YoNoid.Render;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>N23 (decision 0016): the wide picture looks ahead in level 7, stops at the level's edges and shows objects before the game creates them; the game is unchanged.</summary>
public class PictureShiftTests(ITestOutputHelper output)
{
    private const int M = NativeRenderer.MaxMargin;

    private static FrameView View(int camera, bool self = false, int level = 7, bool vertical = false, byte area = 0)
    {
        var v = new FrameView();
        v.Background.BandCount = 1;
        v.Background.Bands[0] = new BandView { LineCount = 240, Layer = LayerKind.Level };
        v.Level.Level = (byte)level;
        v.Mode = (byte)GameMode.Level;
        v.Camera = new CameraView
        {
            Page = (byte)(camera >> 8), FineX = (byte)camera, PageLimit = 7, SelfScrolling = self,
            VerticalScrolling = vertical, AreaPart = area,
        };
        return v;
    }

    private static int First(FrameView v, int margin = M)
    {
        var s = new PictureShift();
        s.Step(v, 2048, margin);
        return s.Value;
    }

    [Fact]
    public void Picture_stops_at_the_levels_edges()
    {
        Assert.Equal(64, First(View(0)));
        Assert.Equal(24, First(View(40)));
        Assert.Equal(0, First(View(64)));
        Assert.Equal(0, First(View(1728)));
        Assert.Equal(-64, First(View(1792)));
        Assert.Equal(20, First(View(0), margin: 20));
        Assert.Equal(0, First(View(0), margin: 0));
        Assert.Equal(0, First(View(1792, level: 9)));   // the climb follows
        Assert.Equal(0, First(View(0, level: 9, area: 1)));
        Assert.Equal(0, First(View(0, level: 13, vertical: true)));
        Assert.Equal(64, First(View(0, self: true)));   // nothing left of the level to show
    }

    [Fact]
    public void Self_scrolling_looks_ahead_and_stays_there()
    {
        Assert.Equal(64, First(View(800, self: true)));
        Assert.Equal(20, First(View(800, self: true), margin: 20));
        Assert.Equal(-64, First(View(1792, self: true)));   // the level's end still fills the picture
        var s = new PictureShift();
        s.Step(View(800, self: true), 2048, M);
        for (int i = 1; i <= 64; i++)
        {
            s.Step(View(800), 2048, M);   // the self-scrolling stopped: a pixel a step
            Assert.Equal(64 - i, s.Value);
        }
        s.Step(View(1200, self: true), 2048, M);
        Assert.Equal(64, s.Value);        // a new place (loaded state): at once
        var fading = View(1200);
        fading.Mode = 5;                  // the fade after a lost life: the flags are cleared, the picture stays
        s.Step(fading, 2048, M);
        Assert.Equal(64, s.Value);
    }

    /// <summary>
    /// Every object the original creates at the right edge was listed the step before (<see cref="FrameView.Ahead"/>) as
    /// the same kind at the same place (level 1 sways a pixel), so the drawn one turns into the real one unseen. The
    /// replay compares the game with the original on every frame, so listing changes nothing.
    /// </summary>
    [SkippableTheory]
    [Trait("Category", "Rom")]
    [InlineData("Mesen/captures/level1-full.csv", false)]
    [InlineData("Mesen/captures/level2-B.csv", true)]
    [InlineData("Mesen/captures/level3.csv", true)]
    [InlineData("Mesen/captures/level7.csv", true)]
    [InlineData("Mesen/captures/level9.csv", true)]
    public void Objects_are_listed_before_they_appear(string file, bool fromMapScreen)
    {
        var graphics = BasePack.Graphics(NesRom.Load(Fixtures.Require(Fixtures.RomPath)));
        var builder = new FrameViewBuilder { BackgroundBase = graphics, BackgroundMargin = BackgroundAdapter.RingReach };
        var view = new FrameView();
        var listed = new List<Objects.ObjectAhead>();   // nearest first; two columns can name the same list entry
        int lastCamera = -1, lastTick = -1, newest = -1, appeared = 0, unlisted = 0;
        FlowReplay.Run(output, file, fromMapScreen, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            builder.Build(view, r.Flow, logic.Level.SpriteOrderHint, logic.Objects!.World.SecondSpriteSlot, r.Before.Ram(0x6D));
            int camera = view.Camera.CameraX;
            bool follows = view.Tick == lastTick + 1 && camera > lastCamera && camera - lastCamera < 8 && view.Mode == (byte)GameMode.Level
                && view.SubMode == 7 && !view.Camera.VerticalScrolling && listed.Count > 0;
            foreach (var e in view.WaitingSpan)
            {
                int x = OffScreen.TrueX(e.X, e.Flags);
                if (e.Id <= newest || !follows || x < 256) continue;
                var o = logic.Player.Objects[e.Slot];
                var a = listed.FirstOrDefault(l => l.Entry == o.Entry && l.Kind == e.Kind);
                if (a == default)
                {
                    unlisted++;   // sent in by another object
                    continue;
                }
                appeared++;
                Assert.True(Math.Abs(a.X - (camera - lastCamera) - x) <= 2 && Math.Abs(a.Y - e.Y) <= 2,
                    $"frame {r.After.Number}: kind {e.Kind:X2} listed at {a.X - (camera - lastCamera)},{a.Y}, appeared at {x},{e.Y}");
            }
            foreach (var e in view.EntitySpan) newest = Math.Max(newest, e.Id);
            foreach (var e in view.WaitingSpan) newest = Math.Max(newest, e.Id);
            listed.Clear();
            listed.AddRange(view.Ahead);
            (lastCamera, lastTick) = (camera, view.Tick);
        });
        output.WriteLine($"{file}: {appeared} objects appeared where they were listed, {unlisted} others");
        Assert.True(appeared > 10 && unlisted <= appeared / 4);
    }
    /// <summary>
    /// On replays: the shifted picture is the unshifted one moved sideways (map, water and objects), the status bar stays,
    /// the picture never leaves the map where the rule fills it, and it scrolls without jumps.
    /// </summary>
    [SkippableTheory]
    [Trait("Category", "Rom")]
    [InlineData("Mesen/captures/level1-full.csv", false, true)]
    [InlineData("Mesen/captures/level7.csv", true, true)]
    [InlineData("Mesen/captures/level9.csv", true, true)]
    [InlineData("Mesen/captures/level1-deaths.csv", false, true)]
    [InlineData("Mesen/captures/level4.csv", true, true)]
    [InlineData("Mesen/captures/level13.csv", true, false)]
    public void Shifted_picture_is_the_wide_picture_moved(string file, bool fromMapScreen, bool shifts)
    {
        var graphics = BasePack.Graphics(NesRom.Load(Fixtures.Require(Fixtures.RomPath)));
        var builder = new FrameViewBuilder { BackgroundBase = graphics, BackgroundMargin = BackgroundAdapter.RingReach };
        var view = new FrameView();
        var plain = new NativeRenderer(graphics) { Margin = M, DrawAhead = true };
        var moved = new NativeRenderer(graphics) { Margin = M, AutoShift = true, DrawAhead = true };
        int w = plain.PictureWidth, frames = 0, shifted = 0, compared = 0, changes = 0, least = 0, most = 0;
        byte[] a = new byte[w * 240], b = new byte[w * 240];
        (int Edge, int Level, int Camera, bool Vertical, int Tick)? last = null;
        FlowReplay.Run(output, file, fromMapScreen, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            builder.Build(view, r.Flow, logic.Level.SpriteOrderHint, logic.Objects!.World.SecondSpriteSlot, r.Before.Ram(0x6D));
            moved.Observe(view);
            var bg = view.Background;
            if (view.Effects.PictureOff || bg.Bands[0].Layer != LayerKind.Level)
            {
                last = null;
                return;
            }
            frames++;
            int shift = moved.DrawnShift(view), camera = view.Camera.CameraX, edge = camera + shift, level = bg.Level;
            bool vertical = view.Camera.VerticalScrolling;
            if (last is { } l && l.Level == level && l.Tick == view.Tick - 1)
            {
                if (view.Mode != (byte)GameMode.Level)
                    Assert.True(edge - camera == l.Edge - l.Camera || Math.Abs(edge - l.Edge) <= 8, $"frame {r.After.Number}: the shift jumped in mode {view.Mode}.{view.SubMode}");
                else if (l.Vertical != vertical)
                {
                    changes++;
                    Assert.True(shift == 0 && l.Edge == l.Camera, $"frame {r.After.Number}: shift {l.Edge - l.Camera} to {shift} at an area change (level {level}, mode {view.Mode}.{view.SubMode}, camera {camera}, vertical {vertical}, palette {Convert.ToHexString(view.Effects.Palette)})");
                }
                else if (Math.Abs(camera - l.Camera) <= 7)
                    Assert.True(Math.Abs(edge - l.Edge) <= 8, $"frame {r.After.Number}: the picture jumped from {l.Edge} to {edge} (camera {camera})");
            }
            last = (edge, level, camera, vertical, view.Tick);
            (least, most) = (Math.Min(least, shift), Math.Max(most, shift));
            if (view.Mode == (byte)GameMode.Level && level != 13 && !vertical && view.Camera.AreaPart == 0)
            {
                Assert.True(edge >= M, $"frame {r.After.Number}: nothing left of the level shown (edge {edge})");
                if (level != 9) Assert.True(edge + 256 + M <= graphics.LevelWidth(level), $"frame {r.After.Number}: past the level's end (edge {edge})");
            }
            if (shift == 0) return;
            shifted++;
            if (shifted % 5 != 0) return;
            compared++;
            view.Order.MarkerY = 0xF4;   // the status bar's marker sprite stays with the bar
            plain.Render(view, a);
            moved.Render(view, b);
            int from = Math.Max(0, -shift), to = Math.Min(w, w - shift);
            foreach (var band in bg.BandSpan)
                if (band.Layer == LayerKind.Level)
                    for (int y = band.FirstLine; y < band.FirstLine + band.LineCount; y++)
                        for (int x = from; x < to; x++)
                            if (a[y * w + x + shift] != b[y * w + x]) Assert.Fail($"frame {r.After.Number}, line {y}, picture x {x}: not the same picture moved by {shift} ({a[y * w + x + shift]}, {b[y * w + x]}; split {view.Camera.SplitLine}, marker {view.Order.MarkerX},{view.Order.MarkerY}, band from {band.FirstLine} origin {band.OriginX},{band.OriginY})");
            (int entities, int waiting, int sequential) = (view.EntityCount, view.WaitingCount, view.Order.SequentialCount);
            (view.EntityCount, view.WaitingCount, view.Order.SequentialCount) = (0, 0, 0);
            view.Ahead.Clear();
            plain.Render(view, a);
            moved.Render(view, b);
            (view.EntityCount, view.WaitingCount, view.Order.SequentialCount) = (entities, waiting, sequential);
            foreach (var band in bg.BandSpan)
                if (band.Layer != LayerKind.Level && !band.RepeatsAcross)
                    Assert.True(a.AsSpan(band.FirstLine * w, band.LineCount * w).SequenceEqual(b.AsSpan(band.FirstLine * w, band.LineCount * w)), $"frame {r.After.Number}: the status bar moved");
        });
        output.WriteLine($"{file}: {frames} level frames, {shifted} shifted ({least} to {most}), {compared} compared, {changes} area changes");
        Assert.Equal(shifts, shifted > 0);
    }

    /// <summary>The game's nametable ring holds the level as far out as a shifted picture asks for: cells there differ from the map as rarely as in the 64 px beside the screen.</summary>
    [SkippableTheory]
    [Trait("Category", "Rom")]
    [InlineData("Mesen/captures/level1-full.csv", false)]
    [InlineData("Mesen/captures/level7.csv", true)]
    [InlineData("Mesen/captures/level2-B.csv", true)]
    public void Ring_holds_the_level_out_to_its_reach(string file, bool fromMapScreen)
    {
        var graphics = BasePack.Graphics(NesRom.Load(Fixtures.Require(Fixtures.RomPath)));
        var builder = new FrameViewBuilder { BackgroundBase = graphics, BackgroundMargin = BackgroundAdapter.RingReach };
        var view = new FrameView();
        int frames = 0;
        long near = 0, far = 0;
        FlowReplay.Run(output, file, fromMapScreen, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            builder.Build(view, r.Flow, logic.Level.SpriteOrderHint, logic.Objects!.World.SecondSpriteSlot, r.Before.Ram(0x6D));
            if (view.Effects.PictureOff) return;
            frames++;
            foreach (var c in view.Background.LevelChanges)
            {
                int x = c.X * 8 - view.Camera.CameraX;
                if (x < -M - 7 || x >= 256 + M) far++;
                else if (x < -7 || x >= 256) near++;
            }
        });
        output.WriteLine($"{file}: {frames} frames, changed cells per frame: {(double)near / frames:F3} within 64 px, {(double)far / frames:F3} beyond");
        Assert.True((double)far / frames < 0.5);
    }
}

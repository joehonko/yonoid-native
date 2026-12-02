using Xunit.Abstractions;
using YoNoid.Core.Ppu;
using YoNoid.Core.View;
using YoNoid.Render;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N5 step 4: the widescreen picture (decision 0003). With a 64 px margin, the middle 256 columns equal the normal
/// whole-frame picture on every replayed frame, except (a) the leftmost 8 columns of level lines where the original hides
/// the background (scroll seams; the wide picture draws the map there), and (b) pixels of the objects waiting beside the
/// screen, which only the wide picture draws (counted). Side areas of non-level lines are black; the shade leaves the
/// middle alone and darkens the outer columns. Level 1's water strip repeats its 256 columns into the sides.
/// </summary>
[Trait("Category", "Rom")]
public class WidePictureTests(ITestOutputHelper output)
{
    private const int M = NativeRenderer.MaxMargin;

    [SkippableTheory]
    [InlineData("Mesen/captures/level1-full.csv", false)]
    [InlineData("Mesen/captures/level2-B.csv", true)]
    [InlineData("Mesen/captures/level8-hazards.csv", true)]
    [InlineData("Mesen/captures/level13.csv", true)]
    public void Middle_of_the_wide_picture_is_the_whole_frame_picture(string file, bool fromMapScreen)
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var graphics = BasePack.Graphics(rom);
        var plainBuilder = new FrameViewBuilder { BackgroundBase = graphics };
        var wideBuilder = new FrameViewBuilder { BackgroundBase = graphics, BackgroundMargin = M };
        var plainView = new FrameView();
        var wideView = new FrameView();
        var normal = new NativeRenderer(graphics) { WholeFrameSprites = true };
        var wide = new NativeRenderer(graphics) { Margin = M };
        int w = wide.PictureWidth;
        Assert.Equal(256 + 2 * M, w);
        var c = new byte[256 * 240];
        var a = new byte[w * 240];
        var b = new byte[w * 240];
        var shaded = new int[w * 240];
        var flat = new int[w * 240];
        int frames = 0, waitingFrames = 0, statusLines = 0, waterLines = 0, waterCut = 0;
        long waitingPixels = 0;
        FlowReplay.Run(output, file, fromMapScreen, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            byte first = logic.Level.SpriteOrderHint, second = logic.Objects!.World.SecondSpriteSlot, rotation = r.Before.Ram(0x6D);
            plainBuilder.Build(plainView, r.Flow, first, second, rotation);
            wideBuilder.Build(wideView, r.Flow, first, second, rotation);
            if (plainView.Effects.PictureOff) return;
            frames++;
            normal.Render(plainView, c);
            wide.Render(wideView, a);
            int waiting = wideView.WaitingCount;
            wideView.WaitingCount = 0;
            wide.Render(wideView, b);
            wideView.WaitingCount = waiting;

            foreach (var band in wideView.Background.BandSpan)
                for (int y = band.FirstLine; y < band.FirstLine + band.LineCount; y++)
                {
                    bool level = band.Layer == LayerKind.Level;
                    int from = level && band.ClipLeftBackground ? 8 : 0;
                    for (int x = from; x < 256; x++)
                        if (b[y * w + M + x] != c[y * 256 + x]) Assert.Fail(
                            $"{file}: frame {r.After.Number}, line {y} ({band.Layer}), x {x}: wide {b[y * w + M + x]}, normal {c[y * 256 + x]}");
                    if (level) continue;
                    if (band.RepeatsAcross)
                    {
                        // Level 1's water: the sides repeat the strip's own 256 columns, and stop where the level map does
                        // (left of the level's start: the background colour, as the level itself; user look 2026-10-31).
                        waterLines++;
                        byte backdrop = (byte)(wideView.Effects.Palette[0] & 0x3F);
                        int camera = wideView.Camera.CameraX;
                        for (int p = 0; p < M; p++)
                        {
                            bool beforeStart = camera + p - M < 0;
                            if (beforeStart ? b[y * w + p] != backdrop : b[y * w + p] != b[y * w + p + 256]) Assert.Fail(
                                $"{file}: frame {r.After.Number}, line {y}: water strip wrong at left side column {p} (camera {camera})");
                            if (beforeStart) waterCut++;
                            if (b[y * w + w - 1 - p] != b[y * w + w - 1 - p - 256]) Assert.Fail(
                                $"{file}: frame {r.After.Number}, line {y}: water strip does not repeat at right side column {p}");
                        }
                        continue;
                    }
                    statusLines++;
                    for (int x = 0; x < M; x++)
                        if (b[y * w + x] != ClassicPicture.Black || b[y * w + w - 1 - x] != ClassicPicture.Black) Assert.Fail(
                            $"{file}: frame {r.After.Number}, line {y}: side of a {band.Layer} line not black");
                }
            if (waiting > 0)
            {
                waitingFrames++;
                for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) waitingPixels++;
            }
            if (frames % 50 == 0)
            {
                wide.SideShade = 0;
                wide.Render(wideView, flat);
                wide.SideShade = 0.5f;
                wide.Render(wideView, shaded);
                for (int y = 0; y < 240; y++)
                {
                    if (!flat.AsSpan(y * w + M, 256).SequenceEqual(shaded.AsSpan(y * w + M, 256))) Assert.Fail($"line {y}: shade changed the middle");
                    foreach (int x in new[] { 0, w - 1 })
                        if ((shaded[y * w + x] & 0xFF) > (flat[y * w + x] & 0xFF) * 0.51 + 1) Assert.Fail($"outer column {x} not darkened");
                }
            }
        });
        Assert.Empty(wide.Sprites.Missing);
        output.WriteLine($"{file}: {frames} frames, middle equal; waiting objects drawn on {waitingFrames} frames ({waitingPixels} pixels); {statusLines} non-level lines with black sides, {waterLines} water lines repeated ({waterCut} side pixels before the level start in the background colour)");
        Assert.True(frames > 1000);
    }

    /// <summary>
    /// N11 (user choice 2026-10-31): at level 9's area changes the side areas fade from the old part's picture over
    /// <see cref="NativeRenderer.SideFadeSteps"/> steps: the first picture of the new part still shows the old sides, and
    /// once the fade is over the sides are the new part's own (as a renderer that never saw the change draws them).
    /// </summary>
    [SkippableFact]
    public void Sides_fade_at_level_9_area_changes()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var graphics = BasePack.Graphics(rom);
        var builder = new FrameViewBuilder { BackgroundBase = graphics, BackgroundMargin = M };
        var view = new FrameView();
        var faded = new NativeRenderer(graphics) { Margin = M, SideShade = 0 };
        int w = faded.PictureWidth;
        int[] picture = new int[w * 240], before = new int[w * 240], fresh = new int[w * 240];
        int changes = 0, fading = 0, changeTick = int.MinValue / 2;
        bool? vertical = null;
        bool Side(int i) => i % w < M || i % w >= w - M;
        FlowReplay.Run(output, "Mesen/captures/level9.csv", fromMapScreen: true, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            builder.Build(view, r.Flow, logic.Level.SpriteOrderHint, logic.Objects!.World.SecondSpriteSlot, (byte)r.Before.Ram(0x6D));
            if (view.Effects.PictureOff || view.Level.Level != 9) return;
            picture.CopyTo(before, 0);
            faded.Render(view, picture);
            if (vertical is bool was && was != view.Camera.VerticalScrolling)
            {
                changes++;
                changeTick = view.Tick;
                for (int i = 0; i < picture.Length; i++)
                    if (Side(i)) Assert.True(picture[i] == before[i], $"tick {view.Tick}: the first picture after the change does not show the old sides");
            }
            vertical = view.Camera.VerticalScrolling;
            int age = view.Tick - changeTick;
            if (age is > 0 and < NativeRenderer.SideFadeSteps) fading++;
            if (age == NativeRenderer.SideFadeSteps)
            {
                new NativeRenderer(graphics) { Margin = M, SideShade = 0 }.Render(view, fresh);
                Assert.True(picture.AsSpan().SequenceEqual(fresh), $"tick {view.Tick}: the fade is not over");
            }
        });
        output.WriteLine($"level 9: {changes} area changes, {fading} pictures fading");
        Assert.True(changes >= 1);
    }
}

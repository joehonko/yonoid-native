using Xunit.Abstractions;
using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Core.View;
using YoNoid.Render;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N4's exit check: a test layer with HD frames and an added animation frame plays correctly and the hit boxes do not
/// change. The layer is made from the base pack with the art tools: every picture the player shows in level 1 at 4x,
/// with sub-pixel detail no 1x image has (one pixel of every 4x4 block made transparent), and an animation for the
/// player's most frequent picture that adds an extra full-colour frame (4 steps of the picture, 4 of the extra).
/// The capture is replayed twice (the replay itself checks the logic against the original on every frame): once
/// plain, once drawing whole frames at 4x with the layer. Checked: every object finds its pictures; the layer changes
/// the picture only where the player is; the extra frame shows exactly on its steps; the hit boxes of both runs are
/// identical, step for step.
/// </summary>
[Trait("Category", "Rom")]
public class ArtLayerExitTests(ITestOutputHelper output) : IDisposable
{
    private const string File = "Mesen/captures/level1-full.csv";
    private const int Scale = 4;
    private readonly string _layer = Path.Combine(Path.GetTempPath(), "yonoid-exit-layer-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_layer)) Directory.Delete(_layer, true);
    }

    private static void Replay(ITestOutputHelper output, PackGraphics baseGraphics, Action<FrameView> onView)
    {
        var builder = new FrameViewBuilder { BackgroundBase = baseGraphics };
        var view = new FrameView();
        FlowReplay.Run(output, File, false, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            builder.Build(view, r.Flow, logic.Level.SpriteOrderHint, logic.Objects!.World.SecondSpriteSlot, r.Before.Ram(0x6D));
            onView(view);
        });
    }

    [SkippableFact]
    public void Hd_layer_with_an_extra_frame_plays_and_hit_boxes_stay()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var baseGraphics = BasePack.Graphics(rom);
        var basePack = baseGraphics.Stack.Base;

        // Run 1, plain: the hit boxes of every step and the pictures the player shows.
        var plainBoxes = new List<HitBoxView[]>();
        var playerPictures = new Dictionary<string, int>(StringComparer.Ordinal);
        Replay(output, baseGraphics, view =>
        {
            plainBoxes.Add(view.HitBoxSpan.ToArray());
            foreach (var e in view.EntitySpan)
                if (e.Role == EntityRole.Player && ClassicSpriteList.LayoutIdOf(view, e, baseGraphics.LevelSpriteSet) is { } id)
                    playerPictures[id] = playerPictures.GetValueOrDefault(id) + 1;
        });
        string walk = playerPictures.MaxBy(p => p.Value).Key;
        output.WriteLine($"player pictures: {string.Join(", ", playerPictures.OrderByDescending(p => p.Value).Select(p => $"{p.Key} x{p.Value}"))}; animated: {walk}");

        // The layer: the art tools' 4x export of those pictures, given sub-pixel detail, plus the extra frame.
        ArtTools.ExportStarter(basePack, _layer, Scale, playerPictures.Keys.ToList(), [], "exit check");
        var exported = AssetPack.Load(_layer);
        foreach (var entry in exported.Frames.Frames.Values)
        {
            var image = exported.LoadImage(entry.File);
            var pixels = image.Indices!.ToArray();
            for (int y = 1; y < image.Height; y += Scale)
                for (int x = 1; x < image.Width; x += Scale) pixels[y * image.Width + x] = 0;
            PngCodec.Save(exported.PathOf(entry.File), PngImage.CreateIndexed(image.Width, image.Height, pixels, image.Palette!));
        }
        PngCodec.Save(Path.Combine(_layer, "frames", "noid.extra.png"), PngImage.CreateArgb(32, 64, Enumerable.Repeat(unchecked((int)0xFFFF00FF), 32 * 64).ToArray()));
        var frames = exported.Frames;
        frames.Frames["noid.extra"] = new FrameEntry { File = "frames/noid.extra.png", Width = 32, Height = 64, OriginX = 16, OriginY = 64, Scale = Scale };
        System.IO.File.WriteAllText(exported.PathOf(AssetPack.FramesFileName), System.Text.Json.JsonSerializer.Serialize(frames, PackJson.Options));
        var animations = new AnimationsFile();
        animations.Animations[walk] = new Animation { Frames = [new AnimationFrame { Image = walk, Ticks = 4 }, new AnimationFrame { Image = "noid.extra", Ticks = 4 }] };
        System.IO.File.WriteAllText(Path.Combine(_layer, AssetPack.AnimationsFileName), System.Text.Json.JsonSerializer.Serialize(animations, PackJson.Options));
        ArtTools.Seal(_layer);
        var layer = AssetPack.Load(_layer);
        Assert.Empty(PackValidator.Validate(layer, new PackStack(basePack)));
        var graphics = new PackGraphics(new PackStack(basePack, [layer]));
        Assert.Equal(Scale, graphics.ArtScale);

        // Run 2, whole frames at 4x with the layer, against the same without it.
        var withLayer = new NativeRenderer(graphics) { Scale = Scale, WholeFrameSprites = true };
        var without = new NativeRenderer(baseGraphics) { Scale = Scale, WholeFrameSprites = true };
        int w = withLayer.PictureWidth;
        var a = new int[w * withLayer.PictureHeight];
        var b = new int[a.Length];
        var system = graphics.SystemColors.ToHashSet();
        int step = 0, changedFrames = 0, extraShown = 0, extraJudged = 0;
        (int Picture, int Tick) since = (0xFF, 0);
        Replay(output, baseGraphics, view =>
        {
            Assert.True(plainBoxes[step].AsSpan().SequenceEqual(view.HitBoxSpan), $"step {step}: hit boxes differ from the plain run");
            step++;
            withLayer.Render(view, a);
            without.Render(view, b);
            // The player's picture timer, kept like the renderer's: on every step, also while the picture is off.
            var player = view.EntitySpan.ToArray().FirstOrDefault(e => e.Role == EntityRole.Player);
            bool hasPlayer = view.EntitySpan.ToArray().Any(e => e.Role == EntityRole.Player);
            if (hasPlayer && since.Picture != player.Picture) since = (player.Picture, view.Tick);
            if (view.Effects.PictureOff) return;

            // Where the player is (his pictures' layouts and the extra frame both lie within 32 x 48 game pixels of him).
            int px = hasPlayer ? NativeRenderer.TrueX(player.X, player.Flags) : -999, py = hasPlayer ? NativeRenderer.TrueY(player.Y, player.Flags) : -999;
            bool changed = false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == b[i]) continue;
                changed = true;
                int gx = i % w / Scale, gy = i / w / Scale;
                Assert.True(Math.Abs(gx - px) <= 24 && gy >= py - 48 && gy <= py + 16, $"step {step}: the layer changed game pixel ({gx},{gy}), far from the player at ({px},{py})");
            }
            if (changed) changedFrames++;

            // The extra frame: on the 4 steps after 4 steps of the animated picture.
            if (!hasPlayer) return;
            string? id = ClassicSpriteList.LayoutIdOf(view, player, graphics.LevelSpriteSet);
            bool expected = id == walk && (view.Tick - since.Tick) % 8 >= 4;
            if (px is < 16 or > 240 || py is < 60 or > 200 || player.BehindBackground) return;   // may be clipped or hidden
            bool shown = a.Any(c => !system.Contains(c));
            Assert.True(expected == shown, $"step {step}: extra frame {(expected ? "missing" : "shown wrongly")} ({id}, {view.Tick - since.Tick} steps on it; objects: {string.Join(" ", view.EntitySpan.ToArray().Select(e => $"#{e.Id}/s{e.Slot}:{e.Picture:x2}@{e.X},{e.Y}"))})");
            extraJudged++;
            if (shown) extraShown++;
        });
        Assert.Empty(withLayer.Sprites.Missing);
        Assert.Equal(plainBoxes.Count, step);
        output.WriteLine($"{step} steps: hit boxes identical; the layer changed {changedFrames} pictures, only around the player; extra frame shown on {extraShown} of {extraJudged} judged steps");
        Assert.True(changedFrames > 1000 && extraShown > 100 && extraJudged > extraShown);
    }
}

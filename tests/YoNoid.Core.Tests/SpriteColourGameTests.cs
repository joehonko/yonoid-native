using Xunit.Abstractions;
using YoNoid.Assets.Pack;
using YoNoid.Converter.Colours;
using YoNoid.Core.Game;
using YoNoid.Core.Tests.Content;
using YoNoid.Core.Tests.Replay;
using YoNoid.Core.Tests.State;
using YoNoid.Core.View;
using YoNoid.Render;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>
/// N8 step 7d, N9: the sprite colours change the picture only. A walk of each of the 14 levels drawn every step with the
/// colour layer (whole frames, as the option draws; Natural and Shaded in turn) runs exactly like the same walk never
/// drawn: the same hit boxes, objects and sprite list every step. The coloured picture finds every object's picture and
/// shows colours the original palette has not; the pizza contest too.
/// </summary>
[Trait("Category", "Rom")]
public class SpriteColourGameTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "yonoid-colour-game-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [SkippableTheory]
    [InlineData(1, "natural")] [InlineData(2, "shaded")] [InlineData(3, "natural")] [InlineData(4, "shaded")] [InlineData(5, "natural")]
    [InlineData(6, "shaded")] [InlineData(7, "natural")] [InlineData(8, "shaded")] [InlineData(9, "natural")] [InlineData(10, "shaded")]
    [InlineData(11, "natural")] [InlineData(12, "shaded")] [InlineData(13, "natural")] [InlineData(14, "shaded")]
    public void Hit_boxes_and_logic_stay_with_the_sprite_colours(int level, string look)
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var baseGraphics = BasePack.Graphics(rom);
        ColourLayer.Write(baseGraphics.Stack.Base, _dir);
        var layer = AssetPack.Load(Path.Combine(_dir, look));
        Assert.Empty(PackValidator.Validate(layer, new PackStack(baseGraphics.Stack.Base)));
        var graphics = new PackGraphics(new PackStack(baseGraphics.Stack.Base, [layer]));
        var renderer = new NativeRenderer(graphics) { WholeFrameSprites = true };
        var system = graphics.SystemColors.ToHashSet();

        var drawn = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), level) { };
        var plain = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), level);
        drawn.ViewBuilder.BackgroundBase = graphics;
        plain.ViewBuilder.BackgroundBase = baseGraphics;
        var rgb = new int[renderer.PictureWidth * renderer.PictureHeight];
        int coloured = 0, pictures = 0;
        for (int f = 0; f < 2400; f++)
        {
            var held = StateCopyTests.Walk(drawn, f);
            Assert.Equal(held, StateCopyTests.Walk(plain, f));
            Assert.Equal(drawn.Step(held), plain.Step(held));
            Assert.Equal(drawn.ViewBuilt, plain.ViewBuilt);
            Assert.True(drawn.Ppu.Oam.AsSpan().SequenceEqual(plain.Ppu.Oam), $"frame {f}: sprite list differs");
            if (!drawn.ViewBuilt) continue;
            Assert.True(drawn.View.HitBoxSpan.SequenceEqual(plain.View.HitBoxSpan), $"frame {f}: hit boxes differ");
            Assert.True(drawn.View.EntitySpan.SequenceEqual(plain.View.EntitySpan), $"frame {f}: objects differ");
            if (drawn.View.Effects.PictureOff) continue;
            renderer.Render(drawn.View, rgb);
            pictures++;
            if (rgb.Any(c => !system.Contains(c & 0xFFFFFF))) coloured++;
        }
        Assert.Null(drawn.Frozen);
        Assert.Empty(renderer.Sprites.Missing);
        output.WriteLine($"level {level} ({look}): {pictures} pictures drawn, {coloured} with new colours; hit boxes, objects and sprite list identical every step");
        Assert.True(coloured > pictures / 2, $"only {coloured} of {pictures} pictures show the new colours");
    }

    /// <summary>
    /// N17: Noid with his feet below the status bar's split (falling into a pit) is drawn with the layer's picture of the
    /// play area's banks, not the status bar's: the rows of him still above the split show the same coloured pixels as
    /// when he stands fully in the play area.
    /// </summary>
    [SkippableTheory]
    [InlineData(2)] [InlineData(8)] [InlineData(14)]
    public void Noid_below_the_split_keeps_his_layer_picture(int level)
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var baseGraphics = BasePack.Graphics(rom);
        ColourLayer.Write(baseGraphics.Stack.Base, _dir);
        var graphics = new PackGraphics(new PackStack(baseGraphics.Stack.Base, [AssetPack.Load(Path.Combine(_dir, "natural"))]));
        var renderer = new NativeRenderer(graphics) { WholeFrameSprites = true };
        var system = graphics.SystemColors.ToHashSet();
        var run = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), level);
        run.ViewBuilder.BackgroundBase = graphics;

        var view = run.View;
        int f = 0;
        for (; f < 2400; f++)
        {
            run.Step(StateCopyTests.Walk(run, f));
            if (f > 300 && run.ViewBuilt && !view.Effects.PictureOff && view.Camera.SplitOn
                && view.EntitySpan.ToArray().Any(e => e.Role == EntityRole.Player && e.Picture < 0x100 && (e.Flags & 0xF4) == 0 && e.X is > 40 and < 216)) break;
        }
        Assert.True(f < 2400, "no frame with Noid in the play area and the split on");
        var noid = view.EntitySpan.ToArray().First(e => e.Role == EntityRole.Player && e.Picture < 0x100 && (e.Flags & 0xF4) == 0);
        view.Entities[0] = noid with { Priority = 0 };
        view.EntityCount = 1;
        int split = YoNoid.Core.Ppu.StatusBands.FirstFixedLine(view.Camera.SplitLine);
        Assert.True(split < 240, $"split line {view.Camera.SplitLine:x2} not modelled");

        int w = renderer.PictureWidth;
        var rgb = new int[w * renderer.PictureHeight];
        // The coloured (layer-only) pixels of Noid's rows above the split, relative to his origin.
        HashSet<(int, int, int)> Coloured(int y)
        {
            view.Entities[0].Y = (byte)y;
            renderer.Render(view, rgb);
            var set = new HashSet<(int, int, int)>();
            for (int py = Math.Max(0, y - 48); py < split; py++)
                for (int px = Math.Max(0, noid.X - 32); px < Math.Min(w, noid.X + 32); px++)
                {
                    int c = rgb[py * w + px] & 0xFFFFFF;
                    if (!system.Contains(c)) set.Add((px - noid.X, py - y, c));
                }
            return set;
        }
        var above = Coloured(split - 60);
        var below = Coloured(split + 6);
        output.WriteLine($"level {level}: picture {noid.Picture:x2}, split {view.Camera.SplitLine:x2} (line {split}); {above.Count} coloured pixels above, {below.Count} with the feet below");
        Assert.NotEmpty(above);
        Assert.NotEmpty(below);
        Assert.Subset(above, below);
    }

    /// <summary>
    /// N9 step 7: the pizza contest (replayed from a capture through the game flow) drawn with the colour layer finds every
    /// picture, and Noid's eating poses (ls10.90-9f) show the contest table's colours.
    /// </summary>
    [SkippableFact]
    public void The_pizza_contest_draws_with_the_sprite_colours()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var baseGraphics = BasePack.Graphics(rom);
        ColourLayer.Write(baseGraphics.Stack.Base, _dir);
        var graphics = new PackGraphics(new PackStack(baseGraphics.Stack.Base, [AssetPack.Load(Path.Combine(_dir, "natural"))]));
        var renderer = new NativeRenderer(graphics) { WholeFrameSprites = true };
        var builder = new FrameViewBuilder { BackgroundBase = graphics };
        var view = new FrameView();
        var rgb = new int[renderer.PictureWidth * renderer.PictureHeight];
        const int Suit = unchecked((int)0xFFE4282C) & 0xFFFFFF;
        int contest = 0, suit = 0;
        FlowReplay.Run(output, "Mesen/captures/contest-level1.csv", false, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            builder.Build(view, r.Flow, logic.Level.SpriteOrderHint, logic.Objects!.World.SecondSpriteSlot, r.Before.Ram(0x6D));
            if (view.Effects.PictureOff) return;
            renderer.Render(view, rgb);
            bool noid = false;
            for (int i = 0; i < view.EntityCount; i++)
                noid |= view.Order.LevelSetOverride == 0x10 && view.Entities[i].Picture is >= 0x90 and <= 0x9F;
            if (!noid) return;
            contest++;
            if (rgb.Any(c => (c & 0xFFFFFF) == Suit)) suit++;
        });
        Assert.Empty(renderer.Sprites.Missing);
        output.WriteLine($"contest: {contest} pictures with Noid's eating poses, {suit} show his suit colour");
        Assert.True(contest > 100 && suit > contest * 9 / 10, $"{suit} of {contest} contest pictures show Noid's suit colour");
    }
}

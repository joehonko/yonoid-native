using Xunit.Abstractions;
using YoNoid.Core.Ppu;
using YoNoid.Core.View;
using YoNoid.Render;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N18 (decision 0014): space above the level. The original's 240 lines stay the whole-frame picture; the 32 lines above
/// show Noid where the original cuts him off or does not draw him at all.
/// </summary>
[Trait("Category", "Rom")]
public class SpaceAboveTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/level1-full.csv", false)]
    [InlineData("Mesen/captures/level7.csv", true)]
    [InlineData("Mesen/captures/level8-hazards.csv", true)]
    [InlineData("Mesen/captures/level13.csv", true)]
    public void The_lines_below_stay_and_the_space_shows_noid(string file, bool fromMapScreen)
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var graphics = BasePack.Graphics(rom);
        var builder = new FrameViewBuilder { BackgroundBase = graphics };
        var view = new FrameView();
        var plain = new NativeRenderer(graphics) { WholeFrameSprites = true };
        var above = new NativeRenderer(graphics) { TopMargin = NativeRenderer.SpaceAbove };
        Assert.Equal((256, 272), (above.PictureWidth, above.PictureHeight));
        var a = new byte[256 * 240];
        var b = new byte[256 * 272];
        int equal = 0, shifted = 0, notDrawn = 0, shown = 0, black = 0, fadeIns = 0;
        FlowReplay.Run(output, file, fromMapScreen, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            builder.Build(view, r.Flow, logic.Level.SpriteOrderHint, logic.Objects!.World.SecondSpriteSlot, r.Before.Ram(0x6D));
            plain.Render(view, a);
            above.Render(view, b);
            if (view.Effects.PictureOff) return;
            if (view.Level.Level == 8 && view.Mode == 2 && view.SubMode == 4 && logic.Player.Objects[0].Y < 16)
            {
                // Nothing of him in the sky: each line of the space above is the same colour all along, as the sky is.
                Assert.True(b.AsSpan(0, 256 * 40).IndexOfAnyExcept(b[255]) < 0, $"{file}: frame {r.After.Number}: something is drawn at the top while level 8 fades in");
                fadeIns++;
            }
            bool level = view.Background.Bands[0].Layer == LayerKind.Level;
            var space = b.AsSpan(0, 256 * 32);
            if (!level)
            {
                Assert.True(space.IndexOfAnyExcept(ClassicPicture.Black) < 0, $"{file}: frame {r.After.Number}: the space above a {view.Scene} screen is not black");
                black++;
            }
            // Above the map (an earthquake) the original's junk lines are replaced on purpose; an object above the screen may reach into it.
            if (level && view.Background.Bands[0].OriginY < 0) { shifted++; return; }
            var noid = logic.Player.Objects[0];
            // A level fading in keeps Noid hidden at the top (levels 8 and 14 have no tiles for that picture yet).
            bool starting = level && view.Mode == 2 && view.SubMode < 7 && noid.Y < 48;
            if (view.AboveCount == 0 && !starting)
            {
                Assert.True(b.AsSpan(256 * 32).SequenceEqual(a), $"{file}: frame {r.After.Number} ({view.Scene}): the original's lines changed");
                equal++;
            }
            if (noid.ClassicFlags != 0x81 || !level || !view.Background.Bands[0].SpritesOn) return;
            notDrawn++;
            Assert.Contains(view.AboveSpan.ToArray(), e => e.Slot == 0);
            if (noid.Y < 0xE8) return;
            // His picture is there: the same frame without him looks different.
            int count = view.AboveCount;
            view.AboveCount = 0;
            var without = new byte[b.Length];
            above.Render(view, without);
            view.AboveCount = count;
            Assert.False(without.AsSpan(0, 256 * 32).SequenceEqual(space), $"{file}: frame {r.After.Number}: Noid is not in the space above");
            shown++;
        });
        output.WriteLine($"{file}: {equal} frames equal below the space, {shifted} with the camera above the map, {black} other screens; Noid above the screen in {notDrawn}, drawn and checked in {shown}");
        Assert.True(equal > 500);
        if (file.Contains("level8")) Assert.True(fadeIns > 10, "level 8 fades in with Noid at the top");
        if (file.Contains("level7")) Assert.True(shown > 100, "level 7 has Noid above the screen for a long time");
    }
}

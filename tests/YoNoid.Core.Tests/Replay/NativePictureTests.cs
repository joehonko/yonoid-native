using YoNoid.Core.Tests.Content;
using Xunit.Abstractions;
using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Converter;
using YoNoid.Core.Ppu;
using YoNoid.Core.Sprites;
using YoNoid.Core.View;
using YoNoid.Render;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;
/// <summary>
/// N3's exit check: on every replayed frame of every full-RAM capture, the native renderer (frame view + base pack, no
/// ROM, no picture hardware model) draws exactly the classic picture, with the options off and with each picture option
/// on (no flicker, sprites cut at the top). The first difference fails the test and is saved as a PNG for debugging.
/// The captures are split over several classes so xUnit runs them in parallel.
/// </summary>
[Trait("Category", "Rom")]
public abstract class NativePictureTests(ITestOutputHelper output)
{
    private sealed record Config(string Name, int Limit, bool Cut);

    private static readonly Config[] Configs = [new("classic", NesPpu.MaxSpritesPerLine, false), new("no flicker", NesPpu.SpriteCount, false), new("cut sprites", NesPpu.MaxSpritesPerLine, true)];

    protected void Check(string file, bool fromMapScreen)
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var graphics = BasePack.Graphics(rom);
        var builder = new FrameViewBuilder { BackgroundBase = graphics };
        var view = new FrameView();
        var spriteBuilder = new SpriteListBuilder(TestContent.ClassicFor(rom).SpriteLayouts);
        var topCut = new SpriteOverride[NesPpu.SpriteCount];
        var renderers = Configs.Select(c => new NativeRenderer(graphics) { SpriteLimit = c.Limit, DrawCutSprites = c.Cut }).ToArray();
        var classic = new byte[NesPpu.Width * NesPpu.Height];
        var ours = new byte[NesPpu.Width * NesPpu.Height];
        var stats = new SortedDictionary<string, (int Frames, long Changes, int Max)>();
        int frames = 0;
        string? failure = null;

        FlowReplay.Run(output, file, fromMapScreen, minFrames: file.Contains("level15") ? 3000 : 0, onFrame: r =>
        {
            if (failure != null) return;
            var flow = r.Flow;
            var logic = flow.Logic;
            var ppu = flow.Ppu;
            // The sprite list after the logic, as the game window builds it; the rotation is the original's before this frame.
            byte rotation = r.Before.Ram(0x6D);
            var state = new SpriteState { FirstSlot = logic.Level.SpriteOrderHint, SecondSlot = logic.Objects!.World.SecondSpriteSlot, Rotation = rotation, LevelSetOverride = flow.Flow.SpriteSet };
            if (!r.Busy) spriteBuilder.Build(logic.Player.Objects, state, logic.Level.Level, ppu.Oam, topCut);
            builder.Build(view, flow, state.FirstSlot, state.SecondSlot, rotation);

            for (int c = 0; c < Configs.Length; c++)
            {
                ppu.SpriteLimit = Configs[c].Limit;
                ppu.TopCut = Configs[c].Cut ? topCut : null;
                ClassicPicture.RenderIndexed(flow, r.Busy, classic);
                renderers[c].Render(view, ours);
                int at = Mismatch(classic, ours);
                if (at < 0) continue;
                string where = $"frame {r.After.Number} ({Configs[c].Name}, {view.Scene}, level {logic.Level.Level}, screen {flow.Screen}, mode {logic.Level.Mode}.{logic.Level.SubMode})";
                string png = SaveDiff(file, r.After.Number, classic, ours, graphics.SystemColors);
                failure = $"{where}: pixel ({at % 256},{at / 256}) is {ours[at]:X2} native, {classic[at]:X2} classic ({ours.Where((v, i) => v != classic[i]).Count()} pixels differ); "
                    + $"missing layouts: [{string.Join(", ", renderers[c].Sprites.Missing)}]; picture saved to {png}";
                return;
            }
            ppu.SpriteLimit = NesPpu.MaxSpritesPerLine;
            ppu.TopCut = null;
            frames++;
            int changes = view.Background.LevelChanges.Count + view.Background.ScreenChanges.Count;
            string key = $"{view.Scene} level {logic.Level.Level} screen {flow.Screen}";
            var s = stats.GetValueOrDefault(key);
            stats[key] = (s.Frames + 1, s.Changes + changes, Math.Max(s.Max, changes));
        });

        foreach (var (key, s) in stats)
            output.WriteLine($"  {key}: {s.Frames} frames, changed background cells avg {(double)s.Changes / s.Frames:F1} max {s.Max}");
        output.WriteLine($"{file}: {frames} frames, {frames * Configs.Length} pictures compared");
        Assert.True(failure == null, failure);
    }

    private static int Mismatch(byte[] a, byte[] b)
    {
        int i = a.AsSpan().CommonPrefixLength(b);
        return i == a.Length ? -1 : i;
    }

    /// <summary>Classic | native | differences (white), side by side, in the temp folder.</summary>
    private static string SaveDiff(string capture, int frame, byte[] classic, byte[] ours, int[] colors)
    {
        const int W = NesPpu.Width, H = NesPpu.Height;
        var argb = new int[W * 3 * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x, o = y * W * 3 + x;
                argb[o] = unchecked((int)0xFF000000) | colors[classic[i]];
                argb[o + W] = unchecked((int)0xFF000000) | colors[ours[i]];
                argb[o + 2 * W] = classic[i] == ours[i] ? unchecked((int)0xFF000000) : -1;
            }
        string path = Path.Combine(Path.GetTempPath(), $"yonoid-native-diff-{Path.GetFileNameWithoutExtension(capture)}-{frame}.png");
        PngCodec.Save(path, PngImage.CreateArgb(W * 3, H, argb));
        return path;
    }
}


[Trait("Category", "Rom")]
public class NativePictureLevel1Tests(ITestOutputHelper output) : NativePictureTests(output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/player-run1.csv", false)]
    [InlineData("Mesen/captures/level1-full.csv", false)]
    [InlineData("Mesen/captures/level1-powerups.csv", false)]
    [InlineData("Mesen/captures/level1-deaths.csv", false)]
    [InlineData("Mesen/captures/level2-start.csv", true)]
    public void Native_picture_equals_the_classic_picture(string file, bool fromMapScreen) => Check(file, fromMapScreen);
}

[Trait("Category", "Rom")]
public class NativePictureScreenTests(ITestOutputHelper output) : NativePictureTests(output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/title-idle.csv", false)]
    [InlineData("Mesen/captures/contest-level1.csv", false)]
    [InlineData("Mesen/captures/contest-lose-points-14.csv", false)]
    [InlineData("Mesen/captures/contest-win-points-14.csv", false)]
    [InlineData("Mesen/captures/level15.csv", true)]
    public void Native_picture_equals_the_classic_picture(string file, bool fromMapScreen) => Check(file, fromMapScreen);
}

[Trait("Category", "Rom")]
public class NativePictureLevels2To5Tests(ITestOutputHelper output) : NativePictureTests(output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/level2-A.csv", true)]
    [InlineData("Mesen/captures/level2-B.csv", true)]
    [InlineData("Mesen/captures/level2-minigame.csv", true)]
    [InlineData("Mesen/captures/level2-minigame-lost.csv", true)]
    [InlineData("Mesen/captures/level6-minigame.csv", true)]
    [InlineData("Mesen/captures/level7-minigame.csv", true)]
    [InlineData("Mesen/captures/level9-minigame.csv", true)]
    [InlineData("Mesen/captures/level3.csv", true)]
    [InlineData("Mesen/captures/level4.csv", true)]
    [InlineData("Mesen/captures/level5.csv", true)]
    public void Native_picture_equals_the_classic_picture(string file, bool fromMapScreen) => Check(file, fromMapScreen);
}

[Trait("Category", "Rom")]
public class NativePictureLevels6To9Tests(ITestOutputHelper output) : NativePictureTests(output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/level6.csv", true)]
    [InlineData("Mesen/captures/level7.csv", true)]
    [InlineData("Mesen/captures/level8.csv", true)]
    [InlineData("Mesen/captures/level8-hazards.csv", true)]
    [InlineData("Mesen/captures/level9.csv", true)]
    public void Native_picture_equals_the_classic_picture(string file, bool fromMapScreen) => Check(file, fromMapScreen);
}

[Trait("Category", "Rom")]
public class NativePictureLevels10To14Tests(ITestOutputHelper output) : NativePictureTests(output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/level10.csv", true)]
    [InlineData("Mesen/captures/level11.csv", true)]
    [InlineData("Mesen/captures/level12.csv", true)]
    [InlineData("Mesen/captures/level13.csv", true)]
    [InlineData("Mesen/captures/level14.csv", true)]
    public void Native_picture_equals_the_classic_picture(string file, bool fromMapScreen) => Check(file, fromMapScreen);
}

/// <summary>
/// The base pack converted once per test run into a temp folder and loaded back through the pack loader; every caller
/// gets its own copy, since the caches of <see cref="PackGraphics"/> are not made for test classes running in parallel (N18).
/// </summary>
public static class BasePack
{
    private static string? _directory;
    private static readonly object Lock = new();

    public static PackGraphics Graphics(NesRom rom)
    {
        lock (Lock)
        {
            if (_directory != null) return new PackGraphics(AssetPack.Load(_directory));
            // Runs that were stopped early leave their copy behind; clear those (a folder still in use by another run stays).
            foreach (string old in Directory.GetDirectories(Path.GetTempPath(), "yonoid-native-pack-*"))
                try { Directory.Delete(old, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            string dir = Path.Combine(Path.GetTempPath(), "yonoid-native-pack-" + Environment.ProcessId);
            BasePackConverter.Run(rom, new NesPalette(), dir);
            AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(dir, true); } catch (IOException) { } };
            _directory = dir;
            return new PackGraphics(AssetPack.Load(dir));
        }
    }
}

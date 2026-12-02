using Xunit.Abstractions;
using YoNoid.Assets.Pack;
using YoNoid.Converter;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>N2 step 7: the exported screen backgrounds.</summary>
[Trait("Category", "Rom")]
public class ScreenPackTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "yonoid-screens-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private (NesRom Rom, AssetPack Pack) Build()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var builder = new PackBuilder("test", null);
        PaletteExporter.Export(rom, new NesPalette(), builder);
        ScreenExporter.Export(rom, new NesPalette(), builder);
        builder.Write(_dir);
        return (rom, AssetPack.Load(_dir));
    }

    [SkippableFact]
    public void Screens_validate_and_the_skipped_ones_are_explained()
    {
        var (_, pack) = Build();
        Assert.DoesNotContain(PackValidator.Validate(pack), p => p.Severity == ProblemSeverity.Error);
        // The non-level screens, then the screens of levels 1-14 (7-20), and screen 2 as the minigame's four variants (31-34, N10b).
        Assert.Equal([0, 1, 3, 4, 5, 6, .. Enumerable.Range(7, 14), 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34], pack.ScreenNumbers);
        Assert.Equal(["screen of level 15"], pack.Manifest.Skipped.Where(s => s.What.StartsWith("screen")).Select(s => s.What));
        foreach (int n in pack.ScreenNumbers)
        {
            var file = pack.LoadScreenFile(n);
            Assert.Equal(2048, Convert.FromBase64String(file.Nametables).Length);
            Assert.True(file.PaletteNumber < pack.Palettes.Screens.Count);
        }
    }

    /// <summary>N3 step 3: every exported screen holds exactly the nametables the game's own set-up leaves (the base of the native screen layer).</summary>
    [SkippableFact]
    public void Screen_nametables_equal_the_games_own_set_up()
    {
        var (rom, pack) = Build();
        var bases = new RomBackgroundBase(rom);
        foreach (int n in pack.ScreenNumbers)
            Assert.True(bases.SetUp(n)!.AsSpan().SequenceEqual(Convert.FromBase64String(pack.LoadScreenFile(n).Nametables)), $"screen {n} differs");
        output.WriteLine("screens: " + string.Join(", ", pack.ScreenNumbers.Select(n => $"{n} {pack.LoadScreenFile(n).Name}")));
    }

    /// <summary>
    /// Mesen's real screenshots show the same screens with sprites and typed text on top. The background alone must
    /// already agree on most of the picture, which checks the palette, the CHR banks and the nametable together.
    /// (The contest board is not compared: its cards are drawn by the contest code after the set-up.)
    /// </summary>
    [SkippableTheory]
    [InlineData(22, Fixtures.Story1)]
    [InlineData(23, Fixtures.Story2)]
    [InlineData(24, Fixtures.Story3)]
    public void Background_agrees_with_the_mesen_screenshot(int screen, string snapshot)
    {
        var (_, pack) = Build();
        var mesen = Fixtures.ReadPng(Fixtures.Require(snapshot + ".png"), out int w, out int h);
        var ours = pack.LoadImage(pack.LoadScreenFile(screen).Image);
        Assert.Equal((256, 240), (ours.Width, ours.Height));
        Assert.Equal((256, 240), (w, h));
        int equal = 0;
        for (int i = 0; i < w * h; i++) if ((ours.Argb![i] & 0xFFFFFF) == mesen[i]) equal++;
        double ratio = equal / (double)(w * h);
        output.WriteLine($"screen {screen} vs {snapshot}: {ratio:P1} of the pixels equal");
        Assert.True(ratio > 0.80, $"only {ratio:P1} of the pixels equal");
    }
}

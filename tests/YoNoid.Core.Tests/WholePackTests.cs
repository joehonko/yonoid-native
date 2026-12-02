using Xunit.Abstractions;
using YoNoid.Assets.Pack;
using YoNoid.Converter;
using YoNoid.Core.Tests.Replay;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>N2's exit check on the real pack: converted from the ROM, loaded back by the pack loader, valid, deterministic, and covering every sprite the captures show.</summary>
[Trait("Category", "Rom")]
public class WholePackTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "yonoid-whole-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        foreach (string d in new[] { _dir, _dir + "-2" }) if (Directory.Exists(d)) Directory.Delete(d, true);
    }

    [SkippableFact]
    public void Converted_pack_is_valid_deterministic_and_covers_every_captured_sprite()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var first = BasePackConverter.Run(rom, new NesPalette(), _dir);
        var pack = AssetPack.Load(_dir);

        // Valid, with nothing unlisted or changed.
        Assert.Empty(PackValidator.Validate(pack));
        Assert.Equal(rom.FileCrc32.ToString("X8"), pack.Manifest.SourceRomCrc32);

        // Deterministic: a second conversion gives the same files.
        var second = BasePackConverter.Run(rom, new NesPalette(), _dir + "-2");
        Assert.Equal(first.Files, second.Files);

        // Exit check: every sprite (picture, set, CHR banks) the captures ever draw has an image in the pack.
        var bank0 = new PrgView(rom, 0);
        var keys = pack.Frames.Frames.Keys.ToHashSet();
        var missing = CapturedPictures.WithBanks(bank0)
            .Where(u => !keys.Contains(new FrameKey(u.Key.Use.Fixed, u.Key.Use.Set, u.Key.Use.Picture, u.Key.SpriteBank, u.Key.BackgroundBank).ToString()))
            .Select(u => u.Value).ToList();
        Assert.True(missing.Count == 0, $"{missing.Count} captured sprites have no image, first: {missing.FirstOrDefault()}");

        // And every level the game has is there with its map.
        Assert.Equal(Enumerable.Range(1, 14), pack.LevelNumbers);
        output.WriteLine($"pack: {pack.Manifest.Files.Count} files; " + string.Join(", ", pack.Manifest.Counts.Select(c => $"{c.Key} {c.Value}")));
        foreach (int level in pack.LevelNumbers)
        {
            var file = pack.LoadLevelFile(level);
            Assert.Equal(new ScreenDescriptors(new ObjectTables(rom)).ScreenOfLevel(level), file.Screen);
            Assert.Equal(new SpriteLayouts(bank0).SetOf(level, 0), file.SpriteSet);
        }
    }
}

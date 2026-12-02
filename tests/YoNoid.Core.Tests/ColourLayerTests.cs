using Xunit.Abstractions;
using YoNoid.Assets.Pack;
using YoNoid.Converter;
using YoNoid.Converter.Colours;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>N8 step 7: the sprite colour layers made from the real base pack validate, cover every frame key of every coloured picture, leave no shade without a rule, and come out the same twice.</summary>
[Trait("Category", "Rom")]
public class ColourLayerTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "yonoid-colours-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [SkippableFact]
    public void Colour_layers_validate_and_cover_every_coloured_frame()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        string baseDir = Path.Combine(_dir, "base");
        BasePackConverter.Run(rom, new NesPalette(), baseDir);
        var basePack = AssetPack.Load(baseDir);

        var report = ColourLayer.Write(basePack, Path.Combine(_dir, "colours"));
        output.WriteLine($"{report.Pictures} pictures, {report.Keys} frame keys, {report.Images} images");
        Assert.All(report.Uncovered, u => Assert.True(u.Value == 0, $"{u.Key}: {u.Value} pixels without a rule"));
        var spriteBank = ColourTables.SpriteBanks(basePack);
        Assert.All(ColourTables.All, t => Assert.Contains(basePack.Frames.Frames.Keys, k => FrameKey.TryParse(k, out var key) && ColourTables.For(key, spriteBank) == t));

        var coloured = basePack.Frames.Frames.Where(f => FrameKey.TryParse(f.Key, out var k) && ColourTables.For(k, spriteBank) != null).ToList();
        Assert.Equal(report.Keys, coloured.Count);
        var first = new Dictionary<string, string>();
        foreach (string look in ColourLayer.Looks)
        {
            var layer = AssetPack.Load(Path.Combine(_dir, "colours", look));
            Assert.True(layer.Manifest.IsLayer);
            Assert.Empty(PackValidator.Validate(layer, new PackStack(basePack)));
            foreach (var (key, entry) in coloured)
            {
                var e = layer.Frames.Frames[key];
                Assert.Equal((entry.Width, entry.Height, entry.OriginX, entry.OriginY), (e.Width, e.Height, e.OriginX, e.OriginY));
                var image = layer.LoadImage(e.File);
                Assert.False(image.IsIndexed);
                // Exactly the original's drawn pixels are drawn: the outline never changes, so hit boxes and looks agree.
                var source = basePack.LoadImage(entry.File);
                for (int i = 0; i < source.Indices!.Length; i++)
                    Assert.Equal(source.Indices[i] != 0, (uint)image.Argb![i] >> 24 >= 0x80);
            }
            foreach (var (path, hash) in layer.Manifest.Files) first[look + "/" + path] = hash;
        }

        // Deterministic: written again, the same files.
        var again = ColourLayer.Write(basePack, Path.Combine(_dir, "colours"));
        Assert.Equal(report.Keys, again.Keys);
        foreach (string look in ColourLayer.Looks)
            foreach (var (path, hash) in AssetPack.Load(Path.Combine(_dir, "colours", look)).Manifest.Files)
                Assert.Equal(first[look + "/" + path], hash);
    }

    /// <summary>
    /// N9: a fixed picture whose pieces come from the level's sprite bank is another character in another level
    /// (<c>fx.68</c>: the harpoon sailor in level 1, a horn player in level 4, a fireman in level 5); each level's
    /// drawing gets its own table, never the sailor's everywhere. Tables limited to levels colour only their banks.
    /// </summary>
    [SkippableFact]
    public void Pictures_that_change_with_the_level_get_each_levels_table()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        string baseDir = Path.Combine(_dir, "base");
        BasePackConverter.Run(rom, new NesPalette(), baseDir);
        var basePack = AssetPack.Load(baseDir);
        var spriteBank = ColourTables.SpriteBanks(basePack);

        ColourTable? TableIn(int level, string picture)
        {
            var file = basePack.LoadLevelFile(level);
            Assert.True(FrameKey.TryParse($"{picture}@{file.SpriteBank}-{file.BackgroundBank}", out var key));
            return ColourTables.For(key, spriteBank);
        }
        Assert.Equal("harpoon sailor", TableIn(1, "fx.68")?.Name);
        foreach (int level in new[] { 2, 4, 5, 6 })
            Assert.NotEqual("harpoon sailor", TableIn(level, "fx.68")?.Name);

        foreach (var key in basePack.Frames.Frames.Keys.Select(k => FrameKey.TryParse(k, out var f) ? f : (FrameKey?)null).OfType<FrameKey>())
            if (ColourTables.For(key, spriteBank) is { Levels: { } levels } table)
                Assert.True(levels.Any(l => spriteBank(l) == key.SpriteBank), $"{key}: {table.Name} colours a bank outside its levels");
    }
}

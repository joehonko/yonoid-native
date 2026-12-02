using YoNoid.Assets.Pack;
using YoNoid.Converter;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>N2 step 3: the converter's palettes, CHR sheets and manifest, against the ROM.</summary>
[Trait("Category", "Rom")]
public class ConvertBasicsTests
{
    private static NesRom LoadRom() => NesRom.Load(Fixtures.Require(Fixtures.RomPath));

    [SkippableFact]
    public void Chr_sheets_hold_exactly_the_roms_pattern_bytes()
    {
        var rom = LoadRom();
        var pack = new PackBuilder("test", null);
        ChrExporter.Export(rom, pack);
        int banks = rom.ChrSize / Mmc1Banks.ChrBankSize;
        Assert.Equal(32, banks);
        string dir = Path.Combine(Path.GetTempPath(), "yonoid-chr-" + Guid.NewGuid().ToString("N"));
        try
        {
            pack.Write(dir);
            var loaded = AssetPack.Load(dir);
            for (int b = 0; b < banks; b++)
            {
                var sheet = loaded.LoadImage(AssetPack.ChrBankPath(b));
                Assert.Equal(rom.Chr.Slice(b * Mmc1Banks.ChrBankSize, Mmc1Banks.ChrBankSize).ToArray(), ChrExporter.ToChrBytes(sheet));
            }
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [SkippableFact]
    public void Palettes_come_from_the_roms_tables()
    {
        var rom = LoadRom();
        var system = new NesPalette();
        var pack = new PackBuilder("test", null);
        PaletteExporter.Export(rom, system, pack);
        var p = pack.Palettes;

        Assert.Equal(64, p.SystemColors.Count);
        for (int i = 0; i < 64; i++) Assert.Equal(system[i], p.Rgb(i));

        Assert.Equal(36, p.Screens.Count);
        Assert.Empty(pack.Skipped);
        Assert.All(p.Screens, s => Assert.Equal(32, s.Count));
        // Level 1 uses screen palette 1; its background half is what the level 1 loader reads from the ROM.
        Assert.Equal(LevelLoader.LoadLevel1(rom).BackgroundPalette.Select(b => (int)b), p.Screens[1].Take(16));
        // The player's normal colours are the ones the logic restores.
        Assert.Equal([0x20, 0x16, 0x0F], p.SpriteVariants["player.normal"].Colors);
    }

    [SkippableFact]
    public void Converter_writes_a_valid_deterministic_pack_and_refuses_foreign_folders()
    {
        var rom = LoadRom();
        string dir = Path.Combine(Path.GetTempPath(), "yonoid-conv-" + Guid.NewGuid().ToString("N"));
        try
        {
            var first = BasePackConverter.Run(rom, new NesPalette(), dir);
            Assert.Empty(PackValidator.Validate(AssetPack.Load(dir)));
            Assert.Equal(rom.FileCrc32.ToString("X8"), first.SourceRomCrc32);
            Assert.Equal(32, first.Counts["chrBanks"]);

            var second = BasePackConverter.Run(rom, new NesPalette(), dir);   // an earlier pack is replaced
            Assert.Equal(first.Files, second.Files);

            File.Delete(Path.Combine(dir, AssetPack.ManifestFile));
            Assert.Throws<InvalidOperationException>(() => BasePackConverter.Run(rom, new NesPalette(), dir));   // no manifest: not ours
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}

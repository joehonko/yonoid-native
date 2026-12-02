using YoNoid.Assets.Pack;
using YoNoid.Converter;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>N2 step 6c: the exported level files, read back through the pack loader, equal the ROM's maps and draw the same picture.</summary>
[Trait("Category", "Rom")]
public class LevelPackTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "yonoid-levels-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private (NesRom Rom, AssetPack Pack) Build()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var builder = new PackBuilder("test", null);
        PaletteExporter.Export(rom, new NesPalette(), builder);
        LevelExporter.Export(rom, builder);
        builder.Write(_dir);
        return (rom, AssetPack.Load(_dir));
    }

    [SkippableFact]
    public void Level_files_validate_and_equal_the_rom_maps()
    {
        var (rom, pack) = Build();
        Assert.Equal(Enumerable.Range(1, 14), pack.LevelNumbers);
        Assert.DoesNotContain(PackValidator.Validate(pack), p => p.Severity == ProblemSeverity.Error);

        var tables = new ObjectTables(rom);
        var maps = new LevelMaps(tables, new ScreenDescriptors(tables));
        for (int level = 1; level <= 14; level++)
        {
            var map = maps.Load(level);
            var grid = pack.LoadLevel(level, out var file);
            Assert.Equal((map.Columns, map.Rows, map.Vertical), (grid.Columns, grid.Rows, file.Vertical));
            Assert.Equal(map.BlockCount, file.Blocks.Count);
            for (int r = 0; r < map.Rows; r++)
                for (int c = 0; c < map.Columns; c++) Assert.Equal(map.BlockAt(c, r), grid.BlockAt(c, r));
            for (int ty = 0; ty < grid.TileRows; ty++)
                for (int tx = 0; tx < grid.TileColumns; tx++)
                {
                    int block = map.BlockAt(tx / 4, ty / 4);
                    Assert.Equal(map.BlockTiles[block][ty % 4 * 4 + tx % 4], grid.TileAt(tx, ty));
                    Assert.Equal(LevelData.PaletteFromAttribute(map.BlockColours[block], tx % 4, ty % 4), grid.PaletteAt(tx, ty));
                }
            Assert.Equal(map.Triggers.Select(t => (int)t), file.Triggers);
            Assert.Equal(map.Objects.Select(o => (int)o.Kind), file.Objects.Select(o => o.Kind));
            Assert.Equal(map.Objects.Select(o => (int)o.Place), file.Objects.Select(o => o.Place));
            Assert.Equal(map.Screen.Screen, file.Screen);
            Assert.Equal(map.Screen.SplitLine, file.SplitLine);
            Assert.Equal((map.Screen.SolidFrom, map.Screen.SolidFromInAir, map.Screen.SolidBefore), ((byte)file.SolidFrom, (byte)file.SolidFromInAir, (byte)file.SolidBefore));
        }
    }

    [SkippableFact]
    public void Level_1_drawn_from_the_pack_equals_the_existing_level_renderer()
    {
        var (rom, pack) = Build();
        var grid = pack.LoadLevel(1, out var file);
        var tileset = pack.LoadImage(file.Tileset);
        var level1 = LevelLoader.LoadLevel1(rom);

        // The existing renderer (milestone 1): all 28 tile rows of level 1 with CHR background bank 3 and the generated palette.
        var bank = rom.File.Span.Slice(Mmc1Banks.ChrFileOffset(rom.PrgSize, file.BackgroundBank, 0), Mmc1Banks.ChrBankSize);
        var expected = LevelImage.Render(level1, bank, new NesPalette());
        int width = level1.WidthPixels, height = level1.HeightPixels;
        Assert.Equal(3, file.BackgroundBank);
        Assert.Equal(expected.Length, width * height);

        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int block = grid.BlockAt(x / 32, y / 32);
                int px = block % 16 * 32 + x % 32, py = block / 16 * 32 + y % 32;
                int actual = tileset.Argb![py * tileset.Width + px] & 0xFFFFFF;
                if (actual != expected[y * width + x]) Assert.Fail($"pixel ({x},{y}): pack {actual:X6}, renderer {expected[y * width + x]:X6}");
            }
    }
}

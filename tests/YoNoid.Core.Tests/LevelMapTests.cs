using YoNoid.Core.Tests.Content;
using Xunit.Abstractions;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>N2 step 6: the general level loader, against the hard-coded level 1 loader and against what the game's own scroll engine streams.</summary>
[Trait("Category", "Rom")]
public class LevelMapTests(ITestOutputHelper output)
{
    private static NesRom LoadRom() => NesRom.Load(Fixtures.Require(Fixtures.RomPath));

    [SkippableFact]
    public void Level_1_equals_the_hard_coded_loader()
    {
        var rom = LoadRom();
        var tables = new ObjectTables(rom);
        var general = new LevelMaps(tables, new ScreenDescriptors(tables)).Load(1);
        var old = LevelLoader.LoadLevel1(rom);

        Assert.Equal(old.Columns, general.Columns);
        Assert.Equal(old.BlockCount, general.BlockCount);
        for (int c = 0; c < old.Columns; c++)
        {
            Assert.Equal(old.ColumnTriggers[c], general.Triggers[c]);
            for (int r = 0; r < 7; r++) Assert.Equal(old.GetBlock(c, r), general.Blocks[c * 7 + r]);
        }
        for (int ty = 0; ty < LevelData.TileRows; ty++)
            for (int tx = 0; tx < old.TileColumns; tx++)
            {
                int block = general.Blocks[tx / 4 * 7 + ty / 4];
                Assert.Equal(old.GetTile(tx, ty), general.BlockTiles[block][ty % 4 * 4 + tx % 4]);
                Assert.Equal(old.GetPaletteNumber(tx, ty), LevelData.PaletteFromAttribute(general.BlockColours[block], tx % 4, ty % 4));
            }
        // The general loader exports the entries the trigger table refers to; the old loader read all 29 slots of the list.
        Assert.Equal(24, general.Objects.Length);
        for (int i = 0; i < general.Objects.Length; i++)
        {
            Assert.Equal(old.Objects[i].Kind, general.Objects[i].Kind);
            Assert.Equal(old.Objects[i].WorldY, 2 * general.Objects[i].Place + 8);   // the old loader used the whole byte; the spawner clears the two low bits
        }
    }

    /// <summary>Starts the game's own logic on a level's screen, with the picture's nametables to read back.</summary>
    internal static (GameFlow Flow, NesPpu Ppu) SetUpLevel(NesRom rom, int level, int screen)
    {
        var ppu = new NesPpu(rom.Chr);
        var logic = new PlayerLogic(TestContent.For(rom), classic: TestContent.ClassicFor(rom));
        var flow = new GameFlow(logic, TestContent.ClassicFor(rom), ppu);
        flow.PowerOn();
        logic.Level.Level = (byte)level;
        logic.Level.Mode = GameMode.Level;
        logic.Level.SubMode = 2;
        flow.SetUpScreen(screen);
        return (flow, ppu);
    }

    /// <summary>Tile number and palette number at a level tile position as the nametables show them (level column c lives in nametable (c / 32) % 2, starting with nametable 1).</summary>
    private static (int Tile, int Palette) Shown(NesPpu ppu, int tx, int ty)
    {
        int nt = ((tx / 32) + 1) % 2 * 0x400;
        int tile = ppu.Nametables[nt + ty * 32 + tx % 32];
        int attribute = ppu.Nametables[nt + 960 + ty / 4 * 8 + tx % 32 / 4];
        int quadrant = ty % 4 / 2 * 2 + tx % 4 / 2;
        return (tile, attribute >> (quadrant * 2) & 3);
    }

    [SkippableTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(14)]
    public void Map_equals_what_the_scroll_engine_streams_into_the_nametables(int level)
    {
        var rom = LoadRom();
        var tables = new ObjectTables(rom);
        var screens = new ScreenDescriptors(tables);
        var map = new LevelMaps(tables, screens).Load(level);
        var (flow, ppu) = SetUpLevel(rom, level, map.Screen.Screen);

        int steps = map.Screen.PageLimit * 32;   // the camera runs from X 0 to the last page, 8 px at a time
        int compared = 0;
        for (int step = 0; step <= steps; step++)
        {
            if (step > 0)
            {
                flow.Logic.Walk.ScrollRight(8);
                flow.Logic.Scroll!.FlushAttributes();
                flow.Logic.Video.Apply(ppu);
            }
            int cameraX = flow.Logic.Level.CameraX;
            Assert.Equal(step * 8, cameraX);
            for (int tx = cameraX / 8; tx < cameraX / 8 + 33 && tx < map.Columns * 4; tx++)
                for (int ty = 0; ty < 26; ty++)   // the bottom rows are the fixed status band
                {
                    int block = map.Blocks[tx / 4 * 7 + ty / 4];
                    int expectedTile = map.BlockTiles[block][ty % 4 * 4 + tx % 4];
                    int expectedPalette = LevelData.PaletteFromAttribute(map.BlockColours[block], tx % 4, ty % 4);
                    var (tile, palette) = Shown(ppu, tx, ty);
                    if (tile != expectedTile || palette != expectedPalette)
                        Assert.Fail($"level {level}, camera {cameraX}: tile ({tx},{ty}) shows {tile:X2}/pal {palette}, the map says {expectedTile:X2}/pal {expectedPalette}");
                    compared++;
                }
        }
        output.WriteLine($"level {level}: {map.Columns} columns, {map.BlockCount} blocks, {compared} tiles compared over {steps + 1} camera positions");
    }

    [SkippableFact]
    public void Vertical_level_13_map_equals_what_the_scroll_engine_streams_up_and_down()
    {
        var rom = LoadRom();
        var tables = new ObjectTables(rom);
        var map = new LevelMaps(tables, new ScreenDescriptors(tables)).Load(13);
        Assert.True(map.Vertical);
        Assert.Equal((8, 96), (map.Columns, map.Rows));
        var (flow, ppu) = SetUpLevel(rom, 13, map.Screen.Screen);
        var level = flow.Logic.Level;

        int compared = 0, positions = 0;
        void Check()
        {
            // A page holds 8 block rows = 32 tile rows of map, but the picture (30 nametable rows) shows 240 px of it and the
            // scroll wraps at 240: nametable row j shows map tile row 32 * page + j, or 32 * (page + 1) + j for the rows
            // that wrapped round to the bottom of the screen (j below the fine scroll's tile row). Rows 30 and 31 of a page are never shown.
            int wrapBelow = level.FineY / 8;
            for (int j = 0; j < 30; j++)
            {
                int t = (level.PageY + (j < wrapBelow ? 1 : 0)) * 32 + j;
                for (int col = 0; col < 32; col++)
                {
                    int block = map.BlockAt(col / 4, t / 4);
                    int expectedTile = map.BlockTiles[block][t % 4 * 4 + col % 4];
                    int tile = ppu.Nametables[j * 32 + col];
                    if (tile != expectedTile)
                        Assert.Fail($"page {level.PageY} fine {level.FineY}: nametable ({col},{j}) shows tile {tile:X2}, the map (row {t}) says {expectedTile:X2}");
                    // Colours: an attribute quadrant covers 2 x 2 tiles of the nametable. Where the wrap line cuts through a quadrant (or in the half-height last attribute row) its two rows come from different map rows, so the original shows one of the two; compared everywhere else.
                    if (j < 28 && t % 4 / 2 == j % 4 / 2 && j / 2 != wrapBelow / 2 && j / 2 != (wrapBelow - 1) / 2)
                    {
                        int expectedPalette = LevelData.PaletteFromAttribute(map.BlockColours[block], col % 4, t % 4);
                        int attribute = ppu.Nametables[960 + j / 4 * 8 + col / 4];
                        int palette = attribute >> (j % 4 / 2 * 4 + col % 4 / 2 * 2) & 3;
                        if (palette != expectedPalette)
                            Assert.Fail($"page {level.PageY} fine {level.FineY}: nametable ({col},{j}) shows palette {palette}, the map says {expectedPalette}");
                    }
                    compared++;
                }
            }
            positions++;
        }

        Check();
        while (flow.Logic.ScrollUp(8)) { Apply(); Check(); }
        Assert.Equal(0, level.PageY);
        while (flow.Logic.ScrollDown(8)) { Apply(); Check(); }
        Assert.Equal(map.Screen.PageLimit, level.PageY);
        output.WriteLine($"level 13: {map.Rows} rows, {map.BlockCount} blocks, {compared} tiles compared over {positions} camera positions");

        void Apply()
        {
            flow.Logic.Scroll!.FlushAttributes();
            flow.Logic.Video.Apply(ppu);
        }
    }
}

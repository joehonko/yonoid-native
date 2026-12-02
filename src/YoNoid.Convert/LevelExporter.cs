using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.RomTools;

namespace YoNoid.Converter;

/// <summary>
/// levels/levelNN.tmj (Tiled map of block numbers), levelNN-blocks.png (the blocks drawn with the level's colours as a
/// tileset) and levelNN.json (block definitions, banks, palette, scroll and object data). Needs the palettes in the pack
/// already (the tileset is coloured from them).
/// </summary>
public static class LevelExporter
{
    public const int BlockSize = 32;

    public static void Export(NesRom rom, PackBuilder pack)
    {
        var tables = new ObjectTables(rom);
        var screens = new ScreenDescriptors(tables);
        var maps = new LevelMaps(tables, screens);
        var layouts = new SpriteLayouts(new PrgView(rom, switchableBank: 0));
        int exported = 0;
        for (int level = 1; level <= 15; level++)
        {
            if (screens.ScreenOfLevel(level) == null)
            {
                pack.Skipped.Add(new SkippedItem { What = $"level {level}", Reason = "the level table has no screen for it (level 15 only triggers the ending)" });
                continue;
            }
            var map = maps.Load(level);
            var d = map.Screen;
            var (spriteBank, backgroundBank) = screens.ChrBanks(d.Chr);
            int palette = d.PaletteNumber & 0x7F;
            if (spriteBank == null || backgroundBank == null || palette >= pack.Palettes.Screens.Count)
            {
                pack.Skipped.Add(new SkippedItem { What = $"level {level}", Reason = "its CHR banks or palette are chosen at run time" });
                continue;
            }

            string stem = $"levels/level{level:D2}";
            var file = new LevelFile
            {
                Level = level, Screen = d.Screen, Vertical = map.Vertical, Columns = map.Columns, Rows = map.Rows,
                Map = stem + ".tmj", Tileset = stem + "-blocks.png",
                PaletteNumber = palette, FadeIn = (d.PaletteNumber & 0x80) != 0,
                SpriteBank = spriteBank.Value, BackgroundBank = backgroundBank.Value, SplitLine = d.SplitLine, Nametable = d.Nametable,
                SolidFrom = d.SolidFrom, SolidFromInAir = d.SolidFromInAir, SolidBefore = d.SolidBefore,
                PageLimit = d.PageLimit, ScrollStartPage = d.StartPage, ScrollStartFine = d.StartFine,
                StartingObjects = d.StartingObjects, Music = d.Music, SpriteSet = layouts.SetOf(level, 0),
                Blocks = map.BlockColours.Select((c, b) => new BlockDef { Colours = c, Tiles = map.BlockTiles[b].Select(t => (int)t).ToList() }).ToList(),
                Triggers = map.Triggers.Select(t => (int)t).ToList(),
                Objects = map.Objects.Select(o => new LevelObject { Place = o.Place, Kind = o.Kind }).ToList(),
            };

            var rowMajor = new int[map.Columns * map.Rows];
            for (int r = 0; r < map.Rows; r++)
                for (int c = 0; c < map.Columns; c++) rowMajor[r * map.Columns + c] = map.BlockAt(c, r);

            pack.Add(file.Map, System.Text.Encoding.UTF8.GetBytes(
                TiledMap.Write(map.Columns, map.Rows, rowMajor, Path.GetFileName(file.Tileset), map.BlockCount, BlockSize, LevelEdits.ObjectsOf(file))));
            pack.AddImage(file.Tileset, Tileset(rom, pack.Palettes, map, backgroundBank.Value, palette));
            pack.AddJson(stem + ".json", file);
            exported++;
        }
        pack.Counts["levels"] = exported;
    }

    /// <summary>The level's blocks as 32x32 pictures in a grid of 16 per row, coloured with the level's palette.</summary>
    public static PngImage Tileset(NesRom rom, PalettesFile palettes, LevelMap map, int backgroundBank, int paletteNumber)
    {
        int blocks = map.BlockCount;
        int width = TiledMap.TilesetColumns * BlockSize, height = (blocks + TiledMap.TilesetColumns - 1) / TiledMap.TilesetColumns * BlockSize;
        var argb = new int[width * height];
        var screenPalette = palettes.Screens[paletteNumber];
        int Colour(int index) => unchecked((int)0xFF000000) | palettes.Rgb(screenPalette[index]);
        var chr = rom.Chr.Span;
        for (int b = 0; b < blocks; b++)
        {
            int ox = b % TiledMap.TilesetColumns * BlockSize, oy = b / TiledMap.TilesetColumns * BlockSize;
            for (int tile = 0; tile < 16; tile++)
            {
                int tx = tile % 4, ty = tile / 4;
                int quadrant = ty / 2 * 2 + tx / 2;
                int group = map.BlockColours[b] >> (quadrant * 2) & 3;
                int at = backgroundBank * Mmc1Banks.ChrBankSize + map.BlockTiles[b][tile] * TileDecoder.TileBytes;
                for (int y = 0; y < 8; y++)
                {
                    byte lo = chr[at + y], hi = chr[at + 8 + y];
                    for (int x = 0; x < 8; x++)
                    {
                        int bit = 7 - x;
                        int value = ((lo >> bit) & 1) | (((hi >> bit) & 1) << 1);
                        argb[(oy + ty * 8 + y) * width + ox + tx * 8 + x] = Colour(value == 0 ? 0 : group * 4 + value);
                    }
                }
            }
        }
        return PngImage.CreateArgb(width, height, argb);
    }
}

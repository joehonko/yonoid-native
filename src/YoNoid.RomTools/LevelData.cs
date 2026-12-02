namespace YoNoid.RomTools;

/// <summary>One placed object: its vertical position and kind, as stored in the object list.</summary>
public readonly record struct ObjectEntry(int WorldY, int Kind);

/// <summary>
/// The map data of one level, read straight from the ROM at run time (formats: docs/rom-notes.md, "Data formats").
/// A level is a grid of 32x32 px blocks, 7 per column; each block is a 4x4 grid of 8x8 tiles plus one attribute
/// byte that picks a colour palette for each of its four 16x16 quadrants.
/// </summary>
public sealed class LevelData
{
    public const int BlockRows = 7;
    public const int BlockTiles = 4;               // a block is 4x4 tiles
    public const int TileRows = BlockRows * BlockTiles; // 28; only the top 26 are drawn in the game's playfield

    private readonly byte[] _map;            // column-major block numbers
    private readonly byte[] _blockColors;    // attribute byte per block number
    private readonly byte[] _blockTiles;     // 16 tile numbers per block number

    public int Columns { get; }
    public int BlockCount { get; }
    public int TileColumns => Columns * BlockTiles;
    public int WidthPixels => Columns * 32;
    public int HeightPixels => BlockRows * 32;

    /// <summary>The 16 background palette bytes (four palettes of four colour indices).</summary>
    public byte[] BackgroundPalette { get; }

    /// <summary>One byte per map column: 0 = nothing, otherwise an index into <see cref="Objects"/>.</summary>
    public byte[] ColumnTriggers { get; }

    /// <summary>Object list; index 0 is unused by the game.</summary>
    public IReadOnlyList<ObjectEntry> Objects { get; }

    internal LevelData(int columns, byte[] map, byte[] blockColors, byte[] blockTiles,
        byte[] backgroundPalette, byte[] columnTriggers, IReadOnlyList<ObjectEntry> objects)
    {
        Columns = columns;
        _map = map;
        _blockColors = blockColors;
        _blockTiles = blockTiles;
        BlockCount = blockColors.Length;
        BackgroundPalette = backgroundPalette;
        ColumnTriggers = columnTriggers;
        Objects = objects;
    }

    /// <summary>Block number at a block position (column 0 is the left edge, row 0 the top).</summary>
    public int GetBlock(int column, int row) => _map[column * BlockRows + row];

    /// <summary>Attribute byte (four 2-bit quadrant palettes) of the block at a block position.</summary>
    public byte GetBlockColor(int column, int row) => _blockColors[GetBlock(column, row)];

    /// <summary>Tile number at a tile position in the level.</summary>
    public int GetTile(int tileX, int tileY)
    {
        int block = GetBlock(tileX / BlockTiles, tileY / BlockTiles);
        return _blockTiles[block * 16 + (tileY % BlockTiles) * BlockTiles + (tileX % BlockTiles)];
    }

    /// <summary>
    /// Palette number (0-3) for a tile position. The block's attribute byte holds four 2-bit values for its
    /// quadrants of 2x2 tiles: bits 0-1 top-left, 2-3 top-right, 4-5 bottom-left, 6-7 bottom-right.
    /// </summary>
    public int GetPaletteNumber(int tileX, int tileY)
    {
        int block = GetBlock(tileX / BlockTiles, tileY / BlockTiles);
        return PaletteFromAttribute(_blockColors[block], tileX % BlockTiles, tileY % BlockTiles);
    }

    public static int PaletteFromAttribute(byte attribute, int tileXInBlock, int tileYInBlock)
    {
        int quadrant = (tileYInBlock / 2) * 2 + (tileXInBlock / 2);
        return (attribute >> (quadrant * 2)) & 3;
    }
}

/// <summary>Reads level data from the reference ROM. Level 1 only for now; offsets are file offsets (header included).</summary>
public static class LevelLoader
{
    // Level 1 positions, all verified in Milestone 0 (rom-notes.md, "Data formats" and "ROM map").
    private const int Level1MapOffset = 0x4036;
    private const int Level1Columns = 128;
    private const int Level1BlockColorsOffset = 0x43B6;
    private const int Level1BlockTilesOffset = 0x4440;
    private const int Level1BlockCount = 138;
    private const int Level1PaletteOffset = 0x1AAEE;
    private const int Level1ObjectListOffset = 0x4CE0;
    private const int Level1ObjectCount = 29;
    private const int Level1TriggerOffset = 0x4D1B;

    public static LevelData LoadLevel1(NesRom rom)
    {
        ReadOnlySpan<byte> f = rom.File.Span;
        if (f.Length < Level1TriggerOffset + Level1Columns)
            throw new RomFormatException("ROM is too small to contain level 1.");

        var map = f.Slice(Level1MapOffset, Level1Columns * LevelData.BlockRows).ToArray();
        var colors = f.Slice(Level1BlockColorsOffset, Level1BlockCount).ToArray();
        var tiles = f.Slice(Level1BlockTilesOffset, Level1BlockCount * 16).ToArray();
        var palette = f.Slice(Level1PaletteOffset, 16).ToArray();
        var triggers = f.Slice(Level1TriggerOffset, Level1Columns).ToArray();

        var objects = new List<ObjectEntry>(Level1ObjectCount);
        for (int i = 0; i < Level1ObjectCount; i++)
        {
            int heightByte = f[Level1ObjectListOffset + i * 2];
            int kind = f[Level1ObjectListOffset + i * 2 + 1];
            objects.Add(new ObjectEntry(2 * heightByte + 8, kind)); // world Y = 2 x value + 8
        }

        return new LevelData(Level1Columns, map, colors, tiles, palette, triggers, objects);
    }
}

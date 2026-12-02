namespace YoNoid.RomTools;

/// <summary>
/// A level's map and block data as the ROM stores it. Horizontal levels: 7 block rows, block numbers column-major
/// (<c>Blocks[column * 7 + row]</c>). The vertical level: 8 block columns, block numbers row-major
/// (<c>Blocks[row * 8 + column]</c>). A block is 32 x 32 px = 4 x 4 tiles.
/// </summary>
public sealed class LevelMap
{
    public const int HorizontalRows = 7, VerticalColumns = 8;

    public required int Level { get; init; }
    public required ScreenDescriptor Screen { get; init; }
    public bool Vertical => Screen.Vertical;
    /// <summary>Map width in 32 px blocks.</summary>
    public required int Columns { get; init; }
    /// <summary>Map height in 32 px blocks.</summary>
    public required int Rows { get; init; }
    public required byte[] Blocks { get; init; }
    /// <summary>Per block, four 2-bit palette numbers (bits 0-1 top left, 2-3 top right, 4-5 bottom left, 6-7 bottom right quadrant of 2x2 tiles).</summary>
    public required byte[] BlockColours { get; init; }
    /// <summary>Per block, 16 tile numbers (4x4 tiles, row by row).</summary>
    public required byte[][] BlockTiles { get; init; }
    /// <summary>One byte per column (horizontal) or per row (vertical) of blocks: 0 = no object, else an index into <see cref="Objects"/>.</summary>
    public required byte[] Triggers { get; init; }
    /// <summary>The object list: (place byte, kind) per entry; entry 0 is unused. Place byte: bits 0-1 the scroll step that creates it, bits 2-6 (kept in place) give the position across the screen's short axis as 2 x (place with its two low bits cleared) + 8.</summary>
    public required (byte Place, byte Kind)[] Objects { get; init; }
    public int BlockCount => BlockColours.Length;

    public int BlockAt(int column, int row) => Vertical ? Blocks[row * Columns + column] : Blocks[column * Rows + row];
}

/// <summary>Reads level maps from the ROM through the screen descriptors, without running the game.</summary>
public sealed class LevelMaps(ObjectTables tables, ScreenDescriptors screens)
{
    /// <summary>
    /// The set-up starts the camera left of the map (start page $FE, fine $98 = -360 px) and streams columns in from there,
    /// so the descriptor's map pointer lies that many columns before the first real one.
    /// </summary>
    private static int PaddingColumns(ScreenDescriptor d)
    {
        int startX = (short)(d.StartPage << 8 | d.StartFine);
        return startX >= 0 ? 0 : (-startX + 31) / 32;
    }

    public LevelMap Load(int level)
    {
        int screen = screens.ScreenOfLevel(level) ?? throw new ArgumentException($"Level {level} has no screen.", nameof(level));
        var d = screens.Read(screen);
        byte B(int address) => tables.InBank(d.Bank, address);

        int columns, rows, mapStart;
        if (d.Vertical)
        {
            // A vertical page holds 8 block rows (256 px of map) although the picture shows 240 px of it. The pointer is the top of page StartPage
            // (the set-up then scrolls down to the last page), so the map begins StartPage pages before it.
            columns = LevelMap.VerticalColumns;
            rows = (d.PageLimit + 1) * 8;
            mapStart = d.MapPointer - d.StartPage * 8 * columns;
        }
        else
        {
            // The camera's last page gives the width, except where the block colour table directly follows the map and ends
            // it sooner (level 7: the page limit says 18 pages but the map holds 17, the camera never sees the rest).
            int padding = PaddingColumns(d);
            columns = (d.PageLimit + 1) * 8;
            int mapBytes = d.BlockColours - d.MapPointer;
            if (mapBytes > 0 && mapBytes % LevelMap.HorizontalRows == 0)
                columns = Math.Min(columns, mapBytes / LevelMap.HorizontalRows - padding);
            rows = LevelMap.HorizontalRows;
            mapStart = d.MapPointer + padding * LevelMap.HorizontalRows;
        }
        var blocks = new byte[columns * rows];
        for (int i = 0; i < blocks.Length; i++) blocks[i] = B(mapStart + i);

        int blockCount = d.BlockGraphics - d.BlockColours;   // the colour table (1 byte per block) is followed by the graphics table
        if (blockCount is < 1 or > 256) throw new InvalidDataException($"Level {level}: {blockCount} blocks?");
        var colours = new byte[blockCount];
        var tiles = new byte[blockCount][];
        for (int b = 0; b < blockCount; b++)
        {
            colours[b] = B(d.BlockColours + b);
            tiles[b] = new byte[16];
            for (int t = 0; t < 16; t++) tiles[b][t] = B(d.BlockGraphics + b * 16 + t);
        }

        int triggerCount = d.Vertical ? rows : columns;
        var triggers = new byte[triggerCount];
        for (int c = 0; c < triggerCount; c++) triggers[c] = B(d.TriggerTable + 1 + c);   // the table pointer is one byte early
        int entries = triggers.Max() + 1;
        var objects = new (byte, byte)[entries];
        for (int i = 0; i < entries; i++) objects[i] = (B(d.ObjectList + i * 2), B(d.ObjectList + i * 2 + 1));

        return new LevelMap
        {
            Level = level, Screen = d, Columns = columns, Rows = rows, Blocks = blocks,
            BlockColours = colours, BlockTiles = tiles, Triggers = triggers, Objects = objects,
        };
    }
}

using YoNoid.Core.Content;

namespace YoNoid.Assets.Pack;

/// <summary>
/// Levels edited in Tiled (N7 step 8): the map's block layer and its "objects" layer, applied onto the screen's byte
/// windows in the original's format, so the unchanged spawner, streamer and collision play them.
/// <list type="bullet">
/// <item>Blocks: horizontal levels hold 7 blocks per column from the first real column (the descriptor's map pointer
/// lies before it by the set-up's scroll-in); the vertical level holds 8 per row from its top (rom-notes N2).</item>
/// <item>Objects: one per 32 px trigger column (per row in the vertical level). Horizontal: x = column x 32 + step x 8
/// (the 8 px scroll step that creates it), y = the height, 8 + a multiple of 8 up to 256. Vertical: y = row x 32 +
/// step x 8, x = 4 + a multiple of 8. A point between steps goes to the nearest one (with a note). The list entry identifies the object (an object is not created twice while one of
/// its entry lives); a new object without an entry gets a free one.</item>
/// </list>
/// The map keeps its size (changing a level's length is not part of N7).
/// </summary>
public static class LevelEdits
{
    public const int HorizontalRows = 7, VerticalColumns = 8, ColumnSize = 32, StepSize = 8;

    /// <summary>
    /// Horizontal levels start with the spawning edge at column 8 (all 13 measured, rom-notes N7): objects in columns 0-7
    /// are on screen when the level starts and are never created, because the original creates an object only when its
    /// column scrolls in.
    /// </summary>
    public const int FirstSpawningColumn = 8;

    /// <summary>Where the map's first block lies in the screen's map window.</summary>
    public static int MapStart(ScreenDef screen)
    {
        byte startPage = screen.Scroll[3], startFine = screen.Scroll[4];
        if (screen.Vertical) return screen.MapPointer - startPage * 8 * VerticalColumns;
        int startX = (short)(startPage << 8 | startFine);
        int padding = startX >= 0 ? 0 : (-startX + 31) / 32;
        return screen.MapPointer + padding * HorizontalRows;
    }

    /// <summary>The objects of a level as its exported file lists them (triggers per column, list entries).</summary>
    public static List<TiledObject> ObjectsOf(LevelFile file)
    {
        var list = new List<TiledObject>();
        for (int c = 0; c < file.Triggers.Count; c++)
        {
            int entry = file.Triggers[c];
            if (entry == 0) continue;
            var o = file.Objects[entry];
            list.Add(ToTiled(file.Vertical, c, o.Place, o.Kind, entry));
        }
        return list;
    }

    public static TiledObject ToTiled(bool vertical, int column, int place, int kind, int? entry)
    {
        int along = column * ColumnSize + (place & 3) * StepSize, across = 2 * (place & 0x7C);
        return vertical ? new TiledObject(across + 4, along, kind, entry) : new TiledObject(along, across + 8, kind, entry);
    }

    /// <summary>The trigger column and place byte for an object, or an error message.</summary>
    /// <summary>
    /// The trigger column and place byte for an object, or an error message. A position between the original's 8 px
    /// steps (a point dragged freely in Tiled) goes to the nearest step, and the last value then gives where.
    /// </summary>
    public static (int Column, byte Place, string? Error, (int X, int Y)? Snapped) FromTiled(bool vertical, TiledObject o)
    {
        int along = vertical ? o.Y : o.X, across = vertical ? o.X - 4 : o.Y - 8;
        string where = $"object kind ${o.Kind:X2} at ({o.X}, {o.Y})";
        int snappedAlong = (along + StepSize / 2) / StepSize * StepSize;
        int snappedAcross = Math.Clamp((across + 4) / 8 * 8, 0, 0xF8);
        if (along < 0 || snappedAlong < 0) return (0, 0, $"{where}: outside the map", null);
        if (across < -8 || across > 0xF8 + 8) return (0, 0, $"{where}: outside the height the original can place an object at ({(vertical ? "x 4 to 252" : "y 8 to 256")})", null);
        (int, int)? snapped = snappedAlong == along && snappedAcross == across ? null
            : vertical ? (snappedAcross + 4, snappedAlong) : (snappedAlong, snappedAcross + 8);
        return (snappedAlong / ColumnSize, (byte)((snappedAcross / 2) | (snappedAlong % ColumnSize / StepSize)), null, snapped);
    }

    /// <summary>
    /// The screen with a Tiled map applied: <paramref name="blocks"/> row by row (columns x rows of the level file) and
    /// the objects. Throws <see cref="InvalidDataException"/> with every problem found.
    /// </summary>
    public static ScreenDef Apply(ScreenDef screen, LevelFile file, int columns, int rows, int[] blocks, IReadOnlyList<TiledObject> objects, List<string>? notes = null)
    {
        var problems = new List<string>();
        if (columns != file.Columns || rows != file.Rows)
            throw new InvalidDataException($"level {file.Level}: the map is {columns}x{rows}, the level is {file.Columns}x{file.Rows} (a level keeps its size)");

        // The windows can overlap (level 1's object list runs into its trigger table), so every write goes to each window
        // that holds the address, as one memory would.
        var windows = new[] { screen.Map, screen.BlockColours, screen.BlockGraphics, screen.Triggers, screen.ObjectList }
            .Concat(screen.WarpMaps).Select(w => w with { Bytes = w.Bytes.ToArray() }).ToArray();
        void Set(int address, byte value)
        {
            foreach (var w in windows)
                if (w.Contains(address)) w.Bytes[address - w.Address] = value;
        }
        int start = MapStart(screen);
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
            {
                int block = blocks[r * columns + c];
                if (block is < 0 or > 0xFF) { problems.Add($"block {block} at ({c}, {r}) is not a block number"); continue; }
                int address = start + (file.Vertical ? r * VerticalColumns + c : c * HorizontalRows + r);
                if (!screen.Map.Contains(address)) { problems.Add($"block at ({c}, {r}) lies outside the map data"); continue; }
                Set(address, (byte)block);
            }

        int triggerCount = file.Vertical ? rows : columns;
        int TriggerAt(int c) => screen.TriggerTablePointer + 1 + c;   // the table pointer is one byte early
        for (int c = 0; c < triggerCount; c++) Set(TriggerAt(c), 0);

        var used = new Dictionary<int, (byte Place, byte Kind)>();
        foreach (var o in objects)
            if (o.Entry is int e) used.TryAdd(e, (0, 0));
        int nextEntry = 1;
        var columnsTaken = new Dictionary<int, TiledObject>();
        foreach (var o in objects)
        {
            var (column, place, error, snapped) = FromTiled(file.Vertical, o);
            if (snapped is { } moved) notes?.Add($"level {file.Level}: object kind ${o.Kind:X2} at ({o.X}, {o.Y}) placed at ({moved.X}, {moved.Y}), the nearest 8 px step");
            if (!file.Vertical && error == null && column < FirstSpawningColumn)
                notes?.Add($"level {file.Level}: object kind ${o.Kind:X2} at ({o.X}, {o.Y}) is in column {column}, on screen when the level starts: it never appears (objects appear when their column scrolls in, from column {FirstSpawningColumn}, x {FirstSpawningColumn * ColumnSize})");
            if (error != null) { problems.Add(error); continue; }
            if (column >= triggerCount) { problems.Add($"object kind ${o.Kind:X2} at ({o.X}, {o.Y}): past the end of the map"); continue; }
            if (o.Kind is < 0 or > 0xFF) { problems.Add($"object at ({o.X}, {o.Y}): kind {o.Kind} is not a kind number"); continue; }
            if (columnsTaken.TryGetValue(column, out var other))
            {
                problems.Add($"objects at ({other.X}, {other.Y}) and ({o.X}, {o.Y}) share trigger {(file.Vertical ? "row" : "column")} {column} (one object per {ColumnSize} px)");
                continue;
            }
            columnsTaken[column] = o;
            int entry = o.Entry ?? NextFree(ref nextEntry, used);
            if (entry is < 1 or > 0x7F) { problems.Add($"object kind ${o.Kind:X2} at ({o.X}, {o.Y}): entry {entry} is not 1-127"); continue; }
            if (used.TryGetValue(entry, out var existing) && existing != (0, 0) && existing != (place, (byte)o.Kind))
            {
                problems.Add($"entry {entry} is used by two different objects");
                continue;
            }
            used[entry] = (place, (byte)o.Kind);
            Set(TriggerAt(column), (byte)entry);
            int at = screen.ObjectListPointer + entry * 2;
            if (!screen.ObjectList.Contains(at + 1)) { problems.Add($"entry {entry} lies outside the object list data"); continue; }
            Set(at, place);
            Set(at + 1, (byte)o.Kind);
        }
        if (problems.Count > 0) throw new InvalidDataException($"level {file.Level}: " + string.Join("; ", problems));
        return screen with
        {
            Map = windows[0], BlockColours = windows[1], BlockGraphics = windows[2], Triggers = windows[3], ObjectList = windows[4],
            WarpMaps = windows[5..],
        };
    }

    private static int NextFree(ref int next, Dictionary<int, (byte, byte)> used)
    {
        while (used.ContainsKey(next)) next++;
        used[next] = (0, 0);
        return next;
    }
}

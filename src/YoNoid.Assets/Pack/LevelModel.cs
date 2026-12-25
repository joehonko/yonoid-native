using System.Text.Json;
using System.Text.Json.Nodes;

namespace YoNoid.Assets.Pack;

/// <summary>levels/levelNN.json: everything about a level except the block map itself (that is the Tiled file, <see cref="Map"/>).</summary>
public sealed class LevelFile
{
    public int Level { get; set; }
    /// <summary>The original's screen number (rom-notes: screen descriptors); kept so authors can find it.</summary>
    public int Screen { get; set; }
    public bool Vertical { get; set; }
    /// <summary>Map size in 32 px blocks.</summary>
    public int Columns { get; set; }
    public int Rows { get; set; }
    /// <summary>Pack-relative path of the Tiled map (one tile layer of block numbers, tile id = block number + 1).</summary>
    public string Map { get; set; } = "";
    /// <summary>Pack-relative path of the blocks tileset image (RGBA, 32x32 blocks, 16 per row).</summary>
    public string Tileset { get; set; } = "";
    /// <summary>Index into <see cref="PalettesFile.Screens"/>.</summary>
    public int PaletteNumber { get; set; }
    public bool FadeIn { get; set; }
    public int SpriteBank { get; set; }
    public int BackgroundBank { get; set; }
    /// <summary>Line of the status bar split, 0 = none.</summary>
    public int SplitLine { get; set; }
    public int Nametable { get; set; }
    /// <summary>Tiles in [SolidFrom, SolidBefore) are solid for the feet; SolidFromInAir is the lower bound for the ahead probe in the air.</summary>
    public int SolidFrom { get; set; }
    public int SolidFromInAir { get; set; }
    public int SolidBefore { get; set; }
    /// <summary>The original's last scroll page (horizontal: camera X page; vertical: last vertical page) and the page / fine scroll the set-up starts from.</summary>
    public int PageLimit { get; set; }
    public int ScrollStartPage { get; set; }
    public int ScrollStartFine { get; set; }
    public int StartingObjects { get; set; }
    public int Music { get; set; }
    /// <summary>The layout set pictures $80-$FF belong to in this level: frame keys of those pictures are "ls" + this set (two hex digits). A running game may override it (the frame view's sprite order carries the override).</summary>
    public int SpriteSet { get; set; }
    public List<BlockDef> Blocks { get; set; } = [];
    /// <summary>Per column (horizontal) or per row (vertical) of blocks: 0 = no object, else an index into <see cref="Objects"/>.</summary>
    public List<int> Triggers { get; set; } = [];
    /// <summary>Entry 0 is unused. Only the entries the triggers refer to are listed.</summary>
    public List<LevelObject> Objects { get; set; } = [];
}

public sealed class BlockDef
{
    /// <summary>Four 2-bit palette numbers: bits 0-1 top left, 2-3 top right, 4-5 bottom left, 6-7 bottom right quadrant of 2x2 tiles.</summary>
    public int Colours { get; set; }
    /// <summary>16 tile numbers, 4x4 row by row.</summary>
    public List<int> Tiles { get; set; } = [];
}

public sealed class LevelObject
{
    /// <summary>Bits 0-1: the scroll step that creates it. Bits 2-6 (kept in place): position across the short axis = 2 x (place with its two low bits cleared) + 8.</summary>
    public int Place { get; set; }
    public int Kind { get; set; }
}

/// <summary>A level's tile layout, answering the questions a renderer or the physics ask.</summary>
public sealed class LevelGrid
{
    public const int BlockTiles = 4;

    private readonly LevelFile _file;
    private readonly int[] _blocks;   // row-major block numbers: [row * Columns + column]

    public LevelGrid(LevelFile file, int[] blocksRowMajor)
    {
        if (blocksRowMajor.Length != file.Columns * file.Rows) throw new ArgumentException("The map does not have Columns x Rows blocks.");
        _file = file;
        _blocks = blocksRowMajor;
    }

    public int Columns => _file.Columns;
    public int Rows => _file.Rows;
    public int TileColumns => Columns * BlockTiles;
    public int TileRows => Rows * BlockTiles;

    public int BlockAt(int column, int row) => _blocks[row * Columns + column];

    public int TileAt(int tx, int ty) => _file.Blocks[BlockAt(tx / BlockTiles, ty / BlockTiles)].Tiles[ty % BlockTiles * BlockTiles + tx % BlockTiles];

    /// <summary>Background palette number 0-3 of a tile (the colours of its 2x2 quadrant of the block).</summary>
    public int PaletteAt(int tx, int ty)
    {
        int colours = _file.Blocks[BlockAt(tx / BlockTiles, ty / BlockTiles)].Colours;
        int quadrant = ty % BlockTiles / 2 * 2 + tx % BlockTiles / 2;
        return colours >> (quadrant * 2) & 3;
    }
}

/// <summary>Reads and writes the small subset of the Tiled JSON map format (.tmj) the packs use: one orthogonal map, one tile layer, one tileset image.</summary>
public static class TiledMap
{
    public const int TilesetColumns = 16;
    /// <summary>The object layer's name (enemies and items placed in the level, N7).</summary>
    public const string ObjectLayer = "objects";

    public static string Write(int columns, int rows, int[] blocksRowMajor, string tilesetImage, int blockCount, int blockSize, IReadOnlyList<TiledObject>? objects = null)
    {
        objects ??= [];
        int tilesetRows = (blockCount + TilesetColumns - 1) / TilesetColumns;
        var map = new JsonObject
        {
            ["type"] = "map",
            ["version"] = "1.10",
            ["tiledversion"] = "1.10.2",
            ["orientation"] = "orthogonal",
            ["renderorder"] = "right-down",
            ["infinite"] = false,
            ["width"] = columns,
            ["height"] = rows,
            ["tilewidth"] = blockSize,
            ["tileheight"] = blockSize,
            ["nextlayerid"] = 3,
            ["nextobjectid"] = objects.Count + 1,
            ["layers"] = new JsonArray(new JsonObject
            {
                ["id"] = 1,
                ["name"] = "blocks",
                ["type"] = "tilelayer",
                ["x"] = 0,
                ["y"] = 0,
                ["width"] = columns,
                ["height"] = rows,
                ["opacity"] = 1,
                ["visible"] = true,
                ["data"] = new JsonArray(blocksRowMajor.Select(b => (JsonNode)(b + 1)).ToArray()),
            }, new JsonObject
            {
                ["id"] = 2,
                ["name"] = ObjectLayer,
                ["type"] = "objectgroup",
                ["x"] = 0,
                ["y"] = 0,
                ["opacity"] = 1,
                ["visible"] = true,
                ["draworder"] = "topdown",
                ["objects"] = new JsonArray(objects.Select((o, i) => (JsonNode)new JsonObject
                {
                    ["id"] = i + 1,
                    ["name"] = $"kind ${o.Kind:X2}",
                    ["type"] = "object",
                    ["x"] = o.X,
                    ["y"] = o.Y,
                    ["width"] = 0,
                    ["height"] = 0,
                    ["rotation"] = 0,
                    ["point"] = true,
                    ["visible"] = true,
                    ["properties"] = new JsonArray(
                        new JsonObject { ["name"] = "entry", ["type"] = "int", ["value"] = o.Entry ?? 0 },
                        new JsonObject { ["name"] = "kind", ["type"] = "int", ["value"] = o.Kind }),
                }).ToArray()),
            }),
            ["tilesets"] = new JsonArray(new JsonObject
            {
                ["firstgid"] = 1,
                ["name"] = "blocks",
                ["image"] = tilesetImage,
                ["imagewidth"] = TilesetColumns * blockSize,
                ["imageheight"] = tilesetRows * blockSize,
                ["tilewidth"] = blockSize,
                ["tileheight"] = blockSize,
                ["tilecount"] = blockCount,
                ["columns"] = TilesetColumns,
                ["margin"] = 0,
                ["spacing"] = 0,
            }),
        };
        return map.ToJsonString(PackJson.Options) + "\n";
    }

    /// <summary>
    /// Reads from a map's JSON; a part that is missing or of another kind (as other Tiled settings write it) gives a
    /// <see cref="FormatException"/>, which the validator and the loader report.
    /// </summary>
    internal static T Parsed<T>(Func<T> read)
    {
        try { return read(); }
        catch (Exception e) when (e is InvalidOperationException or NullReferenceException or ArgumentException or OverflowException)
        {
            throw new FormatException($"The map is not in the form the packs use (docs/content-workflow.md): {e.Message}", e);
        }
    }

    /// <summary>The block numbers of the first tile layer, row by row (Tiled's tile ids minus the tileset's first id), and the map size.</summary>
    public static (int Columns, int Rows, int[] Blocks) Read(string json) => Parsed(() => ReadMap(json));

    private static (int Columns, int Rows, int[] Blocks) ReadMap(string json)
    {
        var root = JsonNode.Parse(json) ?? throw new FormatException("Empty map file.");
        int columns = root["width"]!.GetValue<int>(), rows = root["height"]!.GetValue<int>();
        var layer = root["layers"]!.AsArray().FirstOrDefault(l => l!["type"]!.GetValue<string>() == "tilelayer")
            ?? throw new FormatException("The map has no tile layer.");
        int firstGid = root["tilesets"]!.AsArray()[0]!["firstgid"]!.GetValue<int>();
        if (layer["encoding"] != null) throw new FormatException("The map's tile layer is encoded; set the map's Tile Layer Format to CSV in Tiled.");
        var cells = layer["data"]!.AsArray().Select(n => n!.GetValue<long>()).ToArray();
        // Tiled keeps flips and rotations in the top bits of a cell; the game's blocks have none.
        if (cells.Any(c => c > 0x0FFFFFFF)) throw new FormatException("The map has flipped or rotated tiles; the game can only show blocks as they are.");
        var data = cells.Select(c => (int)c - firstGid).ToArray();
        if (data.Length != columns * rows) throw new FormatException($"The map is {columns}x{rows} but its layer holds {data.Length} tiles.");
        if (data.Any(b => b < 0)) throw new FormatException("The map has empty cells; every cell must hold a block.");
        return (columns, rows, data);
    }
}

/// <summary>
/// screens/screenNN.json: a screen as the game sets it up: the non-level ones (title, map, contest, level clear, game
/// over, story, ending) and each level's own screen (its first view, status bar and fixed bands; named "level N").
/// </summary>
public sealed class ScreenFile
{
    public int Screen { get; set; }
    /// <summary>What the original uses it for: "title", "map", "contest board", ...</summary>
    public string Name { get; set; } = "";
    /// <summary>Pack-relative path of the background picture, 256x240, drawn without sprites, typed text or numbers.</summary>
    public string Image { get; set; } = "";
    /// <summary>The two nametables (2 x 1024 bytes: 960 tile numbers then 64 attribute bytes each) as base64, as the set-up leaves them.</summary>
    public string Nametables { get; set; } = "";
    /// <summary>Index into <see cref="PalettesFile.Screens"/>.</summary>
    public int PaletteNumber { get; set; }
    public bool FadeIn { get; set; }
    public int SpriteBank { get; set; }
    public int BackgroundBank { get; set; }
    /// <summary>Background bank below the split line (the status bar or the text box), when it differs.</summary>
    public int? BackgroundBankBelowSplit { get; set; }
    public int SplitLine { get; set; }
    public int ScrollX { get; set; }
    public int ScrollY { get; set; }
    public int NametableX { get; set; }
}

/// <summary>
/// An object placed in a level's Tiled map (layer "objects", a point): its position in level pixels, the kind to create
/// and the original's list entry (null or 0 = a new entry). See <see cref="LevelEdits"/> for how a position maps to the
/// original's trigger column, scroll step and height.
/// </summary>
public sealed record TiledObject(int X, int Y, int Kind, int? Entry)
{
    /// <summary>A new kind's name (a string <c>kind</c> property, or an addition's placement); the loader turns it into <see cref="Kind"/>.</summary>
    public string? KindName { get; init; }
    /// <summary>A placement's kind number (resolved like <see cref="KindName"/>).</summary>
    public int? KindNumber { get; init; }
}

public static class TiledObjects
{
    /// <summary>The objects of the map's "objects" layer (none when it has no such layer).</summary>
    public static List<TiledObject> Read(string json) => TiledMap.Parsed(() => ReadObjects(json));

    private static List<TiledObject> ReadObjects(string json)
    {
        var root = JsonNode.Parse(json) ?? throw new FormatException("Empty map file.");
        var layer = root["layers"]!.AsArray().FirstOrDefault(l => l!["type"]!.GetValue<string>() == "objectgroup" && l["name"]?.GetValue<string>() == TiledMap.ObjectLayer);
        var list = new List<TiledObject>();
        if (layer == null) return list;
        foreach (var o in layer["objects"]!.AsArray())
        {
            int? Property(string name) => o!["properties"]?.AsArray()
                .FirstOrDefault(p => p!["name"]!.GetValue<string>() == name)?["value"]?.GetValue<int>();
            int x = (int)Math.Round(o!["x"]!.GetValue<double>()), y = (int)Math.Round(o["y"]!.GetValue<double>());
            var kindNode = o["properties"]?.AsArray().FirstOrDefault(p => p!["name"]!.GetValue<string>() == "kind")?["value"]
                ?? throw new FormatException($"Object {o["id"]} at ({x}, {y}) has no property \"kind\".");
            int? entry = Property("entry");
            if (kindNode.GetValueKind() == System.Text.Json.JsonValueKind.String)
                list.Add(new TiledObject(x, y, -1, entry is 0 ? null : entry) { KindName = kindNode.GetValue<string>() });
            else list.Add(new TiledObject(x, y, kindNode.GetValue<int>(), entry is 0 ? null : entry));
        }
        return list;
    }
}

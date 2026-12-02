using YoNoid.Assets.Pack;
using YoNoid.Core.View;

namespace YoNoid.Render;

/// <summary>
/// What the native renderer reads from a pack stack (the base pack and any layers on top), decoded once and cached:
/// the system colours, the CHR sheets as tile pixels, the level maps and the screens as set up. It is also the
/// background base the frame view's changes are listed against (<see cref="IBackgroundBase"/>), so the view and the
/// renderer always agree on what "unchanged" means.
/// </summary>
/// <summary>
/// A CHR bank's 256 tiles decoded at the sheet's own scale: tile t's pixel (x, y), 0 &lt;= x, y &lt; <see cref="Size"/>, is
/// <c>Pixels[(t * Size + y) * Size + x]</c>, a pattern value 0-3.
/// </summary>
public sealed record TileSheet(int Scale, byte[] Pixels)
{
    /// <summary>Tile side in sheet pixels (8 per scale step).</summary>
    public int Size => 8 * Scale;
}

/// <summary>A whole background picture at its scale: pixel (x, y) is <c>Pixels[y * Width + x]</c>, background palette x 4 + pattern value.</summary>
public sealed record BackgroundImage(int Scale, int Width, int Height, byte[] Pixels);

public sealed class PackGraphics : IBackgroundBase
{
    public const int TilesPerBank = 256;
    private const int SheetSize = 128;

    private readonly Dictionary<int, TileSheet?> _banks = [];
    private readonly Dictionary<int, LevelGrid?> _levels = [];
    private readonly Dictionary<int, byte[]?> _screens = [];

    public PackStack Stack { get; }

    /// <summary>The 64 system colours as 0xRRGGBB.</summary>
    public int[] SystemColors { get; }

    /// <summary>A layout's pieces from the top-most pack that has it, or null.</summary>
    public List<FramePiece>? Layout(string layoutId) => Stack.Layout(layoutId);

    private readonly Dictionary<int, int?> _spriteSets = [];

    /// <summary>The layout set of a level's pictures $80-$FF (its level file), or null for a level the pack does not hold.</summary>
    public int? LevelSpriteSet(int level)
    {
        if (!_spriteSets.TryGetValue(level, out var set))
            _spriteSets[level] = set = Stack.Owner(AssetPack.LevelPath(level))?.LoadLevelFile(level).SpriteSet;
        return set;
    }

    public PackGraphics(PackStack stack)
    {
        Stack = stack;
        SystemColors = Enumerable.Range(0, 64).Select(stack.Palettes.Rgb).ToArray();
    }

    private int? _artScale;

    /// <summary>The largest scale of any layer's art (frame images and CHR sheets); 1 with the base pack alone.</summary>
    public int ArtScale => _artScale ??= Stack.Layers
        .SelectMany(layer => layer.Frames.Frames.Values.Select(f => f.ScaleOrOne)
            .Concat(layer.Manifest.Files.Keys.Where(f => f.StartsWith("chr/", StringComparison.Ordinal)).Select(f => layer.LoadImage(f).Width / SheetSize))
            .Concat(layer.Backgrounds.Levels.Values.Concat(layer.Backgrounds.Screens.Values.SelectMany(s => s)).Select(b => b.Scale)))
        .DefaultIfEmpty(1).Max();

    /// <summary>The base pack alone.</summary>
    public PackGraphics(AssetPack pack) : this(new PackStack(pack)) { }

    /// <summary>
    /// A CHR bank's 256 tiles at the scale its sheet was drawn at (an HD layer's sheet replaces the base's); null if no
    /// pack has the sheet. Bank numbers wrap round the banks the base pack holds, as the cartridge's do.
    /// </summary>
    public TileSheet? Bank(int bank)
    {
        if (_banks.TryGetValue(bank, out var tiles)) return tiles;
        int count = Stack.Base.Manifest.Counts.GetValueOrDefault("chrBanks", 0);
        string path = AssetPack.ChrBankPath(count > 0 ? bank % count : bank);
        var owner = Stack.Owner(path);
        if (owner == null) return _banks[bank] = null;
        var sheet = owner.LoadImage(path);
        int scale = sheet.Width / SheetSize;
        if (!sheet.IsIndexed || sheet.Width != sheet.Height || sheet.Width % SheetSize != 0 || scale is < 1 or > FrameEntry.MaxScale)
            throw new FormatException($"{owner.Directory}: {path} is not a square indexed sheet of 128 x 1-{FrameEntry.MaxScale} pixels.");
        int size = 8 * scale, width = sheet.Width;
        var pixels = new byte[TilesPerBank * size * size];
        for (int t = 0; t < TilesPerBank; t++)
        {
            int ox = t % 16 * size, oy = t / 16 * size;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    pixels[(t * size + y) * size + x] = (byte)(sheet.Indices![(oy + y) * width + ox + x] & 3);
        }
        return _banks[bank] = new TileSheet(scale, pixels);
    }

    private readonly Dictionary<(bool Level, int Id, int Bank), BackgroundImage?> _backgrounds = [];
    /// <summary>The keys of the pictures held, oldest first (no picture is a cheap answer and stays).</summary>
    private readonly Queue<(bool Level, int Id, int Bank)> _loadedBackgrounds = new();
    private const int MaxLoadedBackgrounds = 6;

    /// <summary>
    /// A whole background picture (a layer's backgrounds.json, N10) for a level (<paramref name="level"/>) or a screen
    /// drawn with that CHR bank, from the top-most layer that has one made from the files now in force; null if none.
    /// The last six are kept (a level's picture is up to about 13 MB).
    /// </summary>
    public BackgroundImage? Background(bool level, int id, int bank)
    {
        var key = (level, id, bank);
        if (_backgrounds.TryGetValue(key, out var found)) return found;
        BackgroundImage? result = null;
        for (int i = Stack.Layers.Count - 1; i >= 0 && result == null; i--)
        {
            var layer = Stack.Layers[i];
            List<BackgroundPicture> pictures = level
                ? layer.Backgrounds.Levels.TryGetValue(id, out var p) ? [p] : []
                : layer.Backgrounds.Screens.GetValueOrDefault(id) ?? [];
            var picture = pictures.FirstOrDefault(p => p.Bank == bank && p.Scale is >= 1 and <= FrameEntry.MaxScale
                && p.Sources.All(s => Stack.Owner(s.Key)?.Manifest.Files.GetValueOrDefault(s.Key) == s.Value));
            if (picture == null) continue;
            var image = layer.LoadImage(picture.File);
            if (image.IsIndexed) result = new BackgroundImage(picture.Scale, image.Width, image.Height, image.Indices!);
        }
        if (result != null)
        {
            _loadedBackgrounds.Enqueue(key);
            if (_loadedBackgrounds.Count > MaxLoadedBackgrounds) _backgrounds.Remove(_loadedBackgrounds.Dequeue());   // asked again, it loads again
        }
        return _backgrounds[key] = result;
    }

    /// <summary>A level's map from the packs (loaded once), or null when no pack has it.</summary>
    private LevelGrid? LevelGrid(int level)
    {
        if (!_levels.TryGetValue(level, out var grid))
            _levels[level] = grid = Stack.Owner(AssetPack.LevelPath(level))?.LoadLevel(level, out _);
        return grid;
    }

    /// <summary>A level map's width in pixels, or 0 when no pack has the level.</summary>
    public int LevelWidth(int level) => (LevelGrid(level)?.TileColumns ?? 0) * 8;

    public bool TryLevelTile(int level, int column, int row, out byte tile, out byte palette)
    {
        tile = palette = 0;
        var grid = LevelGrid(level);
        if (grid == null || column < 0 || row < 0 || column >= grid.TileColumns || row >= grid.TileRows) return false;
        tile = (byte)grid.TileAt(column, row);
        palette = (byte)grid.PaletteAt(column, row);
        return true;
    }

    public bool TryScreenTile(int screen, int column, int row, out byte tile, out byte palette)
    {
        tile = palette = 0;
        if (!_screens.TryGetValue(screen, out var nametables))
            _screens[screen] = nametables = Stack.Owner(AssetPack.ScreenPath(screen)) is { } owner
                ? Convert.FromBase64String(owner.LoadScreenFile(screen).Nametables)
                : null;
        if (nametables == null || column < 0 || row < 0 || column >= BackgroundView.ScreenColumns || row >= BackgroundView.ScreenRows) return false;
        // Two pages of 32 x 30 tiles, then 64 colour bytes each; rows 30-31 are those colour bytes, read as tiles.
        int page = (column >> 5) * 0x400, col = column & 31;
        tile = nametables[page + row * 32 + col];
        byte colours = nametables[page + 0x3C0 + (row >> 2) * 8 + (col >> 2)];
        palette = (byte)((colours >> (((row >> 1) & 1) * 4 + ((col >> 1) & 1) * 2)) & 3);
        return true;
    }
}

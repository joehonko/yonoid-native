namespace YoNoid.Core.View;

/// <summary>Which background layer a band shows.</summary>
public enum LayerKind : byte
{
    /// <summary>The screen as it was set up (64 x 32 tiles: two pages of 32 x 30, plus two rows that only show in odd scroll cases), with changes.</summary>
    Screen,
    /// <summary>The level map in level tile coordinates, with changes.</summary>
    Level,
}

/// <summary>
/// A run of screen lines that shows one layer through one straight mapping: screen pixel (x, y) shows layer pixel
/// (OriginX + x, OriginY + y - FirstLine). Level layer: level pixels, which can lie outside the map (left of it, above
/// it, past its end); those cells come from the changes. Screen layer: X wraps at 512, Y stays below 256 in a band.
/// </summary>
public struct BandView
{
    public int FirstLine, LineCount;
    public LayerKind Layer;
    /// <summary>A fixed strip whose 256 columns repeat sideways (level 1's water): a wider picture (widescreen) repeats them instead of showing black.</summary>
    public bool RepeatsAcross;
    public int OriginX, OriginY;
    /// <summary>CHR banks: background tiles, and sprite tiles with an even number (odd ones come from the background bank).</summary>
    public byte BackgroundBank, SpriteBank;
    public bool BackgroundOn, SpritesOn;
    /// <summary>The leftmost 8 pixels show no background / no sprites.</summary>
    public bool ClipLeftBackground, ClipLeftSprites;
}

/// <summary>A layer cell whose tile or colours differ from the layer's base (pack data), in layer tile coordinates.</summary>
public readonly record struct TileCell(int X, int Y, byte Tile, byte Palette);

/// <summary>
/// Where background tiles come from when nothing changed them: the level maps and the screens as set up. Implemented
/// over a pack by the renderer side; the view only lists cells that differ from it.
/// </summary>
public interface IBackgroundBase
{
    /// <summary>The level map's tile and palette number (0-3) at a level tile position; false outside the map or for an unknown level.</summary>
    bool TryLevelTile(int level, int column, int row, out byte tile, out byte palette);

    /// <summary>The set-up screen's tile and palette number at a cell (column 0-63, row 0-31); false for an unknown screen.</summary>
    bool TryScreenTile(int screen, int column, int row, out byte tile, out byte palette);
}

/// <summary>The background of one frame: which layers are in use, the bands that show them, and the cells that differ from the base.</summary>
public sealed class BackgroundView
{
    public const int ScreenColumns = 64, ScreenRows = 32;

    /// <summary>Level number of the level layer (0 = the frame shows no level map).</summary>
    public int Level;
    /// <summary>
    /// Screen number of the screen layer (-1 = not known: every visible cell is listed as a change); 31-34 for screen 2
    /// as the minigame's variants 1-4 set it up (<see cref="Game.GameFlow.ViewScreen"/>).
    /// </summary>
    public int Screen;
    public BandView[] Bands { get; } = new BandView[240];
    public int BandCount;
    public List<TileCell> LevelChanges { get; } = [];
    public List<TileCell> ScreenChanges { get; } = [];
    /// <summary>Diagnostics: layer cells that two bands show with different contents (the changes can only hold one). Expected 0.</summary>
    public int Conflicts;

    public ReadOnlySpan<BandView> BandSpan => Bands.AsSpan(0, BandCount);
}

using YoNoid.Core.Player;
using YoNoid.Core.Game;
using YoNoid.Core.Ppu;

namespace YoNoid.Core.View;

/// <summary>
/// Describes the classic background in game terms (<see cref="BackgroundView"/>). Until the logic reports its own tile
/// changes (N6), this is the one place that turns the picture hardware's state into the view: it takes the line set-up
/// of the classic picture (<see cref="ClassicPicture"/>), maps every line to a layer (the level map for the playfield of
/// a level, the set-up screen otherwise and below the split), and lists every visible cell whose nametable contents
/// differ from the base. Mapping rules (rom-notes.md, scroll): the playfield shows level pixel X = camera X; level pixel
/// Y = the line's nametable Y, plus 256 per vertical page, where going from nametable row 29 to row 0 skips rows 30-31
/// (16 px), and a "negative" scroll (240-255) lies above the level (Y below 0).
/// </summary>
public sealed class BackgroundAdapter
{
    private readonly Dictionary<(int X, int Y), (byte Tile, byte Palette)> _levelCells = [];
    private readonly Dictionary<(int X, int Y), (byte Tile, byte Palette)> _screenCells = [];

    /// <summary>The base the changes are relative to; null = no base, every visible cell is a change.</summary>
    public IBackgroundBase? Base { get; set; }

    /// <summary>Widest side area of the picture: the logic keeps objects up to 64 px beside the screen (decision 0003).</summary>
    public const int MaxMargin = 64;

    /// <summary>Furthest <see cref="Margin"/> the nametable ring can fill: 96 px, less the 8 px column being written (a shifted wide picture, decision 0016).</summary>
    public const int RingReach = 88;

    /// <summary>
    /// Pixels beside the screen, on each side, whose level cells are also listed (widescreen, decision 0003); 0 = the
    /// original's 256 columns only. Margin cells come from the same nametable ring the logic's collision reads, which
    /// holds the level from 96 px left of the camera to 352 px right of it, and are listed only where the base has a
    /// map cell (outside the map, the other nametable holds no level). Needs a <see cref="Base"/>.
    /// </summary>
    public int Margin
    {
        get => _margin;
        set => _margin = Math.Clamp(value, 0, RingReach);
    }
    private int _margin;

    public void Build(BackgroundView view, GameFlow flow)
    {
        var level = flow.Logic.Level;
        var f = flow.Flow;
        bool levelScene = flow.ScreenIsLevel;
        view.Level = levelScene ? level.Level : 0;
        view.Screen = flow.ViewScreen;
        view.BandCount = 0;
        view.Conflicts = 0;
        view.LevelChanges.Clear();
        view.ScreenChanges.Clear();
        _levelCells.Clear();
        _screenCells.Clear();

        ClassicPicture.SetUp(flow);
        var lines = flow.Ppu.Lines;
        int playEnd = f.SplitOn != 0 ? StatusBands.FirstFixedLine(f.SplitLine) : NesPpu.Height;
        bool vertical = (level.CameraMode & CameraModes.Vertical) != 0;

        int levelY = 0;
        for (int y = 0; y < NesPpu.Height; y++)
        {
            var s = lines[y];
            var layer = levelScene && y < playEnd ? LayerKind.Level : LayerKind.Screen;
            int x0, y0;
            if (layer == LayerKind.Level)
            {
                if (y == 0) levelY = (s.YOffset >= NesPpu.Height ? s.YOffset - 256 : s.YOffset) + (vertical ? level.PageY * 256 : 0);
                else levelY += lines[y - 1].YOffset == NesPpu.Height - 1 && s.YOffset == 0 ? 17 : 1;
                x0 = level.CameraX;
                y0 = levelY;
            }
            else
            {
                x0 = s.NametableX * 256 + s.ScrollX;
                y0 = s.YOffset;
            }
            bool repeats = layer == LayerKind.Screen && levelScene && f.SplitOn != 0 && StatusBands.IsWaterLine(f.SplitLine, y);
            Extend(view, y, layer, x0, y0, s, repeats);
        }

        foreach (var band in view.BandSpan)
            if (band.BackgroundOn)
            {
                Collect(band, lines, flow.Ppu.Nametables, view);
                if (band.Layer == LayerKind.Level && _margin > 0 && Base != null) CollectMargins(band, lines, flow.Ppu.Nametables, view.Level);
            }
        foreach (var ((column, row), shown) in _levelCells)
            if (!LevelBase(view.Level, column, row, out var b) || b != shown)
                view.LevelChanges.Add(new TileCell(column, row, shown.Tile, shown.Palette));
        foreach (var ((column, row), shown) in _screenCells)
            if (!ScreenBase(view.Screen, column, row, out var b) || b != shown)
                view.ScreenChanges.Add(new TileCell(column, row, shown.Tile, shown.Palette));
    }

    private bool LevelBase(int level, int column, int row, out (byte Tile, byte Palette) cell)
    {
        cell = default;
        if (Base == null || !Base.TryLevelTile(level, column, row, out byte t, out byte p)) return false;
        cell = (t, p);
        return true;
    }

    private bool ScreenBase(int screen, int column, int row, out (byte Tile, byte Palette) cell)
    {
        cell = default;
        if (Base == null || screen < 0 || !Base.TryScreenTile(screen, column, row, out byte t, out byte p)) return false;
        cell = (t, p);
        return true;
    }

    /// <summary>Continues the last band with line <paramref name="y"/> when everything carries on in a straight line, or starts a new one.</summary>
    private static void Extend(BackgroundView view, int y, LayerKind layer, int x0, int y0, in LineSetup s, bool repeats)
    {
        if (view.BandCount > 0)
        {
            ref var last = ref view.Bands[view.BandCount - 1];
            if (last.Layer == layer && last.RepeatsAcross == repeats && last.OriginX == x0 && last.OriginY + last.LineCount == y0
                && last.BackgroundBank == s.BackgroundBank && last.SpriteBank == s.SpriteBank
                && last.BackgroundOn == !s.BackgroundHidden && last.SpritesOn == s.SpritesEnabled
                && last.ClipLeftBackground == s.HideLeftBackground && last.ClipLeftSprites == s.HideLeftSprites
                && (layer == LayerKind.Level || y0 < 256))
            {
                last.LineCount++;
                return;
            }
        }
        view.Bands[view.BandCount++] = new BandView
        {
            FirstLine = y, LineCount = 1, Layer = layer, RepeatsAcross = repeats, OriginX = x0, OriginY = y0,
            BackgroundBank = (byte)s.BackgroundBank, SpriteBank = (byte)s.SpriteBank,
            BackgroundOn = !s.BackgroundHidden, SpritesOn = s.SpritesEnabled,
            ClipLeftBackground = s.HideLeftBackground, ClipLeftSprites = s.HideLeftSprites,
        };
    }

    /// <summary>Records the classic contents of every layer cell the band shows (one line per tile row is enough: the mapping is straight).</summary>
    private void Collect(in BandView band, LineSetup[] lines, byte[] nametables, BackgroundView view)
    {
        var cells = band.Layer == LayerKind.Level ? _levelCells : _screenCells;
        int lastRow = int.MinValue;
        for (int i = 0; i < band.LineCount; i++)
        {
            int row = FloorDiv8(band.OriginY + i);
            if (row == lastRow) continue;
            lastRow = row;
            var s = lines[band.FirstLine + i];
            // Screen x of each tile column's first visible pixel: 0, then every tile boundary.
            int firstBoundary = 8 - (band.OriginX & 7);
            for (int x = 0; x < NesPpu.Width; x = x == 0 ? firstBoundary : x + 8)
            {
                int column = FloorDiv8(band.OriginX + x);
                if (band.Layer == LayerKind.Screen) column &= BackgroundView.ScreenColumns - 1;
                var shown = Classic(s, x, nametables);
                if (cells.TryGetValue((column, row), out var seen))
                {
                    if (seen != shown) view.Conflicts++;
                }
                else cells[(column, row)] = shown;
            }
        }
    }

    /// <summary>Records the nametable contents of the level cells beside the screen (<see cref="Margin"/>), where the map has a cell.</summary>
    private void CollectMargins(in BandView band, LineSetup[] lines, byte[] nametables, int level)
    {
        int lastRow = int.MinValue;
        int leftFrom = FloorDiv8(band.OriginX - _margin), leftTo = FloorDiv8(band.OriginX) - 1;
        int rightFrom = FloorDiv8(band.OriginX + NesPpu.Width - 1) + 1, rightTo = FloorDiv8(band.OriginX + NesPpu.Width + _margin - 1);
        for (int i = 0; i < band.LineCount; i++)
        {
            int row = FloorDiv8(band.OriginY + i);
            if (row == lastRow) continue;
            lastRow = row;
            var s = lines[band.FirstLine + i];
            for (int column = leftFrom; column <= rightTo; column++)
            {
                if (column > leftTo && column < rightFrom) { column = rightFrom - 1; continue; }
                if (_levelCells.ContainsKey((column, row)) || !Base!.TryLevelTile(level, column, row, out _, out _)) continue;
                _levelCells[(column, row)] = Classic(s, column * 8 - band.OriginX, nametables);
            }
        }
    }

    /// <summary>Tile and palette number the picture hardware shows at screen x on a line (the arithmetic of <see cref="NesPpu"/>).</summary>
    private static (byte Tile, byte Palette) Classic(in LineSetup s, int x, byte[] nametables)
    {
        int px = s.ScrollX + x;
        int page = (s.NametableX ^ (px >> 8)) & 1;
        int col = (px >> 3) & 31, tileRow = s.YOffset >> 3;
        int nt = page * 0x400;
        byte tile = nametables[nt + tileRow * 32 + col];
        byte attr = nametables[nt + 0x3C0 + (tileRow >> 2) * 8 + (col >> 2)];
        return (tile, (byte)((attr >> (((tileRow >> 1) & 1) * 4 + ((col >> 1) & 1) * 2)) & 3));
    }

    private static int FloorDiv8(int v) => v >> 3;   // arithmetic shift: floors negatives
}

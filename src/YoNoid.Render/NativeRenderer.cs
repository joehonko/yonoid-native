using YoNoid.Core.Ppu;
using YoNoid.Core.View;

namespace YoNoid.Render;

/// <summary>
/// Draws a frame from the frame view and a pack stack, as system colour indices (0-63) or RGB, at the original's
/// 256x240 times a whole <see cref="Scale"/> (1-8). Background: each band of the view shows the level map or the set-up
/// screen through a straight mapping, with the view's changed cells on top, coloured by the live palette. Every game
/// pixel becomes Scale x Scale picture pixels, each sampled (nearest) from the tile sheet at that sheet's own scale, so
/// HD sheets from a layer show their detail and base sheets are simply enlarged. At scale 1 with the base pack the
/// picture equals the classic one pixel for pixel (docs/milestones/n3.md).
/// </summary>
public sealed partial class NativeRenderer
{
    /// <summary>The game's picture in game pixels.</summary>
    public const int Width = 256, Height = 240;
    public const int MaxScale = 8;
    private const int MaxSpritesPerLine = 8;

    private readonly PackGraphics _graphics;
    private readonly ClassicSpriteList _sprites;

    public NativeRenderer(PackGraphics graphics)
    {
        _graphics = graphics;
        _sprites = new ClassicSpriteList(graphics.Layout, graphics.LevelSpriteSet);
        Allocate();
    }

    /// <summary>Sprites drawn per line: the original's 8 (its flicker), or more with the "no flicker" option.</summary>
    public int SpriteLimit { get; set; } = MaxSpritesPerLine;

    /// <summary>The "draw sprites cut at the top" option: the visible part of pieces partly above the picture, which the original hides.</summary>
    public bool DrawCutSprites
    {
        get => _sprites.TopCut != null;
        set => _sprites.TopCut = value ? _sprites.TopCut ?? new SpriteEntry?[ClassicSpriteList.Count] : null;
    }

    private int _scale = 1;

    /// <summary>Picture pixels per game pixel (1-8). The picture is <see cref="PictureWidth"/> x <see cref="PictureHeight"/>.</summary>
    public int Scale
    {
        get => _scale;
        set
        {
            if (value is < 1 or > MaxScale) throw new ArgumentOutOfRangeException(nameof(value), $"Scale must be 1-{MaxScale}.");
            if (value == _scale) return;
            _scale = value;
            Allocate();
        }
    }

    /// <summary>Largest <see cref="Margin"/> (decision 0003: the logic keeps objects up to 64 px beside the screen).</summary>
    public const int MaxMargin = BackgroundAdapter.MaxMargin;
    private int _margin;

    /// <summary>
    /// Widescreen (decision 0003): game pixels added on each side of the original's 256 columns (0-64). Level bands show
    /// the map there (the palette's background colour outside it), other bands black; objects waiting beside the screen
    /// are drawn; sprites are drawn as whole frames; the RGB picture shades the sides (<see cref="SideShade"/>). The
    /// background only knows the run-time changes there when the frame view was built with the same margin
    /// (<see cref="FrameViewBuilder.BackgroundMargin"/>). 0 = the original picture.
    /// </summary>
    public int Margin
    {
        get => _margin;
        set
        {
            if (value is < 0 or > MaxMargin) throw new ArgumentOutOfRangeException(nameof(value), $"Margin must be 0-{MaxMargin}.");
            if (value == _margin) return;
            _margin = value;
            _autoShift.Reset();
            _observedTick = -1;   // the shift for the new width with the next picture
            Allocate();
        }
    }

    /// <summary>How dark the outer edge of the side areas gets in the RGB picture (0 = not shaded, 1 = black); the shade grows evenly from the original screen's edge.</summary>
    public float SideShade { get; set; } = DefaultSideShade;

    /// <summary>The side shade of picture-only widescreen (decision 0003); wide gameplay draws the sides unshaded (0010).</summary>
    public const float DefaultSideShade = 0.5f;

    /// <summary>The space above the level the option shows (decision 0014): Noid's height.</summary>
    public const int SpaceAbove = 32;
    private int _top;

    /// <summary>
    /// Space above (decision 0014): game lines added above the original's 240 (0 or <see cref="SpaceAbove"/>). With a level
    /// on screen they show the map above the camera, and past the map's top its top row of tiles again;
    /// other screens leave them black. Objects above the screen are drawn there; sprites are drawn as whole frames.
    /// </summary>
    public int TopMargin
    {
        get => _top;
        set
        {
            if (value is < 0 or > SpaceAbove) throw new ArgumentOutOfRangeException(nameof(value), $"The space above must be 0-{SpaceAbove}.");
            if (value == _top) return;
            _top = value;
            Allocate();
        }
    }

    private int _shift;

    /// <summary>
    /// Widescreen shift (N23, decision 0016): game pixels the wide picture looks further right (positive) or left
    /// (negative) than the original screen, at most <see cref="Margin"/>, so the original's 256 columns always stay in
    /// the picture. Moves everything of a level (map, water strip, objects); the status bar and other screens stay centred.
    /// </summary>
    public int Shift
    {
        get => Math.Clamp(AutoShift ? _autoShift.Value : _shift, -_margin, _margin);
        set => _shift = value;
    }

    private readonly PictureShift _autoShift = new();

    /// <summary>The shift follows the game (<see cref="PictureShift"/>, advanced by <see cref="Observe"/>) instead of the value set; the game turns it on.</summary>
    public bool AutoShift { get; set; }

    /// <summary>The shift this view is drawn with: only a level is shifted.</summary>
    public int DrawnShift(FrameView view) =>
        view.Background.BandCount > 0 && view.Background.Bands[0].Layer == LayerKind.Level ? Shift : 0;

    /// <summary>The picture's height in game pixels: 240 plus the space above.</summary>
    public int GameHeight => Height + _top;

    /// <summary>The picture's width in game pixels: 256 plus the margins.</summary>
    public int GameWidth => Width + 2 * _margin;
    public int PictureWidth => GameWidth * _scale;
    public int PictureHeight => GameHeight * _scale;

    /// <summary>The sprite list of the last frame (for tests and debugging).</summary>
    public ClassicSpriteList Sprites => _sprites;

    private readonly int[] _bandOfLine = new int[Height];
    /// <summary>Per game line: the background drew every sub-row the same (1x sheet), so sprites may copy too.</summary>
    private readonly bool[] _sameSubRows = new bool[Height];

    private readonly Dictionary<(int X, int Y), TileCell> _levelChanges = [];
    private readonly Dictionary<(int X, int Y), TileCell> _screenChanges = [];
    /// <summary>Pattern value (0-3) of the background pixel, for the sprites' "behind the background" rule; 0 where the background is hidden.</summary>
    private byte[] _backgroundValue = [];
    private byte[] _indices = [];
    /// <summary>Per sheet scale: picture sub-pixel within a tile (0 to 8 x Scale - 1) to sheet pixel within the tile.</summary>
    private readonly int[]?[] _maps = new int[]?[MaxScale + 1];

    private void Allocate()
    {
        _backgroundValue = new byte[PictureWidth * PictureHeight];
        _indices = new byte[PictureWidth * PictureHeight];
        Array.Clear(_maps);
        AllocateWholeFrames();
    }

    private int[] Map(int sheetScale)
    {
        if (_maps[sheetScale] is { } map) return map;
        map = new int[8 * _scale];
        for (int p = 0; p < map.Length; p++) map[p] = p * sheetScale / _scale;
        return _maps[sheetScale] = map;
    }

    public PackGraphics Graphics => _graphics;

    /// <summary>The whole picture as system colour indices.</summary>
    public void Render(FrameView view, Span<byte> indices)
    {
        Observe(view);
        if (_directUsed)
        {
            Array.Fill(_direct, -1);
            _directUsed = false;
        }
        if (view.Effects.PictureOff)
        {
            indices[..(PictureWidth * PictureHeight)].Fill(ClassicPicture.Black);
            return;
        }
        DrawBackground(view, indices);
        _sprites.Build(view);   // also in whole-frame mode, so the list's leftovers are right when the option goes off
        // Widescreen draws whole frames: the original's pieces are cut at its screen edge, which would slice objects at the side areas.
        if (WholeFrameSprites || _margin > 0 || _top > 0) DrawWholeFrames(view, indices);
        else DrawSprites(view, indices);
    }

    /// <summary>The whole picture as 0xRRGGBB values (full-colour art keeps its own colours here).</summary>
    public void Render(FrameView view, Span<int> rgb)
    {
        Render(view, _indices);
        var colors = _graphics.SystemColors;
        if (_directUsed)
            for (int i = 0; i < _indices.Length; i++) rgb[i] = _direct[i] >= 0 ? _direct[i] : colors[_indices[i]];
        else
            for (int i = 0; i < _indices.Length; i++) rgb[i] = colors[_indices[i]];
        if (_margin > 0 && !view.Effects.PictureOff) FadeSidesAtAreaChange(view, rgb);
        if (_margin > 0 && SideShade > 0 && !view.Effects.PictureOff) ShadeSides(view, rgb);
    }

    /// <summary>Logic steps the side areas take to fade from the old part's picture after an area change (about half a second).</summary>
    public const int SideFadeSteps = 30;

    /// <summary>The side areas of the last picture (left then right, row by row), and the ones being faded out.</summary>
    private int[] _lastSides = [], _fadeSides = [];
    private bool? _lastVertical;
    private int _lastLevel, _sidesTick, _fadeStart = int.MinValue / 2;

    /// <summary>
    /// An area change (levels 6 and 9: a horizontal part and a vertical one are separate maps) swaps what lies beside the
    /// screen at once; the vertical parts have nothing there. The side areas fade from the old part's picture to the new
    /// over <see cref="SideFadeSteps"/> steps instead of cutting (user choice 2026-10-31, N11). Picture only.
    /// </summary>
    private void FadeSidesAtAreaChange(FrameView view, Span<int> rgb)
    {
        int side = _margin * _scale, w = PictureWidth, n = 2 * side * PictureHeight;
        if (_lastSides.Length != n)
        {
            _lastSides = new int[n];
            _fadeSides = new int[n];
            _lastVertical = null;
            _fadeStart = int.MinValue / 2;
        }
        bool vertical = view.Camera.VerticalScrolling;
        int level = view.Level.Level;
        if (_lastVertical is bool was && was != vertical && level == _lastLevel && level != 0 && view.Tick != _sidesTick)
        {
            Array.Copy(_lastSides, _fadeSides, n);
            _fadeStart = view.Tick;
        }
        for (int y = 0, i = 0; y < PictureHeight; y++, i += 2 * side)
        {
            rgb.Slice(y * w, side).CopyTo(_lastSides.AsSpan(i, side));
            rgb.Slice(y * w + w - side, side).CopyTo(_lastSides.AsSpan(i + side, side));
        }
        (_lastVertical, _lastLevel, _sidesTick) = (vertical, level, view.Tick);
        int age = view.Tick - _fadeStart;
        if (age < 0 || age >= SideFadeSteps) return;
        int old = 256 * (SideFadeSteps - age) / SideFadeSteps;   // weight of the old part's picture, in 1/256
        for (int y = 0, i = 0; y < PictureHeight; y++, i += 2 * side)
        {
            var line = rgb.Slice(y * w, w);
            for (int p = 0; p < side; p++)
            {
                line[p] = Blend(line[p], _fadeSides[i + p], old);
                line[w - side + p] = Blend(line[w - side + p], _fadeSides[i + side + p], old);
            }
        }
    }

    /// <summary><paramref name="a"/> with <paramref name="b"/> mixed in at <paramref name="weight"/>/256.</summary>
    private static int Blend(int a, int b, int weight)
    {
        int Channel(int shift) => (((a >> shift & 0xFF) * (256 - weight) + (b >> shift & 0xFF) * weight) >> 8) << shift;
        return Channel(16) | Channel(8) | Channel(0);
    }

    /// <summary>Darkens the side areas, evenly from the original screen's edge to <see cref="SideShade"/> at the outer edge.</summary>
    private void ShadeSides(FrameView view, Span<int> rgb)
    {
        int w = PictureWidth, shift = DrawnShift(view);
        Span<int> leftShade = stackalloc int[(_margin - shift) * _scale], rightShade = stackalloc int[(_margin + shift) * _scale];
        FillShade(leftShade);
        FillShade(rightShade);
        ShadeLines(rgb[..(_top * _scale * w)], leftShade, rightShade);
        Span<int> plain = stackalloc int[_margin * _scale];
        FillShade(plain);
        foreach (var band in view.Background.BandSpan)
        {
            var lines = rgb.Slice((band.FirstLine + _top) * _scale * w, band.LineCount * _scale * w);
            if (band.Layer == LayerKind.Level || band.RepeatsAcross) ShadeLines(lines, leftShade, rightShade);
            else ShadeLines(lines, plain, plain);
        }
    }

    /// <summary>Brightness in 1/256 per picture column of a side area, from the picture's edge inwards.</summary>
    private void FillShade(Span<int> shade)
    {
        for (int p = 0; p < shade.Length; p++)
        {
            float distance = (shade.Length - p - 0.5f) / shade.Length;   // 0 at the screen's edge, 1 at the picture's
            shade[p] = (int)MathF.Round(256 * (1 - Math.Clamp(SideShade, 0f, 1f) * distance));
        }
    }

    private void ShadeLines(Span<int> rgb, ReadOnlySpan<int> left, ReadOnlySpan<int> right)
    {
        int w = PictureWidth;
        for (int y = 0; y < rgb.Length; y += w)
        {
            var line = rgb.Slice(y, w);
            for (int p = 0; p < left.Length; p++) line[p] = Darken(line[p], left[p]);
            for (int p = 0; p < right.Length; p++) line[w - 1 - p] = Darken(line[w - 1 - p], right[p]);
        }
    }

    private static int Darken(int rgb, int f) =>
        ((rgb >> 16 & 0xFF) * f >> 8) << 16 | ((rgb >> 8 & 0xFF) * f >> 8) << 8 | (rgb & 0xFF) * f >> 8;

    private readonly List<BandView> _bands = [];

    /// <summary>
    /// The bands to draw: the view's, after the ones that fill the space above (first line below 0). Those continue the
    /// top level band upwards; a vertical page has 240 lines of its 256, so going up past a page's top skips 16.
    /// </summary>
    private List<BandView> Bands(FrameView view)
    {
        _bands.Clear();
        var bands = view.Background.BandSpan;
        if (_top > 0 && bands.Length > 0 && bands[0].Layer == LayerKind.Level)
        {
            int ly = bands[0].OriginY;
            for (int y = -1; y >= -_top; y--)
            {
                bool skip = view.Camera.VerticalScrolling && ly > 0 && (ly & 255) == 0;
                ly -= skip ? 17 : 1;
                if (_bands.Count > 0 && !skip)
                {
                    var last = _bands[^1];
                    (last.FirstLine, last.OriginY, last.LineCount) = (y, ly, last.LineCount + 1);
                    _bands[^1] = last;
                }
                else _bands.Add(bands[0] with { FirstLine = y, OriginY = ly, LineCount = 1 });
            }
        }
        foreach (var band in bands) _bands.Add(band);
        return _bands;
    }

    private void DrawBackground(FrameView view, Span<byte> indices)
    {
        if (_top > 0)
        {
            indices[..(_top * _scale * PictureWidth)].Fill(ClassicPicture.Black);
            _backgroundValue.AsSpan(0, _top * _scale * PictureWidth).Clear();
        }
        var bg = view.Background;
        var palette = view.Effects.Palette;
        Index(bg.LevelChanges, _levelChanges);
        Index(bg.ScreenChanges, _screenChanges);
        byte backdrop = (byte)(palette[0] & 0x3F);
        Span<byte> colours = stackalloc byte[16];   // a background picture's 16 entries in the live palette
        Span<int> lineCells = stackalloc int[(Width + 2 * MaxMargin) / 8 + 2];   // a line's cells in the order drawn
        int r = _scale, w = PictureWidth, m = _margin, shift = DrawnShift(view);
        foreach (var band in Bands(view))
        {
            // Widescreen: a level band runs on into the side areas, a repeating strip (level 1's water) repeats its 256
            // columns; any other band is the original's 256 columns between black sides.
            bool repeat = m > 0 && band.RepeatsAcross;
            bool wideBand = m > 0 && (band.Layer == LayerKind.Level || repeat);
            // The shift (decision 0016) moves the wide bands; "left" is where game column 0 lies in the picture.
            int xFrom = wideBand ? shift - m : 0, xTo = wideBand ? Width + m + shift : Width, left = wideBand ? m - shift : m;
            var sheet = _graphics.Bank(band.BackgroundBank);
            // A whole picture of the level or screen (N10) where one fits the band; the cells the game changed still come from the tiles.
            bool levelBand = band.Layer == LayerKind.Level;
            var picture = band.BackgroundOn && sheet != null ? _graphics.Background(levelBand, levelBand ? bg.Level : bg.Screen, band.BackgroundBank) : null;
            if (picture != null)
                for (int e = 0; e < 16; e++) colours[e] = (byte)(palette[(e & 3) == 0 ? 0 : e] & 0x3F);
            // A 1x sheet gives every sub-row of a game line the same pixels: draw the first, copy it to the others.
            bool sameSubRows = sheet == null || !band.BackgroundOn || (sheet.Scale == 1 && picture is not { Scale: > 1 });
            for (int i = 0; i < band.LineCount; i++)
            {
                if (band.FirstLine + i >= 0) _sameSubRows[band.FirstLine + i] = sameSubRows;
                int ly = band.OriginY + i, row = ly >> 3, fineY = ly & 7;
                // Above the map (an earthquake also shifts the camera there, where the original shows junk tiles on its top lines).
                if (_top > 0 && levelBand && row < 0) row = 0;
                for (int sy = 0; sy < r; sy++)
                {
                    int oy = (band.FirstLine + i + _top) * r + sy;
                    var line = indices.Slice(oy * w, w);
                    var values = _backgroundValue.AsSpan(oy * w, w);
                    if (sy > 0 && sameSubRows)
                    {
                        indices.Slice(oy * w - w, w).CopyTo(line);
                        _backgroundValue.AsSpan(oy * w - w, w).CopyTo(values);
                        continue;
                    }
                    if (m > 0 && !wideBand)
                    {
                        line[..(m * r)].Fill(ClassicPicture.Black);
                        line[((m + Width) * r)..].Fill(ClassicPicture.Black);
                        values[..(m * r)].Clear();
                        values[((m + Width) * r)..].Clear();
                    }
                    if (!band.BackgroundOn || sheet == null)
                    {
                        line[((xFrom + left) * r)..((xTo + left) * r)].Fill(backdrop);
                        values[((xFrom + left) * r)..((xTo + left) * r)].Clear();
                        continue;
                    }
                    var map = Map(sheet.Scale);
                    var pixels = sheet.Pixels;
                    int size = sheet.Size, sheetRow = map[fineY * r + sy] * size;
                    // One tile column at a time: x runs from the column's first visible pixel to its last.
                    for (int x = xFrom, visit = 0; x < xTo; visit++)
                    {
                        int lx = band.OriginX + (repeat ? x & 255 : x);
                        if (band.Layer == LayerKind.Screen) lx &= 511;
                        int column = lx >> 3, fineX = lx & 7;
                        // The cells are the same for every sub-row of the line: looked up on the first, kept for the others.
                        bool known, changed;
                        int tile, pal;
                        if (sy == 0)
                        {
                            known = Cell(bg, band.Layer, column, row, out tile, out pal, out changed);
                            lineCells[visit] = tile | pal << 8 | (known ? 1 << 10 : 0) | (changed ? 1 << 11 : 0);
                        }
                        else
                        {
                            int cell = lineCells[visit];
                            (tile, pal, known, changed) = (cell & 0xFF, cell >> 8 & 3, (cell & 1 << 10) != 0, (cell & 1 << 11) != 0);
                        }
                        if (!known && (x < 0 || x >= Width || band.FirstLine < 0))
                        {
                            // Beside or above the original screen and outside the map: the background colour.
                            for (; fineX < 8 && x < xTo; fineX++, x++)
                            {
                                line.Slice((x + left) * r, r).Fill(backdrop);
                                values.Slice((x + left) * r, r).Clear();
                            }
                            continue;
                        }
                        if (picture != null && known && !changed)
                        {
                            int ps = picture.Scale, pw = picture.Width;
                            var pmap = Map(ps);
                            int py = row * 8 * ps + pmap[fineY * r + sy], px = column * 8 * ps;
                            if (py < picture.Height && px + 8 * ps <= pw)
                            {
                                var pictureRow = picture.Pixels.AsSpan(py * pw + px, 8 * ps);
                                for (; fineX < 8 && x < xTo; fineX++, x++)
                                    for (int sx = 0, sub = fineX * r, o = (x + left) * r; sx < r; sx++)
                                    {
                                        int entry = pictureRow[pmap[sub + sx]] & 15;
                                        values[o + sx] = (byte)(entry & 3);
                                        line[o + sx] = colours[entry];
                                    }
                                continue;
                            }
                        }
                        int tileRow = tile * size * size + sheetRow;
                        int palBase = pal * 4;
                        for (; fineX < 8 && x < xTo; fineX++, x++)
                        {
                            if (size == 8)
                            {
                                byte v = pixels[tileRow + fineX];
                                byte c = (byte)(palette[v == 0 ? 0 : palBase + v] & 0x3F);
                                for (int o = (x + left) * r, end = o + r; o < end; o++)
                                {
                                    values[o] = v;
                                    line[o] = c;
                                }
                                continue;
                            }
                            for (int sx = 0, sub = fineX * r, o = (x + left) * r; sx < r; sx++)
                            {
                                byte v = pixels[tileRow + map[sub + sx]];
                                values[o + sx] = v;
                                line[o + sx] = (byte)(palette[v == 0 ? 0 : palBase + v] & 0x3F);
                            }
                        }
                    }
                    // A repeating strip stops where the level map does (user look 2026-10-31: level 1's water ran on beside
                    // the level's start, where the level itself is the background colour).
                    if (repeat && bg.Level != 0 && _graphics.LevelWidth(bg.Level) is int levelWidth and > 0)
                    {
                        int start = Math.Clamp(-view.Camera.CameraX, xFrom, xTo), end = Math.Clamp(levelWidth - view.Camera.CameraX, xFrom, xTo);
                        if (start > xFrom)
                        {
                            line[..((start + left) * r)].Fill(backdrop);
                            values[..((start + left) * r)].Clear();
                        }
                        if (end < xTo)
                        {
                            line[((end + left) * r)..].Fill(backdrop);
                            values[((end + left) * r)..].Clear();
                        }
                    }
                    // The original hides the leftmost 8 pixels (scroll seams); a wide level band draws from the map, which has none.
                    if (band.ClipLeftBackground && !wideBand)
                    {
                        line[(m * r)..((m + 8) * r)].Fill(backdrop);
                        values[(m * r)..((m + 8) * r)].Clear();
                    }
                }
            }
        }
    }

    /// <summary>
    /// The sprites the way the picture hardware draws its list: on each line the first <see cref="SpriteLimit"/> entries
    /// that cover it, the lowest entry winning where they overlap, a "behind" pixel only showing where the background
    /// pixel is transparent, and nothing in the leftmost 8 pixels when the band clips them. Lines are game lines; each
    /// is drawn as Scale picture rows.
    /// </summary>
    private void DrawSprites(FrameView view, Span<byte> indices)
    {
        var bg = view.Background;
        for (int b = 0; b < bg.BandCount; b++)
            for (int i = 0; i < bg.Bands[b].LineCount; i++) _bandOfLine[bg.Bands[b].FirstLine + i] = b;
        var order = view.Order;
        var entries = _sprites.Entries;
        entries[0] = new SpriteEntry
        {
            Top = order.MarkerY + 1, X = order.MarkerX, Tile = order.MarkerTile, Slot = (byte)(order.MarkerAttribute & 3),
            FlipX = (order.MarkerAttribute & 0x40) != 0, FlipY = (order.MarkerAttribute & 0x80) != 0, Behind = (order.MarkerAttribute & 0x20) != 0,
        };
        var topCut = _sprites.TopCut;
        var palette = view.Effects.Palette;
        int r = _scale, w = PictureWidth, pieceRows = 16 * r, tileRows = 8 * r, pieceColumns = 8 * r;
        Span<int> found = stackalloc int[ClassicSpriteList.Count];
        Span<byte> spriteIndex = stackalloc byte[w];   // palette entry (16-31) of the winning sprite pixel, 0 = none
        Span<bool> behind = stackalloc bool[w];
        for (int y = 0; y < Height; y++)
        {
            ref var band = ref bg.Bands[_bandOfLine[y]];
            if (!band.SpritesOn) continue;
            int count = 0;
            for (int s = 0; s < ClassicSpriteList.Count && count < SpriteLimit; s++)
            {
                var e = topCut?[s] ?? entries[s];
                if ((!e.Hidden || topCut?[s] != null) && y >= e.Top && y < e.Top + 16) found[count++] = s;
            }
            if (count == 0) continue;
            // With 1x sheets for the background and every piece on this line, all its sub-rows come out the same.
            bool sameSubRows = r > 1 && _sameSubRows[y];
            for (int k = 0; k < count && sameSubRows; k++)
            {
                var e = topCut?[found[k]] ?? entries[found[k]];
                sameSubRows = _graphics.Bank((e.Tile & 1) == 0 ? band.SpriteBank : band.BackgroundBank) is not { Scale: > 1 };
            }
            for (int sy = 0; sy < r; sy++)
            {
                if (sy > 0 && sameSubRows)
                {
                    int from = (y * r) * w;
                    indices.Slice(from, w).CopyTo(indices.Slice(from + sy * w, w));
                    continue;
                }
                spriteIndex.Clear();
                for (int k = 0; k < count; k++)
                {
                    var e = topCut?[found[k]] ?? entries[found[k]];
                    int rowInPiece = (y - e.Top) * r + sy;
                    if (e.FlipY) rowInPiece = pieceRows - 1 - rowInPiece;
                    // 8x16 pieces: bit 0 of the tile byte picks the bank, the rest is the top tile of the pair.
                    var sheet = _graphics.Bank((e.Tile & 1) == 0 ? band.SpriteBank : band.BackgroundBank);
                    if (sheet == null) continue;
                    var map = Map(sheet.Scale);
                    var pixels = sheet.Pixels;
                    int size = sheet.Size;
                    int tile = (e.Tile & 0xFE) + rowInPiece / tileRows;
                    int rowBase = (tile * size + map[rowInPiece % tileRows]) * size;
                    int palBase = 16 + e.Slot * 4;
                    for (int i = 0; i < 8; i++)
                    {
                        int x = e.X + i;
                        if (x >= Width) break;
                        if (size == 8)
                        {
                            byte v1 = pixels[rowBase + (e.FlipX ? 7 - i : i)];
                            if (v1 == 0) continue;
                            for (int sx = 0, o = x * r; sx < r; sx++, o++)
                            {
                                if (spriteIndex[o] != 0) continue;
                                spriteIndex[o] = (byte)(palBase + v1);
                                behind[o] = e.Behind;
                            }
                            continue;
                        }
                        for (int sx = 0; sx < r; sx++)
                        {
                            int column = i * r + sx;
                            byte v = pixels[rowBase + map[e.FlipX ? pieceColumns - 1 - column : column]];
                            int o = x * r + sx;
                            if (v == 0 || spriteIndex[o] != 0) continue;
                            spriteIndex[o] = (byte)(palBase + v);
                            behind[o] = e.Behind;
                        }
                    }
                }
                if (band.ClipLeftSprites) spriteIndex[..(8 * r)].Clear();
                int oy = y * r + sy;
                var line = indices.Slice(oy * w, w);
                var values = _backgroundValue.AsSpan(oy * w, w);
                for (int x = 0; x < w; x++)
                    if (spriteIndex[x] != 0 && !(behind[x] && values[x] != 0))
                        line[x] = (byte)(palette[spriteIndex[x]] & 0x3F);
            }
        }
    }

    /// <summary>
    /// A layer cell: the view's change if there is one (<paramref name="changed"/>), else the pack's base; a cell with
    /// neither shows tile 0 in palette 0 (and returns false).
    /// </summary>
    private bool Cell(BackgroundView bg, LayerKind layer, int column, int row, out int tile, out int palette, out bool changed)
    {
        (tile, palette, changed) = (0, 0, false);
        if (layer == LayerKind.Level)
        {
            if (_levelChanges.TryGetValue((column, row), out var c)) { (tile, palette, changed) = (c.Tile, c.Palette, true); return true; }
            if (!_graphics.TryLevelTile(bg.Level, column, row, out byte t, out byte p)) return false;
            (tile, palette) = (t, p);
            return true;
        }
        if (_screenChanges.TryGetValue((column, row), out var s)) { (tile, palette, changed) = (s.Tile, s.Palette, true); return true; }
        if (bg.Screen < 0 || !_graphics.TryScreenTile(bg.Screen, column, row, out byte st, out byte sp)) return false;
        (tile, palette) = (st, sp);
        return true;
    }

    private static void Index(List<TileCell> changes, Dictionary<(int X, int Y), TileCell> into)
    {
        into.Clear();
        foreach (var c in changes) into[(c.X, c.Y)] = c;
    }
}

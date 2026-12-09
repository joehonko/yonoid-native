using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Core.Player;
using YoNoid.Core.View;

namespace YoNoid.Render;

/// <summary>
/// The "whole-frame sprites" option: every object is drawn as one picture at its true position, in the original's
/// drawing order (first on top), with no limit per line and no hiding at the screen edges (the picture just clips).
/// A layer's image for the picture is drawn when there is one (HD art, full colour allowed); otherwise the layout's
/// pieces are drawn together from the tile sheets (so HD tile layers apply here too). What stays: the bands' sprite
/// switches and left clip, and "behind the background" per pixel.
/// </summary>
public sealed partial class NativeRenderer
{
    /// <summary>Draw objects as whole frames instead of the original's sprite list (no flicker, layer art shows).</summary>
    public bool WholeFrameSprites { get; set; }

    /// <summary>Per picture pixel: 0 = no sprite, 16-31 = sprite palette entry, or <see cref="DirectColour"/> | 0xRRGGBB for full-colour art.</summary>
    private int[] _spritePixel = [];
    private bool[] _spriteBehind = [];
    /// <summary>Per picture pixel: the full-colour art's 0xRRGGBB, or -1 (the RGB picture uses it instead of the system colour).</summary>
    private int[] _direct = [];
    private bool _directUsed;
    private const int DirectColour = 0x1000000;

    private readonly Dictionary<(string Pack, string File), PngImage> _images = [];
    private readonly Dictionary<string, int> _layoutSlot = [];
    private readonly Dictionary<int, byte> _nearest = [];
    /// <summary>Per sprite slot, per channel: how the live colours compare with the screen's normal ones (fades, flashes).</summary>
    private readonly float[] _tint = new float[12];

    private void AllocateWholeFrames()
    {
        int n = PictureWidth * PictureHeight;
        _spritePixel = new int[n];
        _spriteBehind = new bool[n];
        _direct = new int[n];
        Array.Fill(_direct, -1);
        _directUsed = false;
    }

    /// <summary>An on-screen object's true X on the picture: flag $40 means it lies one screen to the right, $80 one to the left (the rules of <see cref="ClassicSpriteList.PlaceX"/>). Waiting objects use <see cref="YoNoid.Core.View.OffScreen"/>.</summary>
    public static int TrueX(byte x, byte flags) => x + ((flags & 0x40) != 0 ? 256 : (flags & 0x80) != 0 ? -256 : 0);

    /// <summary>An object's true Y: flag $10 means one screen further down, $20 one further up (the rules of <see cref="ClassicSpriteList.PlaceY"/>).</summary>
    public static int TrueY(byte y, byte flags) => y + ((flags & 0x10) != 0 ? 256 : (flags & 0x20) != 0 ? -256 : 0);

    /// <summary>Wide pictures also draw the objects the game has not created yet (<see cref="FrameView.Ahead"/>); the game turns it on.</summary>
    public bool DrawAhead { get; set; }

    /// <summary>Where game column 0 lies in the picture for the sprites being drawn: the margin less the shift.</summary>
    private int _spriteLeft;

    private void DrawWholeFrames(FrameView view, Span<byte> indices)
    {
        var bg = view.Background;
        for (int b = 0; b < bg.BandCount; b++)
            for (int i = 0; i < bg.Bands[b].LineCount; i++) _bandOfLine[bg.Bands[b].FirstLine + i] = b;
        Array.Clear(_spritePixel);
        ComputeTints(view);

        // The status bar's marker sprite is the lowest hardware entry, so it goes first (on top); it stays with the bar.
        _spriteLeft = _margin;
        var order = view.Order;
        byte a = order.MarkerAttribute;
        DrawPiece(bg, order.MarkerX, order.MarkerY + 1, order.MarkerTile, a & 3, (a & 0x40) != 0, (a & 0x80) != 0, (a & 0x20) != 0);
        _spriteLeft = _margin - DrawnShift(view);
        foreach (var e in view.EntitySpan)
            if (!HiddenAtLevelStart(view, e)) DrawEntity(view, e, TrueX(e.X, e.Flags), TrueY(e.Y, e.Flags));
        // Widescreen: the objects the logic keeps beside the screen (the original never draws them), behind the others.
        if (_margin > 0)
            foreach (var e in view.WaitingSpan) DrawEntity(view, e, OffScreen.TrueX(e.X, e.Flags), OffScreen.TrueY(e.Y, e.Flags));
        // Objects the game has not created yet, standing at their starting place (N23, decision 0016).
        if (_margin > 0 && DrawAhead)
            foreach (var o in view.Ahead)
                if (o.Picture is < 0x7C or > 0x7F)
                    DrawEntity(view, new EntityView { Id = -1, Slot = 15, Role = EntityRole.Enemy, Kind = o.Kind, Picture = o.Picture, Y = o.Y }, o.X, o.Y);
        // Space above (decision 0014): the objects above the screen, behind the others.
        if (_top > 0 && view.Background.BandCount > 0 && bg.Bands[0].Layer == LayerKind.Level)
            foreach (var e in view.AboveSpan) DrawEntity(view, e, e.X, e.Y - 256);
        Compose(view, indices);
    }

    /// <summary>
    /// Space above: while a level fades in Noid already waits at the top, in levels 8 and 14 with a walking picture those
    /// levels have no tiles for. The original hides every piece of him there, so he stays hidden until the level plays.
    /// </summary>
    private bool HiddenAtLevelStart(FrameView view, in EntityView e)
    {
        if (_top == 0 || e.Role != EntityRole.Player || view.Mode != (byte)GameMode.Level || view.SubMode >= 7) return false;
        if (view.Background.Bands[0].Layer != LayerKind.Level) return false;   // the get-ready map
        string? id = ClassicSpriteList.LayoutIdOf(view, e, _graphics.LevelSpriteSet);
        if (id == null || _graphics.Layout(id) is not { } pieces) return false;
        foreach (var p in pieces)
            if (ClassicSpriteList.PlaceY(p.Dy, e.Flags, e.Y, out _, out _)) return false;
        return true;
    }

    /// <summary>The pack image name of a new picture ($100 and up, decision 0007), from the game content; set by the game.</summary>
    public Func<int, string?>? PictureNames { get; set; }

    private void DrawEntity(FrameView view, in EntityView e, int x, int y)
    {
        if (e.Picture >= 0x100)
        {
            // New content's picture: a named image (or a pack animation of that name), no pieces.
            string? name = PictureNames?.Invoke(e.Picture);
            var named = name == null ? null : _graphics.Stack.Animation(name);
            string? image = named is { Frames.Count: > 0 } ? named.FrameAt(Elapsed(view, e)).Image : name;
            if (image != null && _graphics.Stack.FindImage(image) is { } picture)
                DrawImage(picture.Pack, picture.Entry, x, y, picture.Entry.Behind == true || e.BehindBackground, 0);
            else _sprites.Missing.Add(name ?? $"picture {e.Picture:x3}");
            return;
        }
        string? id = ClassicSpriteList.LayoutIdOf(view, e, _graphics.LevelSpriteSet);
        var pieces = id == null ? null : _graphics.Layout(id);
        if (pieces == null)
        {
            _sprites.Missing.Add(id ?? $"picture {e.Picture:x2} of level {view.Level.Level}");
            return;
        }
        // A pack animation for this picture picks the image by the time since the object switched to it.
        if (_graphics.Stack.Animation(id!) is { } animation && animation.Frames.Count > 0)
        {
            string image = animation.FrameAt(Elapsed(view, e)).Image;
            if (image != id && _graphics.Stack.FindImage(image) is { } frame)
            {
                DrawImage(frame.Pack, frame.Entry, x, y, frame.Entry.Behind == true || e.BehindBackground, SlotOf(id!, pieces));
                return;
            }
        }
        if (FindArt(view, e, id!, y) is { } art)
        {
            DrawImage(art.Pack, art.Entry, x, y, art.Entry.Behind == true || e.BehindBackground, SlotOf(id!, pieces));
            return;
        }
        foreach (var p in pieces)
            DrawPiece(view.Background, x + p.Dx, y + p.Dy, p.Tile, p.Slot, p.FlipX, p.FlipY, p.Behind || e.BehindBackground);
    }

    /// <summary>Per entity id: its picture and the view tick it switched to that picture.</summary>
    private readonly Dictionary<int, (int Picture, int Since, int Seen)> _pictureTimes = [];
    private int _observedTick = -1;

    /// <summary>After a save state is loaded: every object's picture timer starts again (pack animations from their first frame).</summary>
    public void ResetAnimationTimers()
    {
        _pictureTimes.Clear();
        _observedTick = -1;
    }

    /// <summary>
    /// Keeps each object's picture timer: the tick it switched to its current picture (a new object starts its timer).
    /// The game calls it every logic step, so a picture shown only between two drawn pictures still restarts the timer;
    /// <see cref="Render(FrameView, Span{byte})"/> calls it too.
    /// </summary>
    public void Observe(FrameView view)
    {
        if (view.Tick == _observedTick) return;
        _observedTick = view.Tick;
        if (AutoShift) _autoShift.Step(view, view.Background.Level == 0 ? 0 : _graphics.LevelWidth(view.Background.Level), _margin);
        // Ids are never reused, so a gap (a blinking object) keeps the timer; only a new picture restarts it.
        foreach (var e in view.EntitySpan) Time(e, view.Tick);
        // Widescreen shows waiting objects too; only then do their timers run (so the default picture's timing stays N4's).
        if (_margin > 0)
            foreach (var e in view.WaitingSpan) Time(e, view.Tick);
        if (_top > 0)
            foreach (var e in view.AboveSpan) Time(e, view.Tick);
        if (_pictureTimes.Count > 64)
            foreach (int id in _pictureTimes.Where(p => p.Value.Seen != view.Tick).Select(p => p.Key).ToList()) _pictureTimes.Remove(id);
    }

    private void Time(in EntityView e, int tick)
    {
        if (!_pictureTimes.TryGetValue(e.Id, out var t) || t.Picture != e.Picture) t = (e.Picture, tick, 0);
        _pictureTimes[e.Id] = t with { Seen = tick };
    }

    /// <summary>Logic steps since the object switched to its current picture (0 on the first).</summary>
    private int Elapsed(FrameView view, in EntityView e) =>
        _pictureTimes.TryGetValue(e.Id, out var t) && t.Picture == e.Picture ? view.Tick - t.Since : 0;

    /// <summary>
    /// A layer's image for this object's picture (with the CHR banks of the band it stands in), or null. An object whose
    /// origin (Noid's feet) is below the status bar's split takes the banks of the last level band above it: the status
    /// bar's banks would name another picture (N17: Noid falling into a pit vanished a few frames early).
    /// </summary>
    private (AssetPack Pack, FrameEntry Entry)? FindArt(FrameView view, in EntityView e, string layoutId, int y)
    {
        if (_graphics.Stack.Layers.Count == 0) return null;
        var bands = view.Background.Bands;
        int index = _bandOfLine[Math.Clamp(y, 0, Height - 1)];
        if (view.Camera.SplitOn && bands[index].Layer != LayerKind.Level)
            for (int b = index - 1; b >= 0; b--)
                if (bands[b].Layer == LayerKind.Level)
                {
                    index = b;
                    break;
                }
        ref var band = ref bands[index];
        bool isFixed = layoutId.StartsWith("fx", StringComparison.Ordinal);
        int set = isFixed ? 0 : Convert.ToInt32(layoutId[2..4], 16);
        return _graphics.Stack.FindLayerFrame(new FrameKey(isFixed, set, e.Picture, band.SpriteBank, band.BackgroundBank));
    }

    /// <summary>One 8x16 piece from the tile sheets, each line with its band's banks; earlier writes win.</summary>
    private void DrawPiece(BackgroundView bg, int left, int top, int tileByte, int slot, bool flipX, bool flipY, bool behind)
    {
        int r = _scale, w = PictureWidth, tileRows = 8 * r, pieceRows = 16 * r, pieceColumns = 8 * r;
        int palBase = 16 + slot * 4;
        for (int gy = Math.Max(top, -_top); gy < Math.Min(top + 16, Height); gy++)
        {
            ref var band = ref bg.Bands[_bandOfLine[Math.Max(gy, 0)]];
            var sheet = _graphics.Bank((tileByte & 1) == 0 ? band.SpriteBank : band.BackgroundBank);
            if (sheet == null) continue;
            var map = Map(sheet.Scale);
            var pixels = sheet.Pixels;
            int size = sheet.Size;
            for (int sy = 0; sy < r; sy++)
            {
                int rowInPiece = (gy - top) * r + sy;
                if (flipY) rowInPiece = pieceRows - 1 - rowInPiece;
                int tile = (tileByte & 0xFE) + rowInPiece / tileRows;
                int rowBase = (tile * size + map[rowInPiece % tileRows]) * size;
                int rowStart = ((gy + _top) * r + sy) * w;
                for (int i = 0; i < 8; i++)
                {
                    int gx = left + i + _spriteLeft;
                    if (gx < 0) continue;
                    if (gx >= GameWidth) break;
                    for (int sx = 0; sx < r; sx++)
                    {
                        int column = i * r + sx;
                        byte v = pixels[rowBase + map[flipX ? pieceColumns - 1 - column : column]];
                        int o = rowStart + gx * r + sx;
                        if (v == 0 || _spritePixel[o] != 0) continue;
                        _spritePixel[o] = palBase + v;
                        _spriteBehind[o] = behind;
                    }
                }
            }
        }
    }

    /// <summary>A layer image with its origin on the object's position, scaled from its own scale to the picture's (nearest).</summary>
    private void DrawImage(AssetPack pack, FrameEntry entry, int x, int y, bool behind, int slot)
    {
        var image = Image(pack, entry.File);
        int r = _scale, s = entry.ScaleOrOne, w = PictureWidth, h = PictureHeight;
        int left = (x + _spriteLeft) * r - entry.OriginX * r / s, top = (y + _top) * r - entry.OriginY * r / s;
        int width = (image.Width * r + s - 1) / s, height = (image.Height * r + s - 1) / s;
        for (int py = Math.Max(top, 0); py < Math.Min(top + height, h); py++)
        {
            int iy = Math.Min((py - top) * s / r, image.Height - 1);
            for (int px = Math.Max(left, 0); px < Math.Min(left + width, w); px++)
            {
                int o = py * w + px;
                if (_spritePixel[o] != 0) continue;
                int ix = Math.Min((px - left) * s / r, image.Width - 1);
                int code;
                if (image.IsIndexed)
                {
                    int v = image.Indices![iy * image.Width + ix] & 15;
                    if ((v & 3) == 0) continue;
                    code = 16 + v;
                }
                else
                {
                    int c = image.Argb![iy * image.Width + ix];
                    if ((uint)c >> 24 < 0x80) continue;
                    code = DirectColour | Tint(c, slot);
                }
                _spritePixel[o] = code;
                _spriteBehind[o] = behind;
            }
        }
    }

    /// <summary>Sprite pixels onto the background: only where the line's band shows sprites, not in a clipped left edge, "behind" pixels only over transparent background.</summary>
    private void Compose(FrameView view, Span<byte> indices)
    {
        var bg = view.Background;
        var palette = view.Effects.Palette;
        int r = _scale, w = PictureWidth;
        for (int gy = -_top; gy < Height; gy++)
        {
            ref var band = ref bg.Bands[_bandOfLine[Math.Max(gy, 0)]];
            if (!band.SpritesOn || (gy < 0 && band.Layer != LayerKind.Level)) continue;
            int from = band.ClipLeftSprites && !(_margin > 0 && band.Layer == LayerKind.Level) ? (_margin + 8) * r : 0;
            for (int sy = 0; sy < r; sy++)
            {
                int rowStart = ((gy + _top) * r + sy) * w;
                for (int px = from; px < w; px++)
                {
                    int o = rowStart + px, c = _spritePixel[o];
                    if (c == 0 || (_spriteBehind[o] && _backgroundValue[o] != 0)) continue;
                    if (c < DirectColour)
                    {
                        indices[o] = (byte)(palette[c] & 0x3F);
                        continue;
                    }
                    int rgb = c & 0xFFFFFF;
                    indices[o] = Nearest(rgb);
                    _direct[o] = rgb;
                    _directUsed = true;
                }
            }
        }
    }

    private PngImage Image(AssetPack pack, string file)
    {
        if (!_images.TryGetValue((pack.Directory, file), out var image)) _images[(pack.Directory, file)] = image = pack.LoadImage(file);
        return image;
    }

    /// <summary>The sprite slot most of a layout's pieces use: the colours full-colour art for that picture follows.</summary>
    private int SlotOf(string layoutId, List<FramePiece> pieces)
    {
        if (!_layoutSlot.TryGetValue(layoutId, out int slot))
            _layoutSlot[layoutId] = slot = pieces.GroupBy(p => p.Slot).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
        return slot;
    }

    /// <summary>
    /// Full-colour art has no palette entries, so it follows its slot's colours by comparison: per channel, the live
    /// colours over the screen palette's normal ones. A fade darkens it, the player's flashes tint it.
    /// </summary>
    private void ComputeTints(FrameView view)
    {
        var screens = _graphics.Stack.Palettes.Screens;
        int number = view.Effects.PaletteNumber & 0x7F;   // bit 7: a palette change is pending (classic GameFlow)
        var live = view.Effects.Palette;
        var colors = _graphics.SystemColors;
        for (int slot = 0; slot < 4; slot++)
            for (int ch = 0; ch < 3; ch++)
            {
                if (number >= screens.Count || screens[number].Count < 32)
                {
                    _tint[slot * 3 + ch] = 1;
                    continue;
                }
                int shift = 16 - ch * 8;
                float now = 0, normal = 0;
                for (int k = 1; k <= 3; k++)
                {
                    int entry = 16 + slot * 4 + k;
                    now += colors[live[entry] & 0x3F] >> shift & 0xFF;
                    normal += colors[screens[number][entry] & 0x3F] >> shift & 0xFF;
                }
                _tint[slot * 3 + ch] = Math.Clamp((now + 24) / (normal + 24), 0f, 2f);
            }
    }

    private int Tint(int argb, int slot)
    {
        int rgb = 0;
        for (int ch = 0; ch < 3; ch++)
        {
            int shift = 16 - ch * 8;
            int v = (int)((argb >> shift & 0xFF) * _tint[slot * 3 + ch] + 0.5f);
            rgb |= Math.Min(v, 255) << shift;
        }
        return rgb;
    }

    /// <summary>The closest system colour, for the colour-index picture (the RGB picture keeps the art's own colour).</summary>
    private byte Nearest(int rgb)
    {
        if (_nearest.TryGetValue(rgb, out byte best)) return best;
        var colors = _graphics.SystemColors;
        long bestDistance = long.MaxValue;
        for (int i = 0; i < colors.Length; i++)
        {
            int dr = (colors[i] >> 16 & 0xFF) - (rgb >> 16 & 0xFF), dg = (colors[i] >> 8 & 0xFF) - (rgb >> 8 & 0xFF), db = (colors[i] & 0xFF) - (rgb & 0xFF);
            long d = dr * dr + dg * dg + db * db;
            if (d < bestDistance) (bestDistance, best) = (d, (byte)i);
        }
        return _nearest[rgb] = best;
    }
}

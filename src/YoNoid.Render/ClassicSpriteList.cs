using YoNoid.Assets.Pack;
using YoNoid.Core.View;

namespace YoNoid.Render;

/// <summary>One of the 64 hardware sprite entries as the original's list leaves it: an 8x16 piece, or hidden.</summary>
public struct SpriteEntry
{
    /// <summary>Not drawn (the original writes its "hidden" Y, $F4, which lies below the picture).</summary>
    public bool Hidden;
    /// <summary>The piece's top line (may be negative for a cut-at-top entry).</summary>
    public int Top;
    public byte X;
    /// <summary>The original's tile byte: bit 0 picks the CHR bank (0 = sprite bank, 1 = background bank), the rest is the top tile of the pair.</summary>
    public byte Tile;
    public byte Slot;
    public bool FlipX, FlipY, Behind;
}

/// <summary>
/// The original's sprite list (ported from its builder, see <c>SpriteListBuilder</c> in Core) made from the frame view
/// and the pack's layouts instead of the ROM: the two priority objects first, in order, then the other objects with
/// each piece 15 entries after the last and a start that moves on every frame, which is what spreads sprites over the
/// list (the flicker when more than 8 share a line). The edge and object-flag rules decide which pieces are hidden.
/// Entries the builder does not write this frame keep their contents, as the hardware's list does.
/// </summary>
public sealed class ClassicSpriteList(Func<string, List<FramePiece>?> layout, Func<int, int?> levelSpriteSet)
{
    public const int Count = 64;

    /// <summary>The list; entry 0 is the status bar split's marker sprite, which this builder leaves alone.</summary>
    public SpriteEntry[] Entries { get; } = Enumerable.Repeat(new SpriteEntry { Hidden = true }, Count).ToArray();

    /// <summary>The "draw sprites cut at the top" option: pieces partly above the picture, which the original hides, by entry (null = off).</summary>
    public SpriteEntry?[]? TopCut { get; set; }

    /// <summary>Layout ids the view asked for that the pack does not have (their entities are not drawn).</summary>
    public HashSet<string> Missing { get; } = [];

    private int _sequentialEnd, _limit, _next, _budget;
    private bool _interleaved;

    /// <summary>Builds this frame's list from the view; returns the new rotation (the original's $006D).</summary>
    public byte Build(FrameView view)
    {
        if (TopCut != null) Array.Clear(TopCut);
        _sequentialEnd = 4;
        _next = 4;
        _budget = 0x3F;
        _interleaved = false;
        var entities = view.EntitySpan;
        int sequential = view.Order.SequentialCount;
        for (int i = 0; i < sequential; i++) Draw(view, entities[i]);

        _limit = _sequentialEnd;
        _interleaved = true;
        int start = view.Order.Rotation;
        do start = (start + 0x2C) & 0xFF; while (start < _limit);
        _next = start;
        for (int i = sequential; i < entities.Length; i++) Draw(view, entities[i]);

        // Hide the entries not used this frame.
        int x = _next;
        for (int left = _budget; left != 0; left = (left - 1) & 0xFF)
        {
            Entries[x >> 2].Hidden = true;
            x = Step(x);
        }
        return (byte)start;
    }

    private int Step(int x)
    {
        do x = (x + 0x3C) & 0xFF; while (x < _limit);
        return x;
    }

    /// <summary>The layout id of an entity's picture: fixed pictures, or the per-level set (the view's override, else the level's own).</summary>
    public static string? LayoutIdOf(FrameView view, in EntityView e, Func<int, int?> levelSpriteSet)
    {
        if (e.Picture < 0x80) return $"fx.{e.Picture:x2}";
        int? set = view.Order.LevelSetOverride != 0 ? view.Order.LevelSetOverride : levelSpriteSet(view.Level.Level);
        return set == null ? null : $"ls{set:x2}.{e.Picture:x2}";
    }

    private void Draw(FrameView view, in EntityView e)
    {
        if (e.Picture is >= 0x7C and < 0x80 or >= 0x100) return;   // never drawn; new pictures have no pieces (whole frames only)
        string? id = LayoutIdOf(view, e, levelSpriteSet);
        if (id == null || layout(id) is not { } pieces)
        {
            Missing.Add(id ?? $"picture {e.Picture:x2} of level {view.Level.Level}");
            return;
        }
        byte flags = e.Flags;
        int x = _next;
        foreach (var p in pieces)
        {
            bool visible = PlaceY(p.Dy, flags, e.Y, out int sy, out bool cutAtTop);
            cutAtTop &= TopCut != null;

            ref var entry = ref Entries[x >> 2];
            var piece = new SpriteEntry
            {
                Top = (sy & 0xFF) + 1, Tile = (byte)p.Tile, Slot = (byte)p.Slot,
                FlipX = p.FlipX, FlipY = p.FlipY, Behind = p.Behind || e.BehindBackground,
            };
            if (!visible)
            {
                entry.Hidden = true;
                if (cutAtTop && PlaceX(p.Dx, flags, e.X, out byte cutX))
                    TopCut![x >> 2] = piece with { Top = sy - 256 + 1, X = cutX };
            }
            else
            {
                bool shown = PlaceX(p.Dx, flags, e.X, out byte px);
                entry = piece with { X = px, Hidden = !shown };
            }

            _sequentialEnd = (_sequentialEnd + 4) & 0xFF;
            _budget = (_budget - 1) & 0xFF;
            if (_budget == 0) break;
            x = _interleaved ? Step(x) : (x + 4) & 0xFF;
        }
        _next = x;
    }

    /// <summary>
    /// Y of a piece: <paramref name="listY"/> is the original's list Y (top line - 1, 0-255 or more before wrapping);
    /// false when the original hides it: past the bottom (line $E8 on), above the top edge, or on the wrong side of the
    /// screen for the object's flags ($10: the object is one screen further down, $20: one further up).
    /// <paramref name="cutAtTop"/>: hidden because it starts above the top edge while part of its 16 lines is still on
    /// the picture (what the "cut sprites" option draws).
    /// </summary>
    public static bool PlaceY(int dy, byte flags, int objY, out int listY, out bool cutAtTop)
    {
        bool above = (flags & 0x10) != 0, below = (flags & 0x20) != 0;
        int half = dy - 1;   // the layout's offset in list units (top line = list Y + 1)
        cutAtTop = false;
        if (half < 0)
        {
            int sum = (half & 0xFF) + objY;
            if (above) { listY = sum; return sum <= 0xFF && sum < 0xE8; }
            if (below) { listY = 0; return false; }
            listY = sum;
            bool visible = sum > 0xFF;
            // Above the top edge; if part of its 16 lines is still on the picture the option can draw that part.
            cutAtTop = !visible && sum >= 0xF0;
            return visible;
        }
        int down = half + objY;
        if (above) { listY = 0; return false; }
        if (below) { listY = down; return down > 0xFF; }
        listY = down;
        return down <= 0xFF && down < 0xE8;
    }

    /// <summary>X of a piece: the object's X plus a signed offset; false when the original hides it (running off either side, or the object's flags say so).</summary>
    public static bool PlaceX(int dx, byte flags, int objX, out byte x)
    {
        bool negative = dx < 0;
        bool checkRight = negative ? (flags & 0x40) != 0 : (flags & 0x40) == 0 && (flags & 0x80) == 0;
        bool hideOutright = negative ? (flags & 0x40) == 0 && (flags & 0x80) != 0 : (flags & 0x40) != 0;
        int sum = (dx & 0xFF) + objX;
        x = (byte)sum;
        if (hideOutright) return false;
        if (checkRight) return sum <= 0xFF && sum < 0xF8;
        return sum > 0xFF;   // must wrap: a negative offset that stays right of the left edge, or an object left of the screen
    }
}

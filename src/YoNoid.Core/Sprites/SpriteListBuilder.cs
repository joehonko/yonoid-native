using YoNoid.Core.Content;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;
using YoNoid.Core.View;

namespace YoNoid.Core.Sprites;

/// <summary>
/// Builds the frame's sprite list from the object table, ported from the original's builder (bank 0, run right after
/// the game logic; rom-notes.md, "Milestone 4 research", "Sprites"). Sprite 0 is left alone (the status bar split
/// uses it). Up to two priority objects are written first, in order; the other visible objects follow, each sprite
/// placed 15 entries after the previous one and the start rotating every frame, which spreads the sprites over the
/// list differently each frame (the original's flicker when more than 8 share a line). Unused entries are hidden.
/// Sprite layouts are read from the user's ROM through the original's own pointer tables.
/// </summary>
public sealed class SpriteListBuilder(ClassicBank bank0)
{
    private const int LayoutTable = 0x8005;                    // layouts of pictures $00-$7B
    private const int LevelSetIndex = 0xA1BA, LevelSetTable = 0xA1CE;   // per-level layouts of pictures $80-$FF
    private const byte Hidden = 0xF4;

    /// <summary>
    /// Writes the sprite list. <paramref name="oam"/> is the 256-byte list (the original's $0200 page); entries the
    /// builder hides keep their other bytes, as in the original.
    /// </summary>
    public void Build(ObjectTable objects, SpriteState state, byte level, Span<byte> oam, SpriteOverride[]? topCut = null)
    {
        if (topCut != null) Array.Clear(topCut);
        var b = new Run(this, objects, state, level, topCut);
        b.Build(oam);
        EndPosition = (byte)b.End;
    }

    /// <summary>
    /// $0013 after the last <see cref="Build(ObjectTable, SpriteState, byte, Span{byte}, SpriteOverride[])"/>: 4 plus 4
    /// for every piece the builder went through. The minigame's free-slot search compares object bytes with it.
    /// </summary>
    public byte EndPosition { get; private set; }

    /// <summary>
    /// The same sprite list built from a <see cref="FrameView"/> instead of the object table: the view's entities are
    /// already in draw order, the first <see cref="SpriteOrderView.SequentialCount"/> of them written in order, the rest
    /// interleaved. Seeds and results work as in <see cref="Build(ObjectTable, SpriteState, byte, Span{byte}, SpriteOverride[])"/>;
    /// returns the new rotation ($006D).
    /// </summary>
    public byte Build(FrameView view, Span<byte> oam, SpriteOverride[]? topCut = null)
    {
        if (topCut != null) Array.Clear(topCut);
        var state = new SpriteState { Rotation = view.Order.Rotation, LevelSetOverride = view.Order.LevelSetOverride };
        var b = new Run(this, null, state, view.Level.Level, topCut);
        b.Build(view, oam);
        return state.Rotation;
    }

    private ref struct Run(SpriteListBuilder owner, ObjectTable? o, SpriteState state, byte level, SpriteOverride[]? topCut)
    {
        private int _sequentialEnd;        // end of the entries written in order ($13 / $14)
        private int _limit;
        private int _next;                 // entry being written ($0F)
        private int _budget;               // sprites left ($17)
        private bool _interleaved;         // past the priority objects ($04)
        private byte _attribute;           // last attribute byte ($06)

        public readonly int End => _sequentialEnd;

        public void Build(Span<byte> oam)
        {
            Begin();
            if ((state.FirstSlot & 0x80) == 0) DrawIfVisible(state.FirstSlot, oam);
            if ((state.SecondSlot & 0x80) == 0) DrawIfVisible(state.SecondSlot, oam);
            StartInterleaved();

            for (int slot = 0; slot < ObjectTable.Slots; slot++)
            {
                if (slot == state.FirstSlot || slot == state.SecondSlot) continue;
                DrawIfVisible(slot, oam);
            }
            HideRest(oam);
        }

        public void Build(FrameView view, Span<byte> oam)
        {
            Begin();
            var entities = view.EntitySpan;
            int sequential = view.Order.SequentialCount;
            for (int i = 0; i < sequential; i++) Draw(entities[i], oam);
            StartInterleaved();
            for (int i = sequential; i < entities.Length; i++) Draw(entities[i], oam);
            HideRest(oam);
        }

        private void Begin()
        {
            _sequentialEnd = 4;
            _next = 4;
            _budget = 0x3F;
        }

        private void StartInterleaved()
        {
            _limit = _sequentialEnd;
            _interleaved = true;
            int start = state.Rotation;
            do start = (start + 0x2C) & 0xFF; while (start < _limit);
            state.Rotation = (byte)start;
            _next = start;
        }

        private void HideRest(Span<byte> oam)
        {
            // Hide the entries not used this frame.
            int x = _next;
            for (int left = _budget; left != 0; left = (left - 1) & 0xFF)
            {
                oam[x] = Hidden;
                do x = (x + 0x3C) & 0xFF; while (x < _limit);
            }
        }

        private void DrawIfVisible(int slot, Span<byte> oam)
        {
            if (o![slot].IsVisible) Draw(o[slot].ClassicFlags, o[slot].X, o[slot].Y, o[slot].Frame, oam);
        }

        private void Draw(in EntityView e, Span<byte> oam) => Draw(e.Flags, e.X, e.Y, e.Picture, oam);

        private void Draw(byte flags, int objX, int objY, int picture, Span<byte> oam)
        {
            var rom = owner._bank0;
            byte shifted = (byte)(flags << 2);
            if (picture is >= 0x7C and < 0x80 or >= 0x100) return;   // pictures $7C-$7F are never drawn; new pictures have no pieces (drawn as whole frames)

            int index = (picture << 1) & 0xFF;
            int layout;
            if (picture < 0x80) layout = rom.ReadWord(LayoutTable + index);
            else
            {
                int set = state.LevelSetOverride != 0 ? state.LevelSetOverride : rom[LevelSetIndex + ((level - 1) & 0xFF)];
                int table = rom.ReadWord(LevelSetTable + set);
                layout = rom.ReadWord(table + index);
            }

            int y = 0;
            int count = rom[layout];
            int x = _next;
            int saved = 0, savedY = 0;
            while (true)
            {
                y++;
                int dy = rom[layout + y];
                bool reuseAttribute;
                int sy;
                bool visible;
                bool cutAtTop = false;
                if ((dy & 0x80) != 0)
                {
                    y++;
                    if (dy == 0x80)
                    {
                        // Jump to a shared sub-list; $81 comes back here.
                        saved = layout;
                        layout = rom.ReadWord(saved + y);
                        y += 2;
                        savedY = y;
                        continue;
                    }
                    if (dy == 0x81)
                    {
                        layout = saved;
                        y = savedY;
                        continue;
                    }
                    // A negative offset: halve keeping the sign; bit 0 says "same attribute as the previous sprite".
                    reuseAttribute = (dy & 1) != 0;
                    int half = (dy >> 1) | 0x80;
                    if ((shifted & 0x40) != 0) { sy = half + objY; visible = sy <= 0xFF && (sy & 0xFF) < 0xE8; }
                    else if ((shifted & 0x80) != 0) { sy = 0; visible = false; }
                    else
                    {
                        sy = half + objY;
                        visible = sy > 0xFF;
                        // No carry: the piece lies above the top edge. If part of its 16 lines is still on the picture
                        // (list value 240 or more, i.e. the top is up to 15 lines above), the option can draw that part.
                        cutAtTop = !visible && topCut != null && sy >= 0xF0;
                    }
                }
                else
                {
                    y++;
                    reuseAttribute = (dy & 1) != 0;
                    int half = dy >> 1;
                    if ((shifted & 0x40) != 0) { sy = 0; visible = false; }
                    else if ((shifted & 0x80) != 0) { sy = half + objY; visible = sy > 0xFF; }
                    else { sy = half + objY; visible = sy <= 0xFF && sy < 0xE8; }
                }

                if (!visible)
                {
                    oam[x] = Hidden;
                    int hiddenTile = rom[layout + y];
                    if (!reuseAttribute)
                    {
                        y++;
                        _attribute = rom[layout + y];
                    }
                    y++;
                    if (cutAtTop)
                    {
                        // Same X rule as a normal piece, worked out on a scratch entry; the list entry stays hidden.
                        Span<byte> entry = [0, 0, 0, 0];
                        PlaceX(rom[layout + y], flags, objX, entry);
                        if (entry[0] == 0)
                            topCut![x >> 2] = new SpriteOverride
                            {
                                Active = true, Y = sy - 256, Tile = (byte)hiddenTile,
                                Attribute = (byte)(((shifted & 0x10) << 1) | _attribute), X = entry[3],
                            };
                    }
                }
                else
                {
                    oam[x] = (byte)sy;
                    oam[x + 1] = rom[layout + y];
                    if (!reuseAttribute)
                    {
                        y++;
                        _attribute = rom[layout + y];
                    }
                    oam[x + 2] = (byte)(((shifted & 0x10) << 1) | _attribute);
                    y++;
                    int dx = rom[layout + y];
                    PlaceX(dx, flags, objX, oam.Slice(x, 4));
                }

                _sequentialEnd = (_sequentialEnd + 4) & 0xFF;
                _budget = (_budget - 1) & 0xFF;
                if (_budget == 0) break;
                if (!_interleaved) x = (x + 4) & 0xFF;
                else do x = (x + 0x3C) & 0xFF; while (x < _limit);
                count = (count - 1) & 0xFF;
                if (count == 0) break;
            }
            _next = x;
        }

        /// <summary>
        /// X of one sprite: the object's X plus a signed offset. A sprite running off either side is hidden; in some of
        /// those cases the original leaves the entry's X byte as it was, so this does too.
        /// </summary>
        private static void PlaceX(int dx, byte flags, int objX, Span<byte> entry)
        {
            bool negative = (dx & 0x80) != 0;
            bool checkRight = negative ? (flags & 0x40) != 0 : (flags & 0x40) == 0 && (flags & 0x80) == 0;
            bool hideOutright = negative ? (flags & 0x40) == 0 && (flags & 0x80) != 0 : (flags & 0x40) != 0;
            int sum = dx + objX;
            if (hideOutright)
            {
                entry[0] = Hidden;
                return;
            }
            if (checkRight)
            {
                // Must not wrap past 255 or reach 248.
                if (sum > 0xFF || sum >= 0xF8) { entry[0] = Hidden; return; }
                entry[3] = (byte)sum;
                return;
            }
            // Must wrap (a negative offset that stays right of the left edge, or an object flagged as left of the screen).
            entry[3] = (byte)sum;
            if (sum <= 0xFF) entry[0] = Hidden;
        }
    }

    private readonly ClassicBank _bank0 = bank0;
}

/// <summary>The builder's own variables (rom-notes.md): which two slots are drawn first, and the rotating start.</summary>
public sealed class SpriteState
{
    /// <summary>$008C: slot drawn first ($FF = none; 2 after a yo-yo throw).</summary>
    public byte FirstSlot = 0xFF;
    /// <summary>$007B: slot drawn second ($FF = none).</summary>
    public byte SecondSlot = 0xFF;
    /// <summary>$006D: where the interleaved part starts; moves by 44 every frame.</summary>
    public byte Rotation;
    /// <summary>$00E5: when not 0, picks the per-level layout set directly.</summary>
    public byte LevelSetOverride;
}

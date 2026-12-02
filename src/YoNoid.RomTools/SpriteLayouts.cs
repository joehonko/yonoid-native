namespace YoNoid.RomTools;

/// <summary>
/// One 8x16 piece of a sprite layout, as the ROM stores it. <see cref="Dx"/> and <see cref="Dy"/> are signed offsets from
/// the object's X and Y; <see cref="Dy"/> is in the original's sprite-list units (the sprite's top line is object Y + Dy + 1).
/// <see cref="Attribute"/> is the NES attribute byte: bits 0-1 palette slot, bit 5 behind the background, bit 6 flip X, bit 7 flip Y.
/// </summary>
public readonly record struct LayoutPiece(int Dx, int Dy, byte Tile, byte Attribute);

/// <summary>A decoded layout: its ROM address and its pieces in drawing order (the first piece is written to the list first).</summary>
public sealed record SpriteLayout(int Address, IReadOnlyList<LayoutPiece> Pieces);

/// <summary>
/// Reads the original's sprite layouts from bank 0 without running the game (rom-notes.md, "Sprites: the sprite list
/// builder"; the walk mirrors <c>SpriteListBuilder</c>). Pictures $00-$7B come from one fixed table; pictures $80-$FF
/// from a per-level set. Many entries of the set tables point into other data, so a layout is only accepted when the
/// walk stays inside program ROM, ends after its piece count and looks like a layout; otherwise a reason is given.
/// </summary>
public sealed class SpriteLayouts(PrgView bank0)
{
    private const int LayoutTable = 0x8005;                      // one word per picture $00-$7B
    private const int LevelSetIndex = 0xA1BA, LevelSetTable = 0xA1CE;   // set per level, then one word per set
    private const int MaxPieces = 48, MaxSteps = 400;

    /// <summary>The set of pictures $80-$FF for a level (<paramref name="setOverride"/> = $00E5 when not 0), as the sprite builder picks it.</summary>
    public int SetOf(int level, int setOverride) => setOverride != 0 ? setOverride : bank0[LevelSetIndex + ((level - 1) & 0xFF)];

    /// <summary>The sets the level index table names for levels 1-15.</summary>
    public IEnumerable<int> SetsOfLevels() => Enumerable.Range(1, 15).Select(l => SetOf(l, 0)).Distinct();

    public int AddressOf(bool fixedPicture, int set, int picture)
    {
        if (fixedPicture) return bank0.ReadWord(LayoutTable + ((picture << 1) & 0xFF));
        int table = bank0.ReadWord(LevelSetTable + set);
        return bank0.ReadWord(table + ((picture << 1) & 0xFF));
    }

    public SpriteLayout? Get(bool fixedPicture, int set, int picture, out string? problem)
    {
        int address;
        try { address = AddressOf(fixedPicture, set, picture); }
        catch (ArgumentOutOfRangeException) { problem = "pointer lies outside program ROM"; return null; }
        return Decode(address, out problem);
    }

    /// <summary>Decodes the layout at a CPU address, or returns null with the reason it is not a layout.</summary>
    public SpriteLayout? Decode(int address, out string? problem)
    {
        problem = null;
        try
        {
            return Walk(address, out problem);
        }
        catch (ArgumentOutOfRangeException)
        {
            problem = "walk left program ROM";
            return null;
        }
    }

    private SpriteLayout? Walk(int address, out string? problem)
    {
        problem = null;
        int layout = address;
        int count = bank0[layout];
        if (count is 0 or > MaxPieces) { problem = $"piece count {count}"; return null; }

        var pieces = new List<LayoutPiece>();
        int y = 0, saved = 0, savedY = 0;
        bool inSub = false, haveAttribute = false;
        byte attribute = 0;
        for (int steps = 0; ; steps++)
        {
            if (steps > MaxSteps) { problem = "does not end"; return null; }
            y++;
            int dy = bank0[layout + y];
            bool reuse;
            int dyOffset;
            y++;
            if ((dy & 0x80) != 0)
            {
                if (dy == 0x80)
                {
                    // Jump to a shared sub-list; the same index register keeps counting inside it ($81 comes back).
                    if (inSub) { problem = "nested sub-list"; return null; }
                    saved = layout;
                    layout = bank0.ReadWord(saved + y);
                    y += 2;
                    savedY = y;
                    inSub = true;
                    continue;
                }
                if (dy == 0x81)
                {
                    if (!inSub) { problem = "sub-list return without a call"; return null; }
                    layout = saved;
                    y = savedY;
                    inSub = false;
                    continue;
                }
                reuse = (dy & 1) != 0;
                dyOffset = ((dy >> 1) | 0x80) - 256;
            }
            else
            {
                reuse = (dy & 1) != 0;
                dyOffset = dy >> 1;
            }
            byte tile = bank0[layout + y];
            if (!reuse)
            {
                y++;
                attribute = bank0[layout + y];
                haveAttribute = true;
            }
            else if (!haveAttribute) { problem = "first piece reuses an attribute"; return null; }
            if ((attribute & 0x1C) != 0) { problem = $"attribute ${attribute:X2} has unused bits"; return null; }
            y++;
            int dx = (sbyte)bank0[layout + y];
            pieces.Add(new LayoutPiece(dx, dyOffset, tile, attribute));
            if (--count == 0) break;
        }
        return new SpriteLayout(address, pieces);
    }
}

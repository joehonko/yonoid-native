namespace YoNoid.RomTools;

/// <summary>
/// What the original's screen set-up reads from a screen's descriptor (rom-notes.md; the offsets follow the classic
/// <c>GameFlow.SetUpScreen</c>). Levels, the title, the map, the contest, the story and the ending are all "screens".
/// The first scroll fields mean different things for horizontal and vertical screens, see <see cref="Vertical"/>.
/// </summary>
public sealed record ScreenDescriptor
{
    public int Screen { get; init; }
    /// <summary>PRG bank holding the screen's map, block tables and object data.</summary>
    public int Bank { get; init; }
    /// <summary>CPU address of the descriptor inside <see cref="Bank"/>.</summary>
    public int Address { get; init; }
    /// <summary>The map: block numbers, column by column (7 blocks per column; 8 per row for vertical screens).</summary>
    public int MapPointer { get; init; }
    /// <summary>One byte per block: four 2-bit palette numbers, one per 2x2 tile quadrant.</summary>
    public int BlockColours { get; init; }
    /// <summary>16 tile numbers per block (4x4 tiles, row by row).</summary>
    public int BlockGraphics { get; init; }
    public int TriggerTable { get; init; }
    public int ObjectList { get; init; }
    public int SecondObjectList { get; init; }
    public byte Nametable { get; init; }
    /// <summary>Tiles in [<see cref="SolidFrom"/>, <see cref="SolidBefore"/>) are solid for the feet; <see cref="SolidFromInAir"/> is the lower bound for the ahead probe in the air.</summary>
    public byte SolidFrom { get; init; }
    public byte SolidFromInAir { get; init; }
    public byte SolidBefore { get; init; }
    /// <summary>The layout byte: bit 7 = vertical screen, bit 6 = camera mode 1 (12 more scroll steps).</summary>
    public byte Layout { get; init; }
    public bool Vertical => (Layout & 0x80) != 0;
    public bool CameraModeOne => (Layout & 0x40) != 0;
    /// <summary>Horizontal: column at the start (right edge column - 4 is where streaming begins); vertical: right column.</summary>
    public byte StartColumn { get; init; }
    public byte ColumnStep { get; init; }
    /// <summary>Horizontal: last page the camera may scroll into; vertical: last vertical page.</summary>
    public byte PageLimit { get; init; }
    /// <summary>Starting scroll page (horizontal: X page; vertical: Y page).</summary>
    public byte StartPage { get; init; }
    /// <summary>Starting fine scroll (horizontal: X; vertical: Y).</summary>
    public byte StartFine { get; init; }
    /// <summary>Selects a pair of CHR banks (see <see cref="ScreenDescriptors.ChrBanks"/>); bits 7 and 6 also set world flags.</summary>
    public byte Chr { get; init; }
    /// <summary>Line of the sprite-0 split (status bar); 0 = no split.</summary>
    public byte SplitLine { get; init; }
    /// <summary>Screen palette number; bit 7 = fade in from black. $77 and $66 mean the palette is chosen at run time.</summary>
    public byte PaletteNumber { get; init; }
    public byte StartingObjects { get; init; }
    public byte Music { get; init; }
}

/// <summary>Reads screen descriptors and the tables that point to them (all from the user's ROM).</summary>
public sealed class ScreenDescriptors(ObjectTables tables)
{
    private const int ScreenBankTable = 0xF047;   // fixed bank: per screen a PRG bank and a descriptor index
    private const int LevelScreenTable = 0xDCA4;  // fixed bank: screen of each level (level 15 has none: the ending trigger)
    private const int ChrPairTable = 0xB099;      // bank 6: per CHR byte a pointer to (sprite bank, background bank)

    /// <summary>Screens 0-30 exist; 21 is invalid (level 15's slot).</summary>
    public const int ScreenCount = 31;

    /// <summary>The screen of a level (1-14), or null when the table has none.</summary>
    public int? ScreenOfLevel(int level)
    {
        if (level is < 1 or > 15) return null;
        int screen = tables.Fixed(LevelScreenTable + level - 1);
        return IsValid(screen) ? screen : null;
    }

    public bool IsValid(int screen) => screen is >= 0 and < ScreenCount && tables.Fixed(ScreenBankTable + screen * 2) <= 7;

    public ScreenDescriptor Read(int screen)
    {
        if (!IsValid(screen)) throw new ArgumentException($"Screen {screen} has no descriptor.", nameof(screen));
        int bank = tables.Fixed(ScreenBankTable + screen * 2);
        int address = tables.InBankWord(bank, 0x8005 + tables.Fixed(ScreenBankTable + 1 + screen * 2) * 2);
        byte D(int i) => tables.InBank(bank, address + i);
        int Word(int i) => D(i) | D(i + 1) << 8;
        return new ScreenDescriptor
        {
            Screen = screen, Bank = bank, Address = address,
            MapPointer = Word(0), BlockColours = Word(2), BlockGraphics = Word(4),
            TriggerTable = Word(6), ObjectList = Word(10), SecondObjectList = Word(12),
            Nametable = D(14), SolidFrom = D(15), SolidFromInAir = D(16), SolidBefore = D(17),
            Layout = D(18), StartColumn = D(19), ColumnStep = D(20), PageLimit = D(21), StartPage = D(22), StartFine = D(23),
            Chr = D(24), SplitLine = D(25), PaletteNumber = D(26), StartingObjects = D(27), Music = D(28),
        };
    }

    /// <summary>The sprite and background CHR banks a CHR byte selects; null means the screen leaves that bank as it was.</summary>
    public (int? Sprite, int? Background) ChrBanks(byte chr)
    {
        int set = tables.ScreenWord(ChrPairTable + ((chr << 1) & 0x7F));
        int sprite = tables.Screen(set), background = tables.Screen(set + 1);
        return (sprite == 0xFF ? null : sprite, background == 0xFF ? null : background);
    }

    /// <summary>The sprite CHR bank the contest of a level uses (it sets this after the screen: a row from a level table, then a bank).</summary>
    public int ContestSpriteBank(int level) => tables.Fixed(0xE5D0 + tables.Fixed(0xE59D + level));
}

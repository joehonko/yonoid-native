namespace YoNoid.RomTools;

/// <summary>
/// The per-kind property tables and the object scripts that the original's object code (PRG bank 1) reads, accessed
/// in the user's ROM at runtime (nothing copied into the repo). Every table is indexed by the object kind ($0670).
/// Locations and meanings: rom-notes.md, "Milestone 5 research".
/// </summary>
public sealed class ObjectTables
{
    public const int Bank = 1;

    private readonly NesRom _rom;
    private readonly PrgView _prg, _screens;

    public ObjectTables(NesRom rom)
    {
        _rom = rom;
        _prg = new PrgView(rom, Bank);
        _screens = new PrgView(rom, ScreenBank);
    }

    /// <summary>PRG bank 6 holds the screen-update jobs, their data, the palettes and the screen layouts.</summary>
    public const int ScreenBank = 6;

    /// <summary>Reads a byte with any PRG bank mapped at $8000 (the current screen's data bank).</summary>
    public byte InBank(int bank, int cpuAddress) => (_banks[bank] ??= new PrgView(_rom, bank)).Read(cpuAddress);

    /// <summary>A little-endian word with any PRG bank mapped at $8000.</summary>
    public int InBankWord(int bank, int cpuAddress) => InBank(bank, cpuAddress) | InBank(bank, cpuAddress + 1) << 8;

    /// <summary>A byte of the fixed bank ($C000-$FFFF): the game-flow tables.</summary>
    public byte Fixed(int cpuAddress) => cpuAddress >= 0xC000 ? _prg.Read(cpuAddress) : throw new ArgumentOutOfRangeException(nameof(cpuAddress));

    /// <summary>A little-endian word of bank 6.</summary>
    public int ScreenWord(int cpuAddress) => Screen(cpuAddress) | Screen(cpuAddress + 1) << 8;

    private readonly PrgView?[] _banks = new PrgView?[8];

    /// <summary>Reads a byte with bank 6 mapped at $8000 (screen jobs and their data).</summary>
    public byte Screen(int cpuAddress) => _screens.Read(cpuAddress);

    /// <summary>Reads any byte of bank 1 / the fixed bank (scripts, paths, level object data).</summary>
    public byte this[int cpuAddress] => _prg.Read(cpuAddress);

    public int Word(int cpuAddress) => _prg.ReadWord(cpuAddress);

    /// <summary>Script number an object starts with ($0640 at set-up).</summary>
    public byte StartScript(int kind) => _prg[0x8D92 + kind];
    /// <summary>Script an object switches to when it is defeated.</summary>
    public byte DefeatScript(int kind) => _prg[0x8E50 + kind];
    /// <summary>Points for defeating or collecting it (see the score routine).</summary>
    public byte Score(int kind) => _prg[0x98C3 + kind];
    /// <summary>Property bits (bit 2: survives scrolling back; bit 3: spawn condition; bit 5: harmless / not hit; bit 6: no side push; low bits: sprite attributes).</summary>
    public byte Properties(int kind) => _prg[0x9981 + kind];
    /// <summary>Picture number at set-up ($0630).</summary>
    public byte Picture(int kind) => _prg[0x9A3F + kind];
    /// <summary>Animation: frames between picture changes ($06C0; bit 7 = four-picture cycle; $FF = no animation).</summary>
    public byte Animation(int kind) => _prg[0x9AFD + kind];
    /// <summary>Hits it takes / item type ($06B0; $E0-$FF = pick-up items).</summary>
    public byte Toughness(int kind) => _prg[0x9BBB + kind];
    /// <summary>Half width for contacts (and the probe offset).</summary>
    public byte HalfWidth(int kind) => _prg[0x9C79 + kind];
    /// <summary>Height for contacts.</summary>
    public byte Height(int kind) => _prg[0x9D37 + kind];
    /// <summary>Half width of the top the player can stand on.</summary>
    public byte TopHalfWidth(int kind) => _prg[0x9DF5 + kind];
    /// <summary>Reaction to the player coming near: script to switch to (bits 0-5) and the test (bits 6-7).</summary>
    public byte Nearby(int kind) => _prg[0x9EB3 + kind];
    /// <summary>Horizontal distance for the "near" test; also a script for blocked objects.</summary>
    public byte NearbyX(int kind) => _prg[0xA011 + kind];
    /// <summary>Vertical distance for the "near" test ($FF / $FE: blocked-object rules).</summary>
    public byte NearbyY(int kind) => _prg[0xA0CF + kind];

    /// <summary>Address of the first byte of a script (two pointer tables: scripts 0-127 and 128-255).</summary>
    public int ScriptAddress(int script) => script < 0x80 ? Word(0x8F0E + script * 2) : Word(0x900E + (script - 0x80) * 2);

    /// <summary>Address of a movement path used by the path-following mode.</summary>
    public int PathAddress(int path) => Word(0xA18D + (byte)(path * 2));
}

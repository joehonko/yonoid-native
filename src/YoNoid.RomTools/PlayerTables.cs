namespace YoNoid.RomTools;

/// <summary>
/// Small lookup tables the player's routines use, read from the user's ROM at runtime so that no table copied from
/// the ROM lives in the repo (CLAUDE.md, "ROM and copyright hygiene"). Locations: rom-notes.md, "Milestone 4 research".
/// All are in the fixed bank (bank 7, CPU $C000-$FFFF).
/// </summary>
public sealed class PlayerTables
{
    private const int FixedBank = 7;

    // CPU addresses of the tables.
    private const int StandFramesAt = 0xD044, FallFramesAt = 0xD04C, JumpFramesAt = 0xD054, WalkFramesAt = 0xD05C;
    private const int FallOutYAt = 0xD068, SlopeThresholdsAt = 0xC8BF;
    private const int ScrollRightFromAt = 0xD365, ScrollLeftBelowAt = 0xD367, ScrollDownFromAt = 0xD369, ScrollUpBelowAt = 0xD36B;

    // The yo-yo's tables are in PRG bank 3 (mapped at $8000-$BFFF when its code runs).
    private const int YoyoBank = 3, YoyoFramesAt = 0xB442, YoyoReachAt = 0xB44E;

    /// <summary>Levels the fall-out table is read for (the original indexes it by level number without a bound).</summary>
    public const int LevelCount = 32;

    /// <summary>Player pictures by pose (0 normal, 1 yo-yo out, 3 idle, 7 landing; others: other levels' states).</summary>
    public byte[] StandFrames { get; }
    public byte[] FallFrames { get; }
    public byte[] JumpFrames { get; }

    /// <summary>The 4 walking pictures, then the same 4 with the yo-yo out.</summary>
    public byte[] WalkFrames { get; }

    /// <summary>Per level number: the screen Y from which a fall ends the life (into water or a pit).</summary>
    public byte[] FallOutY { get; }

    /// <summary>Dead-zone edges for the two camera modes: scroll right at or past, scroll left below, scroll down at or past, scroll up below.</summary>
    public byte[] ScrollRightFrom { get; }
    public byte[] ScrollLeftBelow { get; }
    public byte[] ScrollDownFrom { get; }
    public byte[] ScrollUpBelow { get; }

    /// <summary>Yo-yo picture at the throw: right, left, then right and left with the long-string power-up.</summary>
    public byte[] YoyoFrames { get; }

    /// <summary>Slope tiles: five ascending tile thresholds for each of levels 5, 13 and 3 (rom-notes, "Milestone 6 research").</summary>
    public byte[] SlopeThresholds { get; }

    public byte SlopeThreshold(int i) => SlopeThresholds[i];

    /// <summary>Yo-yo reach in pixels: normal, long-string power-up.</summary>
    public byte[] YoyoReach { get; }

    private PlayerTables(ReadOnlyMemory<byte> file)
    {
        byte[] Read(int cpuAddress, int count) =>
            file.Span.Slice(Mmc1Banks.PrgFileOffset(FixedBank, cpuAddress - 0xC000), count).ToArray();

        StandFrames = Read(StandFramesAt, 8);
        FallFrames = Read(FallFramesAt, 8);
        JumpFrames = Read(JumpFramesAt, 8);
        WalkFrames = Read(WalkFramesAt, 8);
        FallOutY = Read(FallOutYAt, LevelCount);
        ScrollRightFrom = Read(ScrollRightFromAt, 2);
        ScrollLeftBelow = Read(ScrollLeftBelowAt, 2);
        ScrollDownFrom = Read(ScrollDownFromAt, 2);
        ScrollUpBelow = Read(ScrollUpBelowAt, 2);
        SlopeThresholds = Read(SlopeThresholdsAt, 15);
        YoyoFrames = file.Span.Slice(Mmc1Banks.PrgFileOffset(YoyoBank, YoyoFramesAt - 0x8000), 4).ToArray();
        YoyoReach = file.Span.Slice(Mmc1Banks.PrgFileOffset(YoyoBank, YoyoReachAt - 0x8000), 2).ToArray();
    }

    public static PlayerTables Load(NesRom rom) => new(rom.File);
}

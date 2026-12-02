using YoNoid.Core.Player;
using YoNoid.Core.Audio;

namespace YoNoid.Core.Objects;

/// <summary>
/// The variables of the original's object system that are not in the object table (the per-slot bytes of other RAM
/// pages live on <see cref="Player.GameObject"/>): the spawner's column counters, the movement paths, the level
/// timer and the status bar requests (rom-notes.md, "Milestone 5 research"). Bytes stay bytes so the original's 8-bit arithmetic carries over.
/// </summary>
public sealed class WorldState
{
    public const int Slots = 16;

    /// <summary>$0773-$0781: object list entries that were collected or defeated for good (0 = free entry).</summary>
    public byte[] Gone { get; } = new byte[15];

    // Spawning (fixed bank, run by the scroll code every 8 px).
    /// <summary>$0097 / $0099: level column (32 px) at the right / left spawning edge; $0082 bits 7 / 6 are their 9th bits.</summary>
    public byte RightColumn, LeftColumn, ColumnHigh;
    /// <summary>$0098: 8 px steps inside the current 32 px column (0-3).</summary>
    public byte ColumnStep;
    /// <summary>$008A/$008B: address of the level's column trigger table (minus one).</summary>
    public ushort TriggerTable;
    /// <summary>$009A/$009B and $009C/$009D: address of the level's object list, and of the second list used when $0706 is set.</summary>
    public ushort ObjectList, SecondObjectList;
    /// <summary>$0706: use the second object list.</summary>
    public byte UseSecondList;
    /// <summary>$00C0 / $0081: the camera's current 32 px column and the furthest one reached (kinds with property bit 3 appear only at the furthest).</summary>
    public byte CameraColumn, FurthestColumn;
    /// <summary>$00BE / $00BF: the player's page and 32 px column inside it (from the column tracking).</summary>
    public byte PlayerPage, PlayerColumnInPage;

    // Paths (objects in path mode emit other objects along a list of bytes).
    /// <summary>$007C/$007D and $007E/$007F: read position of the two paths (see <see cref="PathPointer"/>).</summary>
    public PathPointer PathA, PathB;

    // Contacts, items, status.
    /// <summary>$007B: slot of the kind $0D object (drawn early in the sprite list).</summary>
    public byte SecondSpriteSlot;
    /// <summary>$00D3: world flags (bit 6: scroll everything incl. the player; bit 3: scroll objects up 1 px; bit 4: cleared by kind $6D leaving; others: other levels).</summary>
    public byte WorldFlags;
    /// <summary>$00D4: more flags (bit 7 / 6: standing-on rules; bit 6 and 3 set by items).</summary>
    public byte ItemFlags;
    /// <summary>$00DB: power-up time left.</summary>
    public byte PowerTime;
    /// <summary>$00D7: magic power selected ($80, $40, $20 or $10; 0 = none).</summary>
    public Powers Magic;
    /// <summary>$00DD: scrolls collected (0-20).</summary>
    public byte Scrolls;
    /// <summary>$00E2: frames until the timer's next tick (counts down, ticks every 64).</summary>
    public byte TimerTick;
    /// <summary>N13: the part of the level being played: 0 = its own map, 1 = behind its area change to a horizontal part (level 9's second stretch). Not the original's RAM.</summary>
    public byte AreaPart;
    /// <summary>$07D0-$07D8: the timer's two tile rows, each a count (3) and three digit tiles ($07D0 count, $07D1-$07D3 top halves, $07D4 count, $07D5-$07D7 bottom halves; $07D8 is written by the time-out blink). Index = address - $07D0.</summary>
    public byte[] TimerTiles { get; } = new byte[9];
    /// <summary>$04B0-$04EF: the status bar's tile buffer (lives at $04B1-$04B5, scroll meter from $04BA / $04C0, score from $04D9 / $04E0, next extra life at $04E9). Index = address - $04B0.</summary>
    public byte[] StatusTiles { get; } = new byte[0x40];
    public const int StatusTilesAt = 0x04B0;

    /// <summary>Lives left as a number (the two digits of <see cref="StatusTiles"/>; -1 if they are not digits).</summary>
    public int Lives => Digits(StatusTiles, StatusBar.LivesOnes - 1, 2);
    /// <summary>The score as a number (five digits).</summary>
    public int Score => Digits(StatusTiles, StatusBar.ScoreTop + 1, 5);
    /// <summary>The level timer as displayed (three digits).</summary>
    public int Timer => Digits(TimerTiles, 1, 3);

    /// <summary>The number in <paramref name="count"/> digit tiles ($30-$39) from <paramref name="at"/>, or -1.</summary>
    public static int Digits(byte[] tiles, int at, int count)
    {
        int value = 0;
        for (int i = 0; i < count; i++)
        {
            int d = tiles[at + i] - 0x30;
            if (d is < 0 or > 9) return -1;
            value = value * 10 + d;
        }
        return value;
    }
    /// <summary>
    /// $0730-$073B: the level-clear tally's number (two tile rows: a count then digit tiles; $0731-$0733 top halves,
    /// $0737-$0739 bottom halves), set at a new game and by the pizza contest, counted into the score at a level end.
    /// Index = address - $0730.
    /// </summary>
    public byte[] TallyTiles { get; } = new byte[12];
    /// <summary>$03F0-$03F5: the magic icon's two tile rows, each a count (2) and two tiles. Index = address - $03F0.</summary>
    public byte[] MagicIcon { get; } = new byte[6];
    /// <summary>$00B6: status bar redraw requests (bit 5 timer, 6 score, 7 scroll meter, 4 lives, 3 magic) and sounds.</summary>
    public byte StatusRequests;
    /// <summary>$00E3: item counter bits (other items).</summary>
    public byte ItemCounter;
    /// <summary>$00AA: index into the stun lengths (an item resets it).</summary>
    public byte StunLength;
    /// <summary>$00FC: cleared when a low slot leaves the screen.</summary>
    public byte LowSlotGone;

    /// <summary>Status bar redraw jobs started (job numbers of the fixed bank's video job list; drawn in step 5).</summary>
    public List<byte> StatusJobs { get; } = [];

    /// <summary>$0321: the level's music number (restarted when a magic ends).</summary>
    public byte Music;

    /// <summary>The sound engine that gets the game's sound requests; null in tests that do not need it.</summary>
    public SoundEngine? Audio { get; set; }

    /// <summary>The sounds requested since the host last cleared the list (kept for diagnostics).</summary>
    public List<byte> Sounds { get; } = [];

    /// <summary>The game asks for a sound (a number; 0 stops everything, music numbers start songs). The engine reacts at once.</summary>
    public void Request(byte id)
    {
        Sounds.Add(id);
        Audio?.Request(id);
    }
}

/// <summary>
/// Positions in <see cref="WorldState.StatusTiles"/> (the status bar's buffer, $04B0-$04EF). The original counts lives,
/// score and the extra-life target directly in these digit tiles (top row $30-$39, bottom row $40-$49, each row led by
/// a tile count), so they are the counters themselves; <see cref="WorldState.Lives"/> and <see cref="WorldState.Score"/>
/// read them as numbers.
/// </summary>
public static class StatusBar
{
    /// <summary>Lives: ones digit of the top row ($04B2; tens before it) and of the bottom row ($04B5).</summary>
    public const int LivesOnes = 0x02, LivesOnesBottom = 0x05;
    /// <summary>The scroll meter's two rows (a count, then five tiles: $2D empty, $2E half, $2F full).</summary>
    public const int MeterFirstRow = 0x0A, MeterSecondRow = 0x10;
    /// <summary>Both meter rows with their counts (12 bytes).</summary>
    public const int MeterRowsLength = 0x0C;
    /// <summary>The title's third menu line ("continue"): a count, then its tile.</summary>
    public const int ContinueLine = 0x16;
    /// <summary>(classic) bookkeeping bytes the level set-up resets ($04D2-$04D8); purpose not traced.</summary>
    public const int BookkeepingFirst = 0x22, BookkeepingLast = 0x26, BookkeepingCount = 0x27, BookkeepingFlag = 0x28;
    /// <summary>The score's rows: a count, then five digits; top row and bottom row.</summary>
    public const int ScoreTop = 0x29, ScoreBottom = 0x30;
    /// <summary>The score's thousands digit (top row).</summary>
    public const int ScoreThousands = ScoreTop + 2;
    /// <summary>Both score rows and the extra-life target (18 bytes from <see cref="ScoreTop"/>).</summary>
    public const int ScoreRowsLength = 0x12;
    /// <summary>The next extra life: when the thousands digit reaches <see cref="ExtraLifeTarget"/> (its tens byte stays $30).</summary>
    public const int ExtraLifeTargetTens = 0x38, ExtraLifeTarget = 0x39;
}

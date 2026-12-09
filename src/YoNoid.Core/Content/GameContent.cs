namespace YoNoid.Core.Content;

/// <summary>
/// Everything the play logic needs to know about the game's content: object kinds, their scripts and paths, the
/// screens (levels and scenes) with their maps, and the small game and player tables. Plain data with no ROM and no
/// framework (decision 0007): the converter builds it from the user's ROM, packs store it, layers extend it.
/// Classic numbers are identities: kind $05 is <c>Kinds[5]</c>, script $3A is <c>Scripts[0x3A]</c>.
/// </summary>
public sealed class GameContent
{
    /// <summary>Object kinds by id (the original's 190 kinds are $00-$BD).</summary>
    public required KindDef[] Kinds { get; init; }

    /// <summary>Object scripts by id; null where no reachable script has that number.</summary>
    public required ScriptDef?[] Scripts { get; init; }

    /// <summary>Emitter paths by id; null where none is used.</summary>
    public required PathDef?[] Paths { get; init; }

    /// <summary>Screens by number (levels and scenes: 0 title, 1 map, 7-20 levels 1-14 ...); null where none exists.</summary>
    public required ScreenDef?[] Screens { get; init; }

    public required ObjectData Objects { get; init; }
    public CommonIds Common { get; init; } = new();
    public required GameTables Game { get; init; }
    public required PlayerData Player { get; init; }

    /// <summary>The screens' and scenes' data (N20).</summary>
    public required ScreenJobs Jobs { get; init; }
    public required ColourData Colours { get; init; }
    /// <summary>The text box's messages by number; null where the original has none.</summary>
    public required MessageDef?[] Messages { get; init; }
    public required DemoData Demos { get; init; }
    public required SceneTables Scenes { get; init; }
    public required ContestData Contest { get; init; }
    public required MinigameData Minigame { get; init; }
    public required SoundData Sound { get; init; }

    /// <summary>The starting-object lists (screen set-up) by list number.</summary>
    public required Dictionary<int, StartObject[]> StartObjects { get; init; }

    /// <summary>
    /// New content's pictures ($100 and up, decision 0007) by the id of their group of four: the group's name. Picture
    /// id + n shows the pack image <c>name.n</c> (bit 0 the animation phase, bit 1 facing right).
    /// </summary>
    public Dictionary<int, string> PictureNames { get; init; } = [];

    /// <summary>
    /// Extra restart points (N13, decision 0012; used only with the checkpoints rule), in the order a level reaches them.
    /// Empty when the pack has none.
    /// </summary>
    public IReadOnlyList<CheckpointDef> Checkpoints { get; init; } = [];

    /// <summary>The pack image name of a new picture ($100 and up), or null.</summary>
    public string? PictureName(int picture) =>
        picture >= 0x100 && PictureNames.TryGetValue(picture & ~3, out var name) ? $"{name}.{picture & 3}" : null;
}

/// <summary>
/// One object kind: the values the original keeps in one-byte tables per kind (rom-notes, "The object system").
/// </summary>
public sealed record KindDef
{
    public int Id { get; init; }
    /// <summary>New content's name (<c>enemy.hopper</c>); null for the original's kinds.</summary>
    public string? Name { get; init; }
    /// <summary>Script the object starts with.</summary>
    public int StartScript { get; init; }
    /// <summary>Script it switches to when defeated.</summary>
    public int DefeatScript { get; init; }
    /// <summary>Points for defeating or collecting it (score digits; $FF = 1000).</summary>
    public byte Score { get; init; }
    /// <summary>Property bits: 2 survives scrolling back, 3 only at the furthest column, 5 harmless, 6 no side push; the bits of $93 start the attributes.</summary>
    public byte Properties { get; init; }
    /// <summary>Starting picture.</summary>
    public int Picture { get; init; }
    /// <summary>Frames between picture changes; bit 7 = four-picture cycle; $FF = no animation.</summary>
    public byte Animation { get; init; }
    /// <summary>Hits it takes, or the item type ($E0 and up).</summary>
    public byte Toughness { get; init; }
    /// <summary>Half width of its contact box (also the probe offset ahead).</summary>
    public byte HalfWidth { get; init; }
    public byte Height { get; init; }
    /// <summary>Half width of the top the player can stand on.</summary>
    public byte TopHalfWidth { get; init; }
    /// <summary>Reaction to the player coming near: script in bits 0-5, test in bits 6-7 (0 = none).</summary>
    public byte Nearby { get; init; }
    /// <summary>Horizontal distance of the "near" test; with <see cref="NearbyY"/> $FE/$FF the script to switch to when blocked.</summary>
    public byte NearbyX { get; init; }
    /// <summary>Vertical distance of the "near" test; $FF / $FE = switch to <see cref="NearbyX"/> when blocked.</summary>
    public byte NearbyY { get; init; }
    /// <summary>Behaviour the original ties to the kind's number.</summary>
    public KindRules Rules { get; init; }
    /// <summary>What a drop with kind $FF leaves for this kind (kinds $A0-$A5, $AA-$AD); null keeps $FF.</summary>
    public int? DropKind { get; init; }
    /// <summary>The kind a <see cref="KindRules.Follower"/> follows.</summary>
    public int? PartnerKind { get; init; }
}

/// <summary>An object script: the command bytes from its start (rom-notes N7, "script commands").</summary>
public sealed record ScriptDef
{
    public int Id { get; init; }
    /// <summary>New content's name; null for the original's scripts.</summary>
    public string? Name { get; init; }
    /// <summary>The bytes from position 0 up to the last one any run can read.</summary>
    public required byte[] Bytes { get; init; }
    /// <summary>The original's address of byte 0 (for the classic adapter only; 0 for new scripts).</summary>
    public int ClassicAddress { get; init; }
    public ScriptRules Rules { get; init; }
}

/// <summary>An emitter path (rom-notes N7, "path commands"); byte 0 is the first one read.</summary>
public sealed record PathDef
{
    public int Id { get; init; }
    public required byte[] Bytes { get; init; }
    /// <summary>The original's pointer value at the path's start (one byte before byte 0; classic adapter only).</summary>
    public int ClassicAddress { get; init; }
}

/// <summary>Small tables the object code reads besides the kind tables (bank 1).</summary>
public sealed record ObjectData
{
    /// <summary>Directions for aiming at the player, by the octant and steepness index (16 entries).</summary>
    public required byte[] AimDirections { get; init; }
    /// <summary>Kind $43's random drops (4 entries).</summary>
    public required byte[] RandomDrops { get; init; }
    /// <summary>Yo-yo hit box half width and half height: normal, long string.</summary>
    public required byte[] YoyoBoxWidth { get; init; }
    public required byte[] YoyoBoxHeight { get; init; }
    /// <summary>How far right / left of the player's X his feet reach when standing on an object.</summary>
    public byte StandReachRight { get; init; }
    public byte StandReachLeft { get; init; }
    /// <summary>The two 8-tile rows the timer blinks between after a time-out.</summary>
    public required byte[] TimerBlinkA { get; init; }
    public required byte[] TimerBlinkB { get; init; }
    /// <summary>The helper power-up (bank 3), per pass: lowest Y, the Y below which it moves on, the step sideways, and its column (low byte of the column's video address).</summary>
    public required byte[] HelperLowest { get; init; }
    public required byte[] HelperPassTop { get; init; }
    public required byte[] HelperStep { get; init; }
    public required byte[] HelperColumns { get; init; }
}

/// <summary>Per-level tables of the game flow (fixed bank), indexed by level number - 1 unless noted.</summary>
public sealed record GameTables
{
    /// <summary>Screen of each level 1-15 (level 15's entry is not a valid screen: the ending).</summary>
    public required byte[] LevelScreens { get; init; }
    /// <summary>Timer start (top two digits) per level.</summary>
    public required byte[] Timers { get; init; }
    /// <summary>The player's place on the town map per level.</summary>
    public required byte[] MapX { get; init; }
    public required byte[] MapY { get; init; }
    /// <summary>Checkpoint page, indexed by the level number itself ($FF = none).</summary>
    public required byte[] CheckpointPages { get; init; }
    /// <summary>Crush-death pictures (two per step: right, left) and step lengths.</summary>
    public required byte[] CrushPictures { get; init; }
    public required byte[] CrushDelays { get; init; }
    /// <summary>
    /// Per level 1-15: the classic level whose special code the level uses (slopes, hazards, swimming, handlers ...;
    /// decision 0007). The original levels use their own number; numbers outside the table use themselves.
    /// </summary>
    public required byte[] LevelRules { get; init; }

    public int RulesOf(int level) => level >= 1 && level <= LevelRules.Length ? LevelRules[level - 1] : level;

    /// <summary>The area changes of levels 6 and 9 (rom-notes, classic "Milestone 7 steps 4-7").</summary>
    public required AreaWarp ToHorizontal { get; init; }
    public required AreaWarp ToVertical { get; init; }
}

/// <summary>
/// An area change: when the camera's map pointer equals <see cref="Source"/> near a page edge, it moves to
/// <see cref="Destination"/> (the original's addresses in the level's bank); the horizontal one also sets the left
/// spawning column and the page limit.
/// </summary>
public sealed record AreaWarp(int Bank, int Source, int Destination, byte Column, byte PageLimit);

/// <summary>The player's tables (fixed bank and bank 3; rom-notes, "Milestone 4 research").</summary>
public sealed record PlayerData
{
    public required byte[] StandFrames { get; init; }
    public required byte[] FallFrames { get; init; }
    public required byte[] JumpFrames { get; init; }
    /// <summary>The 4 walking pictures, then the same 4 with the yo-yo out.</summary>
    public required byte[] WalkFrames { get; init; }
    /// <summary>Per level number: the screen Y from which a fall ends the life.</summary>
    public required byte[] FallOutY { get; init; }
    public required byte[] ScrollRightFrom { get; init; }
    public required byte[] ScrollLeftBelow { get; init; }
    public required byte[] ScrollDownFrom { get; init; }
    public required byte[] ScrollUpBelow { get; init; }
    /// <summary>Five ascending slope tile thresholds for each of levels 5, 13 and 3.</summary>
    public required byte[] SlopeThresholds { get; init; }
    public required byte[] YoyoFrames { get; init; }
    public required byte[] YoyoReach { get; init; }
}

/// <summary>One entry of a starting-object list: an object placed by the screen set-up.</summary>
public readonly record struct StartObject(byte Slot, byte X, byte Y, byte Picture, byte Flags);

/// <summary>
/// A run of the original's bytes in a screen's bank, kept with its address so that code which walks a pointer
/// through it (the map streamer, the spawner) reads exactly what the original reads, edges included.
/// </summary>
public sealed record ByteWindow(int Address, byte[] Bytes)
{
    public int End => Address + Bytes.Length;
    public bool Contains(int address) => address >= Address && address < End;

    public byte this[int address] => Contains(address)
        ? Bytes[address - Address]
        : throw new ArgumentOutOfRangeException(nameof(address), $"${address:X4} is outside the window ${Address:X4}-${End - 1:X4}");
}

/// <summary>
/// A screen as the set-up reads it (rom-notes N2, "screen descriptor layout"): levels and scenes alike. The map,
/// block tables, trigger table and object list are windows of the original's bytes (see <see cref="ByteWindow"/>).
/// </summary>
public sealed record ScreenDef
{
    public int Number { get; init; }
    /// <summary>The original's PRG bank of the screen's data (classic adapter and the state's bank byte).</summary>
    public int Bank { get; init; }
    /// <summary>The original's address of the descriptor.</summary>
    public int DescriptorAddress { get; init; }

    public int MapPointer { get; init; }
    public int BlockColoursPointer { get; init; }
    public int BlockGraphicsPointer { get; init; }
    public int TriggerTablePointer { get; init; }
    public int SecondTriggerTablePointer { get; init; }
    public int ObjectListPointer { get; init; }
    public int SecondObjectListPointer { get; init; }
    public byte Nametable { get; init; }
    public byte SolidFrom { get; init; }
    public byte SolidFromInAir { get; init; }
    public byte SolidBefore { get; init; }
    /// <summary>Bit 7 vertical, bit 6 camera mode 1.</summary>
    public byte Layout { get; init; }
    /// <summary>The five scroll set-up bytes (descriptor offsets 19-23).</summary>
    public required byte[] Scroll { get; init; }
    public byte Chr { get; init; }
    public byte SplitLine { get; init; }
    public byte PaletteNumber { get; init; }
    public byte StartingObjects { get; init; }
    public byte Music { get; init; }
    /// <summary>The bytes the unused checkpoint would read (descriptor offsets $1D-$21; rom-notes N7).</summary>
    public required byte[] Checkpoint { get; init; }

    /// <summary>The bytes around the map that the streamer can read.</summary>
    public required ByteWindow Map { get; init; }
    public required ByteWindow BlockColours { get; init; }
    public required ByteWindow BlockGraphics { get; init; }
    /// <summary>The trigger table as the spawner indexes it (pointer + 9th bit + column: 512 bytes).</summary>
    public required ByteWindow Triggers { get; init; }
    /// <summary>The object list as the spawner indexes it (entry x 2, wrapping in a byte: 256 bytes).</summary>
    public required ByteWindow ObjectList { get; init; }
    /// <summary>Map areas an area change moves to (levels 6 and 9), as the screen's bank holds them.</summary>
    public ByteWindow[] WarpMaps { get; init; } = [];

    /// <summary>
    /// A byte of the screen's data by the original's address in its bank: the map streamer and the spawner walk their
    /// pointers through these windows. A read outside every window throws (the content lacks what the original reads).
    /// </summary>
    public byte Read(int address)
    {
        if (Map.Contains(address)) return Map[address];
        if (BlockGraphics.Contains(address)) return BlockGraphics[address];
        if (BlockColours.Contains(address)) return BlockColours[address];
        if (Triggers.Contains(address)) return Triggers[address];
        if (ObjectList.Contains(address)) return ObjectList[address];
        foreach (var w in WarpMaps)
            if (w.Contains(address)) return w[address];
        throw new ArgumentOutOfRangeException(nameof(address), $"Screen {Number} has no data at ${address:X4}.");
    }

    public bool Vertical => (Layout & 0x80) != 0;
}

/// <summary>
/// One restart point of a level (N13, decision 0012): with the checkpoints rule on, a life lost after passing it starts
/// the level again there. Passing it means the camera reached <see cref="Camera"/> in that part of the level.
/// </summary>
/// <param name="Level">The level, 1-14.</param>
/// <param name="Part">
/// 0 = the level's own map (the Tiled export); 1 = the part behind the level's area change (level 9's second
/// stretch), entered as the area change enters it.
/// </param>
/// <param name="Camera">Where the camera starts: X in a horizontal part, Y from the top in the vertical level 13 (pixels).</param>
/// <param name="DropX">The screen x where Noid drops in from the top; 0 = where the part's own entry puts him.</param>
/// <param name="DropY">
/// The screen y he drops in at; 0 = the level's own start height (its starting-object list). The vertical level drops
/// him just above his ledge, since a long fall there would scroll the camera down.
/// </param>
public sealed record CheckpointDef(int Level, int Part, int Camera, int DropX, int DropY = 0);

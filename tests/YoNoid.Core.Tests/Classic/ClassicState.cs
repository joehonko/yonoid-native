using YoNoid.Core.Content;
using YoNoid.Core.Game;
using YoNoid.Core.Objects;
using YoNoid.Core.Player;
using YoNoid.Core.Tests.Replay;

namespace YoNoid.Core.Tests.Classic;

/// <summary>The logic's state that the classic adapter reads and writes (decision 0006). World and flow are optional.</summary>
public sealed class ClassicTarget(PlayerState player, LevelState level, WorldState? world = null, FlowState? flow = null, GameContent? content = null)
{
    /// <summary>The content the logic plays, to turn the original's pointers into positions in it (paths).</summary>
    public GameContent? Content { get; } = content;
    public PlayerState Player { get; } = player;
    public LevelState Level { get; } = level;
    public WorldState? World { get; } = world;
    public FlowState? Flow { get; } = flow;

    public WorldState W => World ?? throw new InvalidOperationException("No world state in this target.");
    public FlowState F => Flow ?? throw new InvalidOperationException("No flow state in this target.");

    public static ClassicTarget Of(PlayerLogic logic, FlowState? flow = null) => new(logic.Player, logic.Level, logic.Objects?.World, flow, logic.Content);
}

/// <summary>One byte of the original's RAM and where the logic keeps it: read it back as the original's byte, or load it from a capture.</summary>
public sealed record ClassicCell(string Name, int Address, Func<ClassicTarget, byte> Get, Action<ClassicTarget, byte> Set);

/// <summary>
/// The classic adapter (decision 0006): every RAM address the replay tests load or compare, mapped to the logic's state
/// in both directions. It is the only place where the original's addresses are code; the logic only names them in doc
/// comments. Meanings: rom-notes.md (classic snapshot: RAM map, "Milestone 4/5 research").
/// </summary>
public static class ClassicState
{
    private static ClassicCell P(string name, int address, Func<PlayerState, byte> get, Action<PlayerState, byte> set) =>
        new(name, address, t => get(t.Player), (t, v) => set(t.Player, v));

    private static ClassicCell L(string name, int address, Func<LevelState, byte> get, Action<LevelState, byte> set) =>
        new(name, address, t => get(t.Level), (t, v) => set(t.Level, v));

    private static ClassicCell W(string name, int address, Func<WorldState, byte> get, Action<WorldState, byte> set) =>
        new(name, address, t => get(t.W), (t, v) => set(t.W, v));

    private static ClassicCell F(string name, int address, Func<FlowState, byte> get, Action<FlowState, byte> set) =>
        new(name, address, t => get(t.F), (t, v) => set(t.F, v));

    private static IEnumerable<ClassicCell> WArray(string name, int address, Func<WorldState, byte[]> array, int count, int first = 0) =>
        Enumerable.Range(first, count).Select(i => W($"{name}[{i}]", address + i, w => array(w)[i], (w, v) => array(w)[i] = v));

    /// <summary>A per-slot byte of the enemy slots (7-15) kept outside the object table in the original.</summary>
    private static IEnumerable<ClassicCell> Slots(string name, int address, Func<GameObject, byte> get, Action<GameObject, byte> set) =>
        Enumerable.Range(ObjectSystem.FirstEnemySlot, 16 - ObjectSystem.FirstEnemySlot)
            .Select(s => P($"{name}[{s}]", address + s, p => get(p.Objects[s]), (p, v) => set(p.Objects[s], v)));

    private static IEnumerable<ClassicCell> LArray(string name, int address, Func<LevelState, byte[]> array, int count) =>
        Enumerable.Range(0, count).Select(i => L($"{name}[{i}]", address + i, l => array(l)[i], (l, v) => array(l)[i] = v));

    private static IEnumerable<ClassicCell> WWord(string name, int address, Func<WorldState, ushort> get, Action<WorldState, ushort> set) =>
    [
        W($"{name}.lo", address, w => (byte)get(w), (w, v) => set(w, (ushort)(get(w) & 0xFF00 | v))),
        W($"{name}.hi", address + 1, w => (byte)(get(w) >> 8), (w, v) => set(w, (ushort)(get(w) & 0xFF | v << 8))),
    ];

    /// <summary>A path slot as the original's 16-bit pointer (<see cref="PathPointer.ClassicAddress"/>).</summary>
    private static IEnumerable<ClassicCell> PathWord(string name, int address, Func<WorldState, PathPointer> get, Action<WorldState, PathPointer> set) =>
    [
        new($"{name}.lo", address, t => (byte)get(t.W).ClassicAddress,
            (t, v) => set(t.W, PathPointer.FromClassic(get(t.W).ClassicAddress & 0xFF00 | v, t.Content))),
        new($"{name}.hi", address + 1, t => (byte)(get(t.W).ClassicAddress >> 8),
            (t, v) => set(t.W, PathPointer.FromClassic(get(t.W).ClassicAddress & 0xFF | v << 8, t.Content))),
    ];

    private static IEnumerable<ClassicCell> LWord(string name, int address, Func<LevelState, int> get, Action<LevelState, int> set) =>
    [
        L($"{name}.lo", address, l => (byte)get(l), (l, v) => set(l, get(l) & 0xFF00 | v)),
        L($"{name}.hi", address + 1, l => (byte)(get(l) >> 8), (l, v) => set(l, get(l) & 0xFF | v << 8)),
    ];

    /// <summary>The player's variables (zero page and slot 0 of the object table).</summary>
    public static readonly ClassicCell[] Player =
    [
        P("ScreenX", 0x610, p => p.ScreenX, (p, v) => p.ScreenX = v),
        P("ScreenY", 0x620, p => p.ScreenY, (p, v) => p.ScreenY = v),
        P("ObjectFlags", 0x600, p => p.ObjectFlags, (p, v) => p.ObjectFlags = v),
        P("Speed", 0xA5, p => p.Speed, (p, v) => p.Speed = v),
        P("MaxSpeed", 0xA7, p => p.MaxSpeed, (p, v) => p.MaxSpeed = v),
        P("Acceleration", 0xC8, p => p.Acceleration, (p, v) => p.Acceleration = v),
        P("FractionX", 0xCA, p => p.FractionX, (p, v) => p.FractionX = v),
        P("StepX", 0xA3, p => p.StepX, (p, v) => p.StepX = v),
        P("StepXHigh", 0xA4, p => p.StepXHigh, (p, v) => p.StepXHigh = v),
        P("HeldDirection", 0x78, p => (byte)p.HeldDirection, (p, v) => p.HeldDirection = (Direction)v),
        P("Facing", 0x79, p => (byte)p.Facing, (p, v) => p.Facing = (Direction)v),
        P("WalkTimer", 0xA2, p => p.WalkTimer, (p, v) => p.WalkTimer = v),
        P("WalkDistance", 0xCB, p => p.WalkDistance, (p, v) => p.WalkDistance = v),
        P("Flags", 0xA6, p => (byte)p.Flags, (p, v) => p.Flags = (PlayerFlags)v),
        P("Bumped", 0x75, p => p.Bumped, (p, v) => p.Bumped = v),
        P("SurfacePush", 0xDF, p => p.SurfacePush, (p, v) => p.SurfacePush = v),
        P("WallTile", 0xF7, p => p.WallTile, (p, v) => p.WallTile = v),
        P("BlinkTimer", 0xA8, p => p.BlinkTimer, (p, v) => p.BlinkTimer = v),
        P("PowerUps", 0xDE, p => (byte)p.PowerUps, (p, v) => p.PowerUps = (Powers)v),
        P("LandingTimer", 0xD0, p => p.LandingTimer, (p, v) => p.LandingTimer = v),
        P("Jumping", 0xC4, p => p.Jumping, (p, v) => p.Jumping = v),
        P("VerticalSpeed", 0xC5, p => p.VerticalSpeed, (p, v) => p.VerticalSpeed = v),
        P("FractionY", 0xCC, p => p.FractionY, (p, v) => p.FractionY = v),
        P("AirCounter", 0xB0, p => p.AirCounter, (p, v) => p.AirCounter = v),
        P("JumpSpeed", 0xCE, p => p.JumpSpeed, (p, v) => p.JumpSpeed = v),
        P("GravityRate", 0xB1, p => p.GravityRate, (p, v) => p.GravityRate = v),
        P("JumpLocked", 0xCF, p => p.JumpLocked, (p, v) => p.JumpLocked = v),
        P("JumpCleared", 0xCD, p => p.JumpCleared, (p, v) => p.JumpCleared = v),
        P("GroundFoot", 0xD8, p => p.GroundFoot, (p, v) => p.GroundFoot = v),
        P("SlideCounter", 0xDA, p => p.SlideCounter, (p, v) => p.SlideCounter = v),
        P("SlopeHalf", 0xC7, p => p.SlopeHalf, (p, v) => p.SlopeHalf = v),
        P("FallState", 0xB3, p => p.FallState, (p, v) => p.FallState = v),
        P("DirectMove", 0xB4, p => p.DirectMove, (p, v) => p.DirectMove = v),
        P("LandingClearA", 0xAC, p => p.LandingClearA, (p, v) => p.LandingClearA = v),
        P("LandingClearB", 0xC6, p => p.LandingClearB, (p, v) => p.LandingClearB = v),
        P("WalkStep", 0xB5, p => p.WalkStep, (p, v) => p.WalkStep = v),
        P("SpriteFrame", 0x630, p => p.SpriteFrame, (p, v) => p.SpriteFrame = v),
        P("YoyoFlags", 0x602, p => p.YoyoFlags, (p, v) => p.YoyoFlags = v),
        P("RiddenSlot", 0xD1, p => p.RiddenSlot, (p, v) => p.RiddenSlot = v),
        P("ThrowTimer", 0xC1, p => p.ThrowTimer, (p, v) => p.ThrowTimer = v),
    ];

    /// <summary>The yo-yo's slot in every object column ($0602, $0612, ... $06C2).</summary>
    public static readonly ClassicCell[] Yoyo = Enumerable.Range(0, 13).Select(c => P(
        $"Yoyo${0x602 + c * 16:X4}", 0x602 + c * 16,
        p => GameObject.ClassicColumns[c].Get(p.Objects[2]),
        (p, v) => GameObject.ClassicColumns[c].Set(p.Objects[2], v))).ToArray();

    /// <summary>Scroll and level settings that the player's routines read or change.</summary>
    public static readonly ClassicCell[] Level =
    [
        L("FrameCounter", 0x6F, l => l.FrameCounter, (l, v) => l.FrameCounter = v),
        L("Level", 0xA9, l => l.Level, (l, v) => l.Level = v),
        L("FineX", 0x62, l => l.FineX, (l, v) => l.FineX = v),
        L("Page", 0x92, l => l.Page, (l, v) => l.Page = v),
        L("PageLimit", 0x90, l => l.PageLimit, (l, v) => l.PageLimit = v),
        L("Nametable", 0x9E, l => l.Nametable, (l, v) => l.Nametable = v),
        L("PpuCtrl", 0x60, l => l.PpuCtrl, (l, v) => l.PpuCtrl = v),
        L("FineY", 0x63, l => l.FineY, (l, v) => l.FineY = v),
        L("CameraMode", 0x77, l => (byte)l.CameraMode, (l, v) => l.CameraMode = (CameraModes)v),
        L("SolidFrom", 0x94, l => l.SolidFrom, (l, v) => l.SolidFrom = v),
        L("SolidBefore", 0x95, l => l.SolidBefore, (l, v) => l.SolidBefore = v),
        L("SolidFromInAir", 0x96, l => l.SolidFromInAir, (l, v) => l.SolidFromInAir = v),
        L("ScrollsThisFrame", 0xA0, l => l.ScrollsThisFrame, (l, v) => l.ScrollsThisFrame = v),
        L("SwayCounter", 0xE0, l => l.SwayCounter, (l, v) => l.SwayCounter = v),
        L("Mode", 0x70, l => (byte)l.Mode, (l, v) => l.Mode = (GameMode)v),
        L("SubMode", 0x71, l => l.SubMode, (l, v) => l.SubMode = v),
        L("DeathTimer", 0xD5, l => l.DeathTimer, (l, v) => l.DeathTimer = v),
        L("StandStill", 0xDC, l => l.StandStill, (l, v) => l.StandStill = v),
        L("IgnoreInput", 0x83, l => l.IgnoreInput, (l, v) => l.IgnoreInput = v),
        L("HurtTimer", 0xBD, l => l.HurtTimer, (l, v) => l.HurtTimer = v),
        L("SpriteOrderHint", 0x8C, l => l.SpriteOrderHint, (l, v) => l.SpriteOrderHint = v),
        L("VideoQueue", 0x6C, l => l.VideoQueue, (l, v) => l.VideoQueue = v),
        L("PendingAttributes", 0x9F, l => l.PendingAttributes, (l, v) => l.PendingAttributes = v),
    ];

    /// <summary>Short names of the 16 object columns ($0600, $0610, ... $06F0), as replay messages print them.</summary>
    public static readonly string[] ColumnNames =
        ["Flags", "X", "Y", "Frame", "Script", "ScriptPos", "Entry", "Kind", "Attr", "Speed", "Acc", "Tough", "Anim", "D0", "E0", "Dir"];

    public const int Flags = 0, X = 1, Y = 2, Frame = 3, Direction = 6, State = 7;

    /// <summary>Every object table byte of slots <paramref name="from"/>-15, named like "X[9]".</summary>
    public static IEnumerable<ClassicCell> ObjectColumns(int from) =>
        Enumerable.Range(0, 16).SelectMany(c => Enumerable.Range(from, 16 - from).Select(s =>
            P($"{ColumnNames[c]}[{s}]", 0x600 + c * 16 + s, p => GameObject.ClassicColumns[c].Get(p.Objects[s]), (p, v) => GameObject.ClassicColumns[c].Set(p.Objects[s], v))));

    /// <summary>The object system's variables outside the object table.</summary>
    public static readonly ClassicCell[] World =
    [
        .. Slots("Stun", 0x352, o => o.Stun, (o, v) => o.Stun = v),
        .. Slots("BoxLeft", 0x360, o => o.BoxLeft, (o, v) => o.BoxLeft = v),
        .. Slots("BoxRight", 0x370, o => o.BoxRight, (o, v) => o.BoxRight = v),
        .. Slots("BoxTop", 0x380, o => o.BoxTop, (o, v) => o.BoxTop = v),
        .. Slots("Hits", 0x390, o => o.Hits, (o, v) => o.Hits = v),
        .. WArray("Gone", 0x773, w => w.Gone, 15),
        W("RightColumn", 0x97, w => w.RightColumn, (w, v) => w.RightColumn = v),
        W("LeftColumn", 0x99, w => w.LeftColumn, (w, v) => w.LeftColumn = v),
        W("ColumnHigh", 0x82, w => w.ColumnHigh, (w, v) => w.ColumnHigh = v),
        W("ColumnStep", 0x98, w => w.ColumnStep, (w, v) => w.ColumnStep = v),
        .. WWord("TriggerTable", 0x8A, w => w.TriggerTable, (w, v) => w.TriggerTable = v),
        .. WWord("ObjectList", 0x9A, w => w.ObjectList, (w, v) => w.ObjectList = v),
        .. WWord("SecondObjectList", 0x9C, w => w.SecondObjectList, (w, v) => w.SecondObjectList = v),
        W("UseSecondList", 0x706, w => w.UseSecondList, (w, v) => w.UseSecondList = v),
        W("PlayerPage", 0xBE, w => w.PlayerPage, (w, v) => w.PlayerPage = v),
        W("PlayerColumnInPage", 0xBF, w => w.PlayerColumnInPage, (w, v) => w.PlayerColumnInPage = v),
        W("CameraColumn", 0xC0, w => w.CameraColumn, (w, v) => w.CameraColumn = v),
        W("FurthestColumn", 0x81, w => w.FurthestColumn, (w, v) => w.FurthestColumn = v),
        .. PathWord("PathA", 0x7C, w => w.PathA, (w, v) => w.PathA = v),
        .. PathWord("PathB", 0x7E, w => w.PathB, (w, v) => w.PathB = v),
        W("SecondSpriteSlot", 0x7B, w => w.SecondSpriteSlot, (w, v) => w.SecondSpriteSlot = v),
        W("WorldFlags", 0xD3, w => w.WorldFlags, (w, v) => w.WorldFlags = v),
        W("ItemFlags", 0xD4, w => w.ItemFlags, (w, v) => w.ItemFlags = v),
        W("PowerTime", 0xDB, w => w.PowerTime, (w, v) => w.PowerTime = v),
        W("Magic", 0xD7, w => (byte)w.Magic, (w, v) => w.Magic = (Powers)v),
        W("Scrolls", 0xDD, w => w.Scrolls, (w, v) => w.Scrolls = v),
        W("TimerTick", 0xE2, w => w.TimerTick, (w, v) => w.TimerTick = v),
        .. WArray("TimerTiles", 0x7D0, w => w.TimerTiles, 9),
        W("StatusRequests", 0xB6, w => w.StatusRequests, (w, v) => w.StatusRequests = v),
        W("ItemCounter", 0xE3, w => w.ItemCounter, (w, v) => w.ItemCounter = v),
        W("StunLength", 0xAA, w => w.StunLength, (w, v) => w.StunLength = v),
        W("LowSlotGone", 0xFC, w => w.LowSlotGone, (w, v) => w.LowSlotGone = v),
        W("Music", 0x321, w => w.Music, (w, v) => w.Music = v),
        .. WArray("StatusTiles", WorldState.StatusTilesAt, w => w.StatusTiles, 0x40),
        .. WArray("MagicIcon", 0x3F0, w => w.MagicIcon, 6),
        .. WArray("TallyTiles", 0x730, w => w.TallyTiles, 12),
    ];

    /// <summary>The scroll code's variables and buffers.</summary>
    public static readonly ClassicCell[] ScrollBuffers =
    [
        .. LWord("MapPointer", 0x84, l => l.MapPointer, (l, v) => l.MapPointer = v),
        .. LWord("BlockColours", 0x86, l => l.BlockColours, (l, v) => l.BlockColours = v),
        .. LWord("BlockGraphics", 0x88, l => l.BlockGraphics, (l, v) => l.BlockGraphics = v),
        L("Bank", 0x8F, l => l.Bank, (l, v) => l.Bank = v),
        L("PageLimitY", 0x91, l => l.PageLimitY, (l, v) => l.PageLimitY = v),
        L("PageY", 0x93, l => l.PageY, (l, v) => l.PageY = v),
        L("FadeTimer", 0x76, l => l.FadeTimer, (l, v) => l.FadeTimer = v),
        .. LArray("AttributeJob", 0x580, l => l.AttributeJob, 0x40),
        .. LArray("AttributeShadow", 0x430, l => l.AttributeShadow, 0x80),
    ];

    /// <summary>The palette buffer ($0180-$01BF).</summary>
    public static readonly ClassicCell[] Palette = LArray("Palette", 0x180, l => l.Palette, 0x40).ToArray();

    /// <summary>Loaded with the world but compared only by some tests: the sway restart flag and the deferred palette jobs.</summary>
    public static readonly ClassicCell[] Requests =
    [
        L("SwayRestart", 0xE1, l => l.SwayRestart, (l, v) => l.SwayRestart = v),
        L("PaletteRequest", 0x5FF, l => l.PaletteRequest, (l, v) => l.PaletteRequest = v),
        L("OtherRequest", 0x5FE, l => l.OtherRequest, (l, v) => l.OtherRequest = v),
    ];

    /// <summary>The game-flow variables.</summary>
    public static readonly ClassicCell[] Flow =
    [
        F("SplitOn", 0x6E, f => f.SplitOn, (f, v) => f.SplitOn = v),
        F("SplitLine", 0x7A, f => f.SplitLine, (f, v) => f.SplitLine = v),
        F("PpuMask", 0x61, f => f.PpuMask, (f, v) => f.PpuMask = v),
        F("Paused", 0x6A, f => f.Paused, (f, v) => f.Paused = v),
        F("PausedFrame", 0x350, f => f.PausedFrame, (f, v) => f.PausedFrame = v),
        F("PaletteNumber", 0x80, f => f.PaletteNumber, (f, v) => f.PaletteNumber = v),
        F("FadeStep", 0xB7, f => f.FadeStep, (f, v) => f.FadeStep = v),
        F("FadeHalf", 0xB9, f => f.FadeHalf, (f, v) => f.FadeHalf = v),
        F("Checkpoint", 0x3FA, f => f.Checkpoint, (f, v) => f.Checkpoint = v),
        F("CheckpointUsed", 0x3FB, f => f.CheckpointUsed, (f, v) => f.CheckpointUsed = v),
        F("StartLevel", 0x329, f => f.StartLevel, (f, v) => f.StartLevel = v),
        F("NextMode", 0xAD, f => f.NextMode, (f, v) => f.NextMode = v),
        F("NextSubMode", 0xAE, f => f.NextSubMode, (f, v) => f.NextSubMode = v),
        F("SpriteSet", 0xE5, f => f.SpriteSet, (f, v) => f.SpriteSet = v),
        F("SpriteChr", 0x7E0, f => f.SpriteChr, (f, v) => f.SpriteChr = v),
        F("BackgroundChr", 0x7E1, f => f.BackgroundChr, (f, v) => f.BackgroundChr = v),
        F("CrushStep", 0xD6, f => f.CrushStep, (f, v) => f.CrushStep = v),
        F("DeathPage", 0xD9, f => f.DeathPage, (f, v) => f.DeathPage = v),
        F("PlayerState", 0x320, f => f.PlayerState, (f, v) => f.PlayerState = v),
        F("LevelReached", 0x701, f => f.LevelReached, (f, v) => f.LevelReached = v),
        F("Byte070B", 0x70B, f => f.Byte070B, (f, v) => f.Byte070B = v),
        F("GameOverPick", 0x708, f => f.GameOverPick, (f, v) => f.GameOverPick = v),
        F("TwoPlayers", 0x700, f => f.TwoPlayers, (f, v) => f.TwoPlayers = v),
        F("PlayerOneActive", 0x703, f => f.PlayerOneActive, (f, v) => f.PlayerOneActive = v),
        F("PerPlayer[0]", 0x704, f => f.PerPlayer[0], (f, v) => f.PerPlayer[0] = v),
        F("PerPlayer[1]", 0x705, f => f.PerPlayer[1], (f, v) => f.PerPlayer[1] = v),
        F("PlayerByte", 0xBC, f => f.PlayerByte, (f, v) => f.PlayerByte = v),
        F("StartBlink", 0xC3, f => f.StartBlink, (f, v) => f.StartBlink = v),
        F("ClearedB4", 0xB4, f => f.ClearedB4, (f, v) => f.ClearedB4 = v),
        F("ClearedBA", 0xBA, f => f.ClearedBA, (f, v) => f.ClearedBA = v),
        F("ClearedBB", 0xBB, f => f.ClearedBB, (f, v) => f.ClearedBB = v),
        F("ClearedC2", 0xC2, f => f.ClearedC2, (f, v) => f.ClearedC2 = v),
        F("ItemCounterStart", 0x3F9, f => f.ItemCounterStart, (f, v) => f.ItemCounterStart = v),
        F("Byte07DF", 0x7DF, f => f.Byte07DF, (f, v) => f.Byte07DF = v),
        F("DemoTimer", 0xED, f => f.DemoTimer, (f, v) => f.DemoTimer = v),
        F("DemoIndex", 0xEE, f => f.DemoIndex, (f, v) => f.DemoIndex = v),
        F("DemoButtons", 0xEF, f => f.DemoButtons, (f, v) => f.DemoButtons = v),
    ];

    /// <summary>A player, level or yo-yo cell by name.</summary>
    public static ClassicCell Get(string name) => Player.Concat(Level).Concat(Yoyo).Single(c => c.Name == name);

    /// <summary>The player's state: the whole object table, the player's and the level's variables (works on every capture).</summary>
    public static void LoadPlayer(CaptureFrame f, ClassicTarget t)
    {
        foreach (var c in ObjectColumns(0)) c.Set(t, f.Ram(c.Address));
        foreach (var c in Player.Concat(Level)) c.Set(t, f.Ram(c.Address));
        t.Player.Objects.AlignOrigin(t.Level.CameraX, t.Level.CameraY);   // (keeps the bytes; gives true level positions)
    }

    /// <summary>The object system's variables, the scroll buffers and the palette (full-RAM captures).</summary>
    public static void LoadWorld(CaptureFrame f, ClassicTarget t)
    {
        foreach (var c in World.Concat(Requests).Concat(Palette).Concat(ScrollBuffers)) c.Set(t, f.Ram(c.Address));
        t.Player.Objects.AlignOrigin(t.Level.CameraX, t.Level.CameraY);   // (the vertical page is a scroll buffer)
    }

    public static void LoadFlow(CaptureFrame f, ClassicTarget t)
    {
        foreach (var c in Flow) c.Set(t, f.Ram(c.Address));
    }

    /// <summary>Every group the target has.</summary>
    public static void Load(CaptureFrame f, ClassicTarget t)
    {
        LoadPlayer(f, t);
        if (t.World != null) LoadWorld(f, t);
        if (t.Flow != null) LoadFlow(f, t);
    }

    /// <summary>Some columns of every slot into a bare object table (sprite list tests).</summary>
    public static void LoadObjects(CaptureFrame f, ObjectTable objects, params int[] columns)
    {
        foreach (int c in columns)
            for (int s = 0; s < ObjectTable.Slots; s++) GameObject.ClassicColumns[c].Set(objects[s], f.Ram(0x600 + c * 16 + s));
    }

    /// <summary>The cells whose byte differs from the capture, as "Name ours/original".</summary>
    public static List<string> Differences(IEnumerable<ClassicCell> cells, ClassicTarget t, CaptureFrame f) =>
        cells.Where(c => c.Get(t) != f.Ram(c.Address)).Select(c => $"{c.Name} {c.Get(t):X2}/{f.Ram(c.Address):X2}").ToList();

    /// <summary>
    /// Fills the probe results the way the readback at the start of frame <paramref name="f"/> did: reads come in slot
    /// order, the ahead probe first, then the two feet probes when they were queued.
    /// </summary>
    public static void LoadProbeResults(CaptureFrame before, CaptureFrame f, ProbeQueue probes)
    {
        var reads = f.TileReads;
        if (before.HasFullRam)
        {
            // Full-RAM captures hold the queue itself: slots with an address get the next read, the rest keep their result.
            int next = 0;
            for (int slot = 0; slot < ProbeQueue.Slots; slot++)
                probes.Results[slot] = before.Ram(0x400 + slot) != 0 && next < reads.Count
                    ? (byte)reads[next++].Tile
                    : before.Ram(0x420 + slot);
            return;
        }
        if (reads.Count > 0) probes.Results[0] = (byte)reads[0].Tile;
        if (reads.Count >= 3)
        {
            probes.Results[1] = (byte)reads[1].Tile;
            probes.Results[2] = (byte)reads[2].Tile;
        }
        else probes.Results[1] = probes.Results[2] = 0;
        // Slot 3 is the yo-yo's probe when it was queued last frame (visible yo-yo away from the hand).
        if (before.Ram(0x602) == 3 && reads.Count >= 4) probes.Results[3] = (byte)reads[3].Tile;
        else if ((before.Ram(0x602) & 0x10) != 0) probes.Results[3] = 0;
    }
}

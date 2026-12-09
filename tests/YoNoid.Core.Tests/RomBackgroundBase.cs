using YoNoid.Core.Tests.Content;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;
using YoNoid.Core.View;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>
/// A background base made straight from the ROM, for tests: the level maps of <see cref="LevelMaps"/>, and each screen
/// as the game's own set-up draws it in a fresh game (level screens in mode 2.2, the others in the mode their caller uses).
/// </summary>
public sealed class RomBackgroundBase(NesRom rom) : IBackgroundBase
{
    private readonly ObjectTables _tables = new(rom);
    private readonly Dictionary<int, LevelMap?> _levels = [];
    private readonly Dictionary<int, byte[]?> _screens = [];

    /// <summary>The game mode each non-level screen is set up in (as the converter's screen plan).</summary>
    private static readonly Dictionary<int, (byte Mode, byte SubMode)> Modes = new()
    {
        [0] = (0, 0), [1] = (2, 0), [3] = (0x0A, 0), [4] = (3, 4), [5] = (0x0A, 0), [6] = (7, 0),
        [22] = (0x0B, 0), [23] = (0x0B, 0), [24] = (0x0B, 0), [25] = (0, 0),
        [26] = (0x0D, 0), [27] = (0x0D, 0), [28] = (0x0D, 0), [29] = (0x0D, 0), [30] = (0x0D, 0),
    };

    public bool TryLevelTile(int level, int column, int row, out byte tile, out byte palette)
    {
        tile = palette = 0;
        if (!_levels.TryGetValue(level, out var map))
        {
            try { map = level is >= 1 and <= 14 ? new LevelMaps(_tables, new ScreenDescriptors(_tables)).Load(level) : null; }
            catch (Exception e) when (e is NotSupportedException or InvalidDataException) { map = null; }
            _levels[level] = map;
        }
        if (map == null) return false;
        if (column < 0 || row < 0 || column >= map.Columns * 4 || row >= map.Rows * 4) return false;
        int block = map.BlockAt(column / 4, row / 4);
        tile = map.BlockTiles[block][row % 4 * 4 + column % 4];
        palette = (byte)LevelData.PaletteFromAttribute(map.BlockColours[block], column % 4, row % 4);
        return true;
    }

    public bool TryScreenTile(int screen, int column, int row, out byte tile, out byte palette)
    {
        tile = palette = 0;
        if (!_screens.TryGetValue(screen, out var nametables)) _screens[screen] = nametables = SetUp(screen);
        if (nametables == null) return false;
        int nt = (column >> 5 & 1) * 0x400, col = column & 31;
        tile = nametables[nt + row * 32 + col];
        byte attr = nametables[nt + 0x3C0 + (row >> 2) * 8 + (col >> 2)];
        palette = (byte)((attr >> (((row >> 1) & 1) * 4 + ((col >> 1) & 1) * 2)) & 3);
        return true;
    }

    /// <summary>
    /// The nametables right after the game's set-up of a screen, or null if the logic cannot set it up. Keys 31-34 are
    /// screen 2 as the minigame's variants 1-4 set it up (mode 4, world flags 2).
    /// </summary>
    public byte[]? SetUp(int key)
    {
        bool minigame = key is >= GameFlow.MinigameScreens and < GameFlow.MinigameScreens + 4;
        int screen = minigame ? 2 : key;
        int variant = minigame ? key - GameFlow.MinigameScreens + 1 : 1;
        var ppu = new NesPpu(rom.Chr);
        var logic = new PlayerLogic(TestContent.For(rom), classic: TestContent.ClassicFor(rom));
        var flow = new GameFlow(logic, TestContent.ClassicFor(rom), ppu);
        flow.PowerOn();
        int level = Enumerable.Range(1, 15).FirstOrDefault(l => flow.LevelScreen(l) == screen);
        var (mode, subMode) = level != 0 ? ((byte)2, (byte)2) : Modes.GetValueOrDefault(screen, ((byte)2, (byte)2));
        logic.Level.Level = (byte)(level != 0 ? level : 1);
        logic.Level.Mode = (GameMode)mode;
        logic.Level.SubMode = subMode;
        if (screen == 2)
        {
            logic.Level.Mode = GameMode.Minigame;
            logic.Objects!.World.WorldFlags = 2;
        }
        logic.Level.StandStill = (byte)variant;   // $00DC
        try { flow.SetUpScreen(screen); }
        catch (NotSupportedException) { return null; }
        return (byte[])ppu.Nametables.Clone();
    }
}

using YoNoid.Core.Content;
using YoNoid.RomTools;

namespace YoNoid.Converter;

/// <summary>
/// Builds the game's content (<see cref="GameContent"/>) from the user's ROM: the kind tables, every script and path
/// the game can reach, the screens with their map windows, and the small game, object and player tables. Locations:
/// rom-notes (classic "The object system", N2 "screen descriptor layout", N7).
/// </summary>
public static class RomContent
{
    /// <summary>The original's kinds: every kind table has 190 entries.</summary>
    public const int KindCount = 0xBE;

    /// <summary>Scripts the C# logic sets or tests by number (rom-notes N7): trampoline, strong magic, no reaction, pinned.</summary>
    private static readonly int[] ScriptsUsedByCode = [0x0C, 0x0D, 0x0F, 0x72, 0x73, 0x74];

    public static GameContent Build(NesRom rom)
    {
        var t = new ObjectTables(rom);
        var kinds = new KindDef[KindCount];
        for (int k = 0; k < KindCount; k++)
            kinds[k] = new KindDef
            {
                Id = k,
                StartScript = t.StartScript(k), DefeatScript = t.DefeatScript(k), Score = t.Score(k),
                Properties = t.Properties(k), Picture = t.Picture(k), Animation = t.Animation(k),
                Toughness = t.Toughness(k), HalfWidth = t.HalfWidth(k), Height = t.Height(k),
                TopHalfWidth = t.TopHalfWidth(k), Nearby = t.Nearby(k), NearbyX = t.NearbyX(k), NearbyY = t.NearbyY(k),
                Rules = ClassicKindRules(k),
                DropKind = k is >= 0xA0 and < 0xA6 ? (int?)t[0xAD67 + k - 0xA0] : k is >= 0xAA and < 0xAE ? t[0xAD6D + k - 0xAA] : null,
                PartnerKind = k == 0x5F ? 0x60 : null,
            };

        var (scripts, pathIds) = ReachableScripts(t, kinds);
        var paths = new PathDef?[0x80];
        foreach (int p in pathIds) paths[p] = ReadPath(t, p);

        int warpBank = t.Fixed(0xC856);
        var toHorizontal = new AreaWarp(warpBank, t.InBankWord(warpBank, 0x8005 + t.Fixed(0xC857)), t.InBankWord(warpBank, 0x8005 + t.Fixed(0xC858)), t.Fixed(0xC859), t.Fixed(0xC85A));
        var toVertical = new AreaWarp(5, t.InBankWord(5, 0x800B), t.InBankWord(5, 0x800D), 0, 1);
        var screens = new ScreenDef?[ScreenDescriptors.ScreenCount];
        var descriptors = new ScreenDescriptors(t);
        var startLists = new SortedSet<int>();
        for (int n = 0; n < screens.Length; n++)
        {
            if (!descriptors.IsValid(n)) continue;
            screens[n] = ReadScreen(t, descriptors.Read(n), [toHorizontal, toVertical]);
            if ((screens[n]!.StartingObjects & 0x80) == 0) startLists.Add(screens[n]!.StartingObjects);
        }

        var start = new Dictionary<int, StartObject[]>();
        foreach (int list in startLists) start[list] = ReadStartObjects(t, list);

        var player = PlayerTables.Load(rom);
        return new GameContent
        {
            Kinds = kinds,
            Scripts = scripts,
            Paths = paths,
            Screens = screens,
            StartObjects = start,
            Jobs = RomScenes.Jobs(t), Colours = RomScenes.Colours(t), Messages = RomScenes.Messages(t), Demos = RomScenes.Demos(t), Scenes = RomScenes.Scenes(t),
            Contest = RomScenes.Contest(t), Minigame = RomScenes.Minigame(t), Sound = RomSound.Build(t),
            Objects = new ObjectData
            {
                AimDirections = Bytes(t, 0xB03B, 16),
                RandomDrops = Bytes(t, 0xAD71, 4),
                YoyoBoxWidth = Bytes(t, 0xBB1C, 2),
                YoyoBoxHeight = Bytes(t, 0xBB1E, 2),
                StandReachRight = t[0xB7EA],
                StandReachLeft = t[0xB7EB],
                TimerBlinkA = Bytes(t, 0xB458, 8),
                TimerBlinkB = Bytes(t, 0xB45F, 8),
                HelperLowest = Bank3(t, 0xB19F), HelperPassTop = Bank3(t, 0xB1A3),
                HelperStep = Bank3(t, 0xB1A7), HelperColumns = Bank3(t, 0xB1AB),
            },
            Game = new GameTables
            {
                LevelScreens = Bytes(t, 0xDCA4, 15),
                Timers = Bytes(t, 0xD874, 15),
                MapX = Bytes(t, 0xD882, 15),
                MapY = Bytes(t, 0xD890, 15),
                CheckpointPages = Bytes(t, 0xE381, 16),
                CrushPictures = Bytes(t, 0xE352, 0x1E),
                CrushDelays = Bytes(t, 0xE372, 0x11),
                LevelRules = [.. Enumerable.Range(1, 15).Select(n => (byte)n)],
                ToHorizontal = toHorizontal,
                ToVertical = toVertical,
            },
            Player = new PlayerData
            {
                StandFrames = player.StandFrames, FallFrames = player.FallFrames, JumpFrames = player.JumpFrames,
                WalkFrames = player.WalkFrames, FallOutY = player.FallOutY,
                ScrollRightFrom = player.ScrollRightFrom, ScrollLeftBelow = player.ScrollLeftBelow,
                ScrollDownFrom = player.ScrollDownFrom, ScrollUpBelow = player.ScrollUpBelow,
                SlopeThresholds = player.SlopeThresholds, YoyoFrames = player.YoyoFrames, YoyoReach = player.YoyoReach,
            },
        };
    }

    /// <summary>The behaviour the original's code gives these kinds by number (rom-notes N7).</summary>
    public static KindRules ClassicKindRules(int k)
    {
        var r = KindRules.None;
        if (k == 0x0D) r |= KindRules.SpriteOrder;
        if (k == 0x16) r |= KindRules.GivesHalo;
        if (k == 0x31) r |= KindRules.StoodOnWhenPowered;
        if (k == 0x43) r |= KindRules.RandomDrop;
        if (k == 0x57) r |= KindRules.MirroredDrop;
        if (k == 0x5F) r |= KindRules.Follower;
        if (k == 0x61) r |= KindRules.Crusher;
        if (k == 0x6D) r |= KindRules.ClearsWorldBit4;
        if (k is >= 0x74 and < 0x77) r |= KindRules.AnimatesWhileFalling;
        if (k is 0x79 or 0x7A) r |= KindRules.Pinned;
        if (k is 0x84 or 0x86) r |= KindRules.DropsLow;
        if (k is >= 0xA0 and < 0xA6) r |= KindRules.YoyoBreaks;
        if (k is >= 0xAA and < 0xAE) r |= KindRules.NeverHurts;
        if (k is 0x42 or 0xA6 or 0x63 or 0x64 or 0x65 or 0x83 or 0x7B or 0x7C or 0x50 or 0x43 or >= 0xAA and < 0xAE) r |= KindRules.NotStandable;
        if (k is 0x42 or 0x73 or 0x84 or 0x78 or 0x54) r |= KindRules.NoCrushPush;
        return r;
    }

    /// <summary>The behaviour the original's code gives these scripts by number (rom-notes N7).</summary>
    public static ScriptRules ClassicScriptRules(int s) => s switch
    {
        0x0C => ScriptRules.Trampoline,
        0x0D => ScriptRules.DefeatQuietly,
        0x0F => ScriptRules.NoReaction,
        >= 0x72 and < 0x75 => ScriptRules.Pinned,
        _ => ScriptRules.None,
    };

    private static byte[] Bank3(ObjectTables t, int address) => [t.InBank(3, address), t.InBank(3, address + 1), t.InBank(3, address + 2), t.InBank(3, address + 3)];

    private static byte[] Bytes(ObjectTables t, int address, int count)
    {
        var b = new byte[count];
        for (int i = 0; i < count; i++) b[i] = t[address + i];
        return b;
    }

    /// <summary>Command lengths in bytes (rom-notes N7, "script commands").</summary>
    public static int CommandLength(byte op) => (op & 0xE0) switch
    {
        0x00 or 0x20 or 0x60 or 0x80 or 0xC0 => 1,
        0xA0 => op == 0xAF ? 1 : 2,
        0xE0 => 2,
        _ => (op & 0x1F) switch
        {
            0x00 or 0x01 or 0x08 or 0x0B or 0x0C or 0x0D or 0x0E or 0x12 or 0x1C or 0x1D or 0x1F => 2,
            0x0F or 0x10 => 4,
            0x1A or 0x1B => 3,
            _ => 1,
        },
    };

    /// <summary>Commands after which a run never goes on to the next byte: restart, restart the kind's script, disappear, become an emitter, relative jump.</summary>
    private static bool EndsRun(byte op) => op is 0x43 or 0x57 or 0x51 or 0x4F or 0x48;

    /// <summary>
    /// Every script the game can run: those the kind tables name (start, defeat, the "nearby" script, the "blocked"
    /// script), those the logic uses by number and those other scripts hand out ($5A), each cut to the bytes a run
    /// can read. Also returns the paths the scripts start ($4F).
    /// </summary>
    private static (ScriptDef?[] Scripts, SortedSet<int> Paths) ReachableScripts(ObjectTables t, KindDef[] kinds)
    {
        var todo = new Queue<int>(ScriptsUsedByCode);
        foreach (var k in kinds)
        {
            todo.Enqueue(k.StartScript);
            todo.Enqueue(k.DefeatScript);
            if (k.Nearby != 0) todo.Enqueue(k.Nearby & 0x3F);
            if (k.NearbyY is 0xFE or 0xFF) todo.Enqueue(k.NearbyX);
        }

        var scripts = new ScriptDef?[0x100];
        var paths = new SortedSet<int>();
        while (todo.Count > 0)
        {
            int s = todo.Dequeue();
            if (s is 0 or 0xFF || scripts[s] != null) continue;
            int at = t.ScriptAddress(s);
            var starts = new HashSet<int>();
            var runs = new Stack<int>();
            runs.Push(0);
            int last = 0;
            while (runs.Count > 0)
            {
                int y = runs.Pop();
                while (starts.Add(y))
                {
                    byte op = t[at + y];
                    int length = CommandLength(op);
                    if (y + length > 0x100) throw new InvalidDataException($"Script ${s:X2} runs past position 255.");
                    last = Math.Max(last, y + length - 1);
                    if (op == 0x4F) paths.Add(t[at + y + 1]);
                    if (op == 0x5A) todo.Enqueue(t[at + y + 2]);
                    if (op == 0x48) runs.Push((byte)(t[at + y + 1] + y + 1));
                    if (EndsRun(op)) break;
                    y += length;
                }
            }
            scripts[s] = new ScriptDef { Id = s, Bytes = Bytes(t, at, last + 1), ClassicAddress = at, Rules = ClassicScriptRules(s) };
        }
        return (scripts, paths);
    }

    /// <summary>A path's bytes up to its end ($FD); jumps ($FC) are not followed (none is used: rom-notes N7).</summary>
    private static PathDef ReadPath(ObjectTables t, int p)
    {
        int pointer = t.PathAddress(p);
        int length = 0;
        while (true)
        {
            byte b = t[pointer + 1 + length];
            length += b switch { 0xFF => 2, 0xFE => 3, 0xFC => 3, _ => 1 };
            if (b is 0xFD or 0xFC) break;
        }
        return new PathDef { Id = p, Bytes = Bytes(t, pointer + 1, length), ClassicAddress = pointer };
    }

    private static ScreenDef ReadScreen(ObjectTables t, ScreenDescriptor d, AreaWarp[] warps)
    {
        byte D(int i) => t.InBank(d.Bank, d.Address + i);
        int Word(int i) => D(i) | D(i + 1) << 8;
        byte[] Range(int from, int count)
        {
            var b = new byte[count];
            for (int i = 0; i < count; i++) b[i] = D(from + i);
            return b;
        }
        ByteWindow Window(int from, int count)
        {
            int start = Math.Max(0x8000, from), end = Math.Min(0x10000, from + count);   // past $BFFF the CPU sees the fixed bank (levels 8 and 14 read block $FF there)
            var b = new byte[Math.Max(0, end - start)];
            for (int i = 0; i < b.Length; i++) b[i] = t.InBank(d.Bank, start + i);
            return new ByteWindow(start, b);
        }

        // The map pointer walks 7 bytes per column (8 per row in a vertical screen) from the descriptor's start, and
        // the streamer reads up to 77 bytes ahead and 21 behind it. The window covers that walk with room to spare;
        // the replay tests prove it (a read outside a window throws).
        ByteWindow map;
        int pageLimit = D(21), startPage = D(22);
        if (d.Vertical)
            map = Window(d.MapPointer - (startPage + 2) * 64, (startPage + pageLimit + 6) * 64);
        else
        {
            int columns = (360 + 12 * 8 + (pageLimit + 2) * 256) / 32;
            map = Window(d.MapPointer - 0x40, columns * 7 + 0x4D + 0x80);
        }

        return new ScreenDef
        {
            Number = d.Screen, Bank = d.Bank, DescriptorAddress = d.Address,
            MapPointer = d.MapPointer, BlockColoursPointer = d.BlockColours, BlockGraphicsPointer = d.BlockGraphics,
            TriggerTablePointer = d.TriggerTable, SecondTriggerTablePointer = Word(8),
            ObjectListPointer = d.ObjectList, SecondObjectListPointer = d.SecondObjectList,
            Nametable = d.Nametable, SolidFrom = d.SolidFrom, SolidFromInAir = d.SolidFromInAir, SolidBefore = d.SolidBefore,
            Layout = d.Layout, Scroll = Range(19, 5), Chr = d.Chr, SplitLine = d.SplitLine,
            PaletteNumber = d.PaletteNumber, StartingObjects = d.StartingObjects, Music = d.Music,
            Checkpoint = Range(0x1D, 5),
            Map = map,
            BlockColours = Window(d.BlockColours, 0x100),
            BlockGraphics = Window(d.BlockGraphics, 0x1000),
            Triggers = Window(d.TriggerTable, 0x200),
            ObjectList = Window(d.ObjectList, 0x100),
            // The area changes move the map pointer to other areas of the bank (horizontal: up to the warp's page limit;
            // vertical: two pages). Screens in the warp's bank keep those areas too.
            WarpMaps = warps.Where(w => w.Bank == d.Bank)
                .Select(w => ReferenceEquals(w, warps[0]) ? Window(w.Destination - 0x40, (w.PageLimit + 3) * 8 * 7 + 0x100) : Window(w.Destination - 0x100, 0x500))
                .ToArray(),
        };
    }

    /// <summary>A starting-object list (bank 6): 5-byte entries (slot, X, Y, picture, flags) up to a slot byte with bit 7 set.</summary>
    private static StartObject[] ReadStartObjects(ObjectTables t, int list)
    {
        int at = t.ScreenWord(0xB101 + list * 2);
        var entries = new List<StartObject>();
        for (int y = 0; (t.Screen(at + y) & 0x80) == 0; y += 5)
            entries.Add(new StartObject(t.Screen(at + y), t.Screen(at + y + 1), t.Screen(at + y + 2), t.Screen(at + y + 3), t.Screen(at + y + 4)));
        return entries.ToArray();
    }
}

/// <summary>The original's sprite layouts (program bank 0) and graphics for <see cref="ClassicData"/> (decision 0007, item 8).</summary>
public static class RomClassic
{
    public static ClassicData Build(NesRom rom) =>
        new(rom.File.Span.Slice(Mmc1Banks.PrgFileOffset(0, 0), ClassicBank.Size).ToArray(), rom.Chr.ToArray());
}

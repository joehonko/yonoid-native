using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Core.Content;

namespace YoNoid.Core.Tests.Content;

/// <summary>
/// Made-up game content (nothing from the original): flat levels, plain tables, a few objects. Enough to run the real game
/// loop, save files and packs in tests that must not need the ROM.
/// </summary>
public static class SyntheticContent
{
    private const int MapAt = 0x8000, ColoursAt = 0x4000, GraphicsAt = 0x5000, TriggersAt = 0x6400, ObjectsAt = 0x6800;
    private const byte Solid = 0xB4;

    private static byte[] Fill(int count, byte value) => Enumerable.Repeat(value, count).ToArray();
    private static byte[][] Rows(int count, int size, byte value = 0) => Enumerable.Range(0, count).Select(_ => Fill(size, value)).ToArray();

    /// <summary>Every sprite layout is the same run of made-up pieces.</summary>
    public static ClassicData Classic() => new(Fill(ClassicBank.Size, 0x90), new byte[32 * 0x1000]);

    private static ScreenDef Screen(int number)
    {
        var data = new byte[0x10000];
        // Seven blocks a column, the bottom one solid ground.
        for (int a = 0x7000; a < 0xC000; a++) data[a] = (byte)(((a - MapAt) % 7 + 7) % 7 == 6 ? 1 : 0);
        for (int i = 16; i < 32; i++) data[GraphicsAt + i] = Solid;
        for (int c = 10; c < 0x200; c += 5)
        {
            int entry = 1 + c / 5 % 20;
            data[TriggersAt + c] = (byte)entry;
            data[ObjectsAt + entry * 2] = 0x40;
            data[ObjectsAt + entry * 2 + 1] = (byte)(entry % 4 + 1);
        }
        return new ScreenDef
        {
            Number = number, Bank = 1, DescriptorAddress = 0x9000,
            MapPointer = MapAt, BlockColoursPointer = ColoursAt, BlockGraphicsPointer = GraphicsAt,
            TriggerTablePointer = TriggersAt, SecondTriggerTablePointer = TriggersAt,
            ObjectListPointer = ObjectsAt, SecondObjectListPointer = ObjectsAt,
            SolidFrom = Solid, SolidFromInAir = Solid, SolidBefore = 0xC0,
            Scroll = [0, 0, 12, 0xFE, 0x98], SplitLine = 0xCE, PaletteNumber = 0x81, StartingObjects = 1, Music = 0x20,
            Checkpoint = new byte[5],
            Map = new ByteWindow(0, data), BlockColours = new ByteWindow(0, [0]), BlockGraphics = new ByteWindow(0, [0]),
            Triggers = new ByteWindow(0, [0]), ObjectList = new ByteWindow(0, [0]),
        };
    }

    public static GameContent Create()
    {
        byte[] any = Fill(0x100, 0x20);
        var kinds = Enumerable.Range(0, 0xBE).Select(i => new KindDef
        {
            Id = i, StartScript = 1 + i % 3, DefeatScript = 4, Score = 5, Picture = 0x30, Animation = 8,
            Toughness = (byte)(i % 4 == 0 ? 0xFE : 2), HalfWidth = 8, Height = 16, TopHalfWidth = 8, Properties = 4,
        }).ToArray();
        string[] texts = ["restart", "speed 8\nhead-player\nmove 16\nrestart", "l0:\nwait 20\nturn\ngoto l0", "speed 4\ndir 6\nmove 30\nrestart", "wait 10\nvanish"];
        var scripts = Enumerable.Range(0, 0x100).Select(i => i < 0x60 ? new ScriptDef { Id = i, Bytes = ScriptText.Assemble(texts[i < 5 ? i : 0]) } : null).ToArray();
        var paths = Enumerable.Range(0, 0x80).Select(i => (PathDef?)new PathDef { Id = i, Bytes = [1, 0xFF, 40, 0xFD], ClassicAddress = 0x9001 }).ToArray();
        var song = SongText.Read("s00", "sound $00\n  track pulse1 plain quiet\nsound $20\n  track pulse1 notes tune\n  track triangle notes tune\n"
            + "\nat $9000 room 40\nquiet:\n  bytes $FF\ntune:\n  voice 6 $34 0 $00\n  o3 c x4 e x4 g x8 rest x4\n  repeat forever tune\n");
        return new GameContent
        {
            Kinds = kinds, Scripts = scripts, Paths = paths,
            Screens = Enumerable.Range(0, 0x20).Select(n => (ScreenDef?)Screen(n)).ToArray(),
            Objects = new ObjectData
            {
                AimDirections = Fill(16, 6), RandomDrops = Fill(4, 1), YoyoBoxWidth = [4, 8], YoyoBoxHeight = [4, 8], StandReachRight = 6, StandReachLeft = 6,
                TimerBlinkA = Fill(8, 0x30), TimerBlinkB = Fill(8, 0), HelperLowest = Fill(8, 0x80), HelperPassTop = Fill(8, 0x40), HelperStep = Fill(8, 8), HelperColumns = Fill(8, 8),
            },
            Game = new GameTables
            {
                LevelScreens = [.. Enumerable.Range(7, 14).Select(i => (byte)i), 0xFF],
                Timers = Fill(15, 0x30), MapX = Fill(15, 0x40), MapY = Fill(15, 0x60), CheckpointPages = Fill(16, 0xFF),
                CrushPictures = Fill(64, 0x20), CrushDelays = Fill(64, 2), LevelRules = [.. Enumerable.Range(1, 15).Select(_ => (byte)4)],
                ToHorizontal = new AreaWarp(5, 1, 1, 8, 1), ToVertical = new AreaWarp(5, 1, 1, 8, 1),
            },
            Player = new PlayerData
            {
                StandFrames = any, FallFrames = any, JumpFrames = any, WalkFrames = any, YoyoFrames = any, YoyoReach = [0x40, 0x60],
                FallOutY = Fill(16, 0xF0), ScrollRightFrom = [0x4D, 0x4D], ScrollLeftBelow = [0x2B, 0x2B], ScrollDownFrom = [0x90, 0x90], ScrollUpBelow = [0x40, 0x40],
                SlopeThresholds = Fill(15, 0xF0),
            },
            StartObjects = new() { [1] = [new StartObject(0, 0x40, 0x80, 0, 3), new StartObject(1, 0x40, 0x40, 0x20, 1)] },
            Jobs = new ScreenJobs { Jobs = Enumerable.Range(0, 0x40).Select(_ => (ScreenJob?)new ScreenJob([])).ToArray(), Sources = [] },
            Colours = new ColourData
            {
                Palettes = Enumerable.Range(0, 0x80).Select(i => new ScreenPalette(Fill(16, (byte)(i & 0x3F)), Fill(16, 0x16))).ToArray(),
                Banks = Enumerable.Range(0, 0x40).Select(_ => new GraphicsBanks(1, 3)).ToArray(),
            },
            Messages = Enumerable.Range(0, 0x80).Select(_ => (MessageDef?)new MessageDef(0xBB00, "HELLO"u8.ToArray())).ToArray(),
            Demos = DemoText.Read(string.Concat(Enumerable.Range(1, 4).Select(d => $"demo {d} first 1\nright+a 32\nright 60\nend $FF\n"))),
            Scenes = new SceneTables
            {
                StatusStart = [5, 0x30, 0x32, 0, 0x40, 0x42, .. Fill(16, 0x2D)], ScoreStart = [6, .. Fill(6, 0x30), 6, .. Fill(6, 0x40), 0, 0, 0, 0],
                TallyStart = Fill(12, 0x30), NoMagicIcon = [2, 0, 0, 2, 0, 0], ContinueTiles = Fill(8, 0x30), StatusJobs = Fill(7, 1),
                TextPlaces = Rows(3, 2, 0x21), EndLetters = Rows(3, 5, 0x21), ChangedBlocks = Rows(6, 16), HelperRows = Rows(8, 4),
            },
            Contest = new ContestData
            {
                RivalOfLevel = new byte[15], Rivals = [new ContestRival([1, 2, 3], 0x20, 1)], CardsRemoved = Fill(15, 2), BoardRow = [6, .. Fill(6, 0x1E)],
                DealOfLevel = new byte[15], Deals = Rows(16, 16, 2), PlayerCards = Rows(4, 20, 3), CardValues = [0, 1, 2, 3, 4, 5, 6, 0, 0, 0, 0],
                CardPictures = Enumerable.Range(0, 12).Select(i => new CardPicture(0xA000 + i, new byte[16], 0)).ToArray(),
                PlayerCells = Enumerable.Range(0, 21).Select(i => new ContestCell(1, 0, 0xC0, (byte)(0x10 + 32 * ((i + 4) % 5)), (byte)(0x24 + 32 * ((i + 19) / 5 % 4)))).ToArray(),
                RivalCells = Enumerable.Range(0, 18).Select(_ => new ContestCell(1, 0, 0xC0, 0x20, 0x30)).ToArray(),
                CounterWrites = [0xA1, 0, 2, 0x10, 0xFE, 0xA1, 1, 2, 0x10, 0xFF], Countdown = Rows(9, 4), DifferencePictures = Fill(20, 0x20),
            },
            Minigame = new MinigameData
            {
                VariantOfLevel = Fill(15, 1), Goals = Fill(5, 3), StartX = Fill(5, 0x40), Palettes = Fill(5, 1), ScenePalettes = Fill(5, 1), SolidFrom = Fill(5, Solid),
                ClockStart = [2, 0x32, 0x30, 2, 0x42, 0x40], BoxCorners = Rows(4, 2, 0x40), BoxQueuePlaces = [0, 5, 10, 14], PageHigh = [0x20, 0x24, 0x20, 0x24],
                ResultFigures = Rows(3, 3, 3), ResultPictures = Fill(4, 0x20), IntroColours = Fill(20, 1), CircleX = Fill(32, 0x80), CircleY = Fill(32, 0x80),
                HoleX = [.. Enumerable.Range(1, 12).Select(i => (byte)(i * 16))], HoleY = Fill(12, 0x80), MoleTimings = Rows(10, 4, 16), MolePictures = Fill(20, 0x20),
                StunFigures = Rows(9, 3, 3), SchedulePicks = new byte[16],
                Schedules = [new MoleSchedule(0xA100, [.. Enumerable.Range(1, 40).Select(i => new MoleEntry(i * 24, (byte)(i % 12), (byte)(i % 10)))])],
            },
            Sound = new SoundData([.. Enumerable.Range(0, 12).Select(i => 1700 - i * 70)], [song]),
        };
    }

    /// <summary>Writes a whole base pack of this content (pictures, palettes, content, classic data) into <paramref name="directory"/>.</summary>
    public static void WritePack(string directory, string generator)
    {
        var b = new PackBuilder(generator, null);
        b.Palettes.SystemColors = Enumerable.Range(0, 64).Select(i => $"#{i * 4:X2}{i * 2:X2}{255 - i * 3:X2}").ToList();
        for (int p = 0; p < 36; p++) b.Palettes.Screens.Add(Enumerable.Range(0, 32).ToList());
        for (int i = 0; i < 0x7C; i++) b.Frames.Layouts[$"fx.{i:x2}"] = [new FramePiece { Dx = -4, Dy = -16, Tile = i, Slot = 1 }];
        for (int bank = 0; bank < 32; bank++)
            b.AddImage(AssetPack.ChrBankPath(bank), PngImage.CreateIndexed(128, 128, [.. Enumerable.Range(0, 128 * 128).Select(i => (byte)((i / 8 + bank) & 3))], [0, 1, 2, 3]));
        b.Counts["chrBanks"] = 32;
        ContentFiles.Write(Create(), b);
        ContentFiles.WriteCheckpoints([], b);
        ClassicFiles.Write(Classic(), b);
        b.Write(directory);
    }
}

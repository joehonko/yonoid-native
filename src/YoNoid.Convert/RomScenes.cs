using YoNoid.Core.Content;
using YoNoid.RomTools;

namespace YoNoid.Converter;

/// <summary>
/// The data of the screens and scenes as readable content (N20): screen jobs, colours, texts, demos, contest, minigame.
/// Table sizes are those the original's code can index (rom-notes, N20).
/// </summary>
public static class RomScenes
{
    private const int JobTable = 0xA5F5, SourceTable = 0xA817, JobCount = 46, PaletteTable = 0xAA53, PaletteCount = 36, BankTable = 0xB099, BankCount = 27, MessageCount = 0x44;

    public static ScreenJobs Jobs(ObjectTables t)
    {
        var jobs = new ScreenJob?[JobCount];
        var sources = new JobSource?[(0xA893 - SourceTable) / 2];
        for (int n = 0; n < JobCount; n++)
        {
            int at = t.ScreenWord(JobTable + n * 2);
            if (at < 0x8000) continue;   // jobs 5 and $18 do not exist
            var writes = new List<JobWrite>();
            while (true)
            {
                byte type = t.Screen(at++);
                if (type == 0) break;
                if (type > 2) throw new InvalidDataException($"Screen job ${n:X2} has an entry of type {type}.");
                byte high = t.Screen(at++);
                if (high == 0x7F)
                {
                    writes.Add(new JobWrite(JobWriteKind.Mark, high, 0, 0));
                    continue;
                }
                byte low = t.Screen(at++), source = t.Screen(at++);
                writes.Add(new JobWrite((JobWriteKind)type, high, low, source));
                int data = t.ScreenWord(SourceTable + source * 2);
                if (data < 0x8000)
                {
                    sources[source] = new JobSource(data, 0, []);
                    continue;
                }
                byte count = t.Screen(data);
                int tiles = type == 2 ? 1 : count;
                if (sources[source] == null || sources[source]!.Tiles.Length < tiles)
                    sources[source] = new JobSource(0, count, Bytes(t.Screen, data + 1, tiles));
            }
            jobs[n] = new ScreenJob([.. writes]);
        }
        return new ScreenJobs { Jobs = jobs, Sources = sources };
    }

    public static ColourData Colours(ObjectTables t)
    {
        var palettes = new ScreenPalette[PaletteCount];
        for (int n = 0; n < PaletteCount; n++)
        {
            int at = t.ScreenWord(PaletteTable + n * 2);
            if (t.Screen(at) != 32) throw new InvalidDataException($"Palette {n} does not have 32 colours.");
            palettes[n] = new ScreenPalette(Bytes(t.Screen, at + 1, 16), Bytes(t.Screen, at + 17, 16));
        }
        var banks = new GraphicsBanks[BankCount];
        for (int n = 0; n < BankCount; n++)
        {
            int at = t.ScreenWord(BankTable + n * 2);
            banks[n] = new GraphicsBanks(t.Screen(at), t.Screen(at + 1));
        }
        return new ColourData { Palettes = palettes, Banks = banks };
    }

    public static MessageDef?[] Messages(ObjectTables t)
    {
        var messages = new MessageDef?[0x80];
        int table = t.ScreenWord(0x8005);
        for (int n = 0; n < MessageCount; n++)
        {
            int at = t.ScreenWord(table + n * 2), end = at;
            if (at == 0) continue;
            while (t.Screen(end) != 0) end++;
            messages[n] = new MessageDef(at, Bytes(t.Screen, at, end - at));
        }
        return messages;
    }

    /// <summary>The four demo lists lie one after the other; the graphics-bank table follows the last one.</summary>
    public static DemoData Demos(ObjectTables t)
    {
        int[] at = [.. Enumerable.Range(0, 4).Select(n => t.ScreenWord(0xAF3F + n * 2))];
        return new DemoData(Bytes(t.Screen, at[0], BankTable - at[0]), [.. at.Select(a => a - at[0])]);
    }

    public static SceneTables Scenes(ObjectTables t) => new()
    {
        StatusStart = Bytes(t.Fixed, 0xD9B4, 0x16), ScoreStart = Bytes(t.Fixed, 0xD9D0, 18), TallyStart = Bytes(t.Fixed, 0xD9A8, 12),
        NoMagicIcon = Bytes(t.Fixed, 0xD9CA, 6), ContinueTiles = Bytes(t.Fixed, 0xD94A, 8), StatusJobs = Bytes(t.Fixed, 0xE1B7, 7),
        TextPlaces = Rows(t.Fixed, 0xF48C, 3, 2), EndLetters = Rows(t.Fixed, 0xF6DC, 3, 5),
        ChangedBlocks = [.. Enumerable.Range(0, 6).Select(n => Bytes(t.Fixed, t.Fixed(0xDF2F + n * 2) | t.Fixed(0xDF30 + n * 2) << 8, 16))],
        HelperRows = [.. Enumerable.Range(0, 8).Select(n => Bytes(a => t.InBank(3, a), 0xB1F2 + t.InBank(3, 0xB1EA + n), 4))],
    };

    public static ContestData Contest(ObjectTables t)
    {
        byte B5(int a) => t.InBank(5, a);
        ContestCell Cell(int n, int high, int low, int colours, int x, int y) => new(B5(high + n), B5(low + n), B5(colours + n), B5(x + n), B5(y + n));
        return new ContestData
        {
            RivalOfLevel = Bytes(t.Fixed, 0xE59D, 15),
            Rivals = [.. Enumerable.Range(0, 9).Select(n => new ContestRival([t.Fixed(0xE5AC + n), t.Fixed(0xE5B5 + n), t.Fixed(0xE5BE + n)], t.Fixed(0xE5C7 + n), t.Fixed(0xE5D0 + n)))],
            CardsRemoved = Bytes(B5, 0xB18C, 15), BoardRow = Bytes(B5, 0xB19B, 7),
            DealOfLevel = Bytes(B5, 0xBD0E, 15), Deals = Rows(B5, 0xBD1D, 16, 16), PlayerCards = Rows(B5, 0xBE1D, 4, 20),
            CardValues = Bytes(B5, 0xBE6D, 11),
            CardPictures = [.. Enumerable.Range(0, 12).Select(n => t.InBankWord(5, 0xBE78 + n * 2)).Select(a => new CardPicture(a, Bytes(B5, a, 16), B5(a + 16)))],
            PlayerCells = [.. Enumerable.Range(0, 21).Select(n => Cell(n, 0xBAB0, 0xBAD6, 0xBAFC, 0xBB33, 0xBB59))],
            RivalCells = [.. Enumerable.Range(0, 18).Select(n => Cell(n, 0xBAC5, 0xBAEB, 0xBB11, 0xBB22, 0xBB48))],   // (17: the cursor runs one entry on)
            CounterWrites = Bytes(B5, 0xB0FA, 10), Countdown = Rows(B5, 0xB768, 9, 4), DifferencePictures = Bytes(B5, 0xB893, 12),
        };
    }

    public static MinigameData Minigame(ObjectTables t)
    {
        byte B5(int a) => t.InBank(5, a);
        int[] picks = [.. Enumerable.Range(0, 16).Select(n => t.InBankWord(5, 0x9591 + n * 2))];
        int[] schedules = [.. picks.Distinct().Order()];
        MoleSchedule Schedule(int at)
        {
            var moles = new List<MoleEntry>();
            for (int a = at; B5(a + 2) != 0xFF; a += 4) moles.Add(new MoleEntry(B5(a) << 8 | B5(a + 1), B5(a + 2), B5(a + 3)));
            return new MoleSchedule(at, [.. moles]);
        }
        return new MinigameData
        {
            VariantOfLevel = Bytes(B5, 0xAB34, 15),
            Goals = Bytes(t.Fixed, 0xE2BB, 5), StartX = Bytes(t.Fixed, 0xE2C0, 5), ClockStart = Bytes(t.Fixed, 0xE268, 6),
            Palettes = Bytes(t.Fixed, 0xEB4E, 5), SolidFrom = Bytes(t.Fixed, 0xEB53, 5), ScenePalettes = Bytes(t.Fixed, 0xEB58, 5),
            BoxCorners = Rows(B5, 0xA9BA, 4, 2), BoxQueuePlaces = [.. Enumerable.Range(0, 4).Select(c => B5(0xAB43 + c * 2))], PageHigh = Bytes(B5, 0xAA90, 4),
            ResultFigures = [.. Enumerable.Range(0, 3).Select(i => new[] { B5(0xABEB + i), B5(0xABEF + i), B5(0xABF3 + i) })], ResultPictures = Bytes(B5, 0xABF7, 4),
            IntroColours = Bytes(B5, 0xAC64, 20), CircleX = Bytes(B5, 0xACAA, 32), CircleY = Bytes(B5, 0xACCA, 32),
            HoleX = Bytes(B5, 0x97CB, 12), HoleY = Bytes(B5, 0x97D7, 12), MoleTimings = Rows(B5, 0x978E, 10, 4), MolePictures = Bytes(B5, 0x97B7, 20),
            StunFigures = [.. Enumerable.Range(7, 9).Select(x => new[] { B5(0x9D04 + x), B5(0x9D07 + x), B5(0x9D0A + x) })],
            Schedules = [.. schedules.Select(Schedule)], SchedulePicks = [.. picks.Select(p => (byte)Array.IndexOf(schedules, p))],
        };
    }

    private static byte[][] Rows(Func<int, byte> read, int address, int count, int size) =>
        [.. Enumerable.Range(0, count).Select(n => Bytes(read, address + n * size, size))];

    private static byte[] Bytes(Func<int, byte> read, int address, int count) => [.. Enumerable.Range(address, count).Select(read)];
}

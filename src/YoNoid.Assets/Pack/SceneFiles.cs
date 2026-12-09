using System.Text;
using System.Text.Json;
using YoNoid.Core.Content;

namespace YoNoid.Assets.Pack;

/// <summary>
/// The screens' and scenes' data in a pack (N20, docs/pack-format.md "Scenes and sound"): text files for the screen jobs,
/// messages, demos and songs, JSON for the tables. Read and written as part of <see cref="ContentFiles"/>.
/// </summary>
public static class SceneFiles
{
    public const string Jobs = "content/screen-jobs.txt", Colours = "content/colours.json", Messages = "content/messages.txt", Demos = "content/demos.txt",
        Scenes = "content/scenes.json", Contest = "content/contest.json", Minigame = "content/minigame.json",
        Sound = "content/sound.json";

    public static string SongPath(string name) => $"content/sounds/{name}.txt";

    /// <summary>The file of <see cref="Sound"/>: the 12 note periods and the song files to load (names without folder and ending).</summary>
    public sealed class SoundFile
    {
        public int[] Periods { get; set; } = [];
        public string[] Songs { get; set; } = [];
    }

    internal static void Write(GameContent content, PackBuilder pack)
    {
        Text(pack, Jobs, ScreenJobText.Write(content.Jobs));
        Json(pack, Colours, content.Colours);
        Text(pack, Messages, MessageText.Write(content.Messages));
        Text(pack, Demos, DemoText.Write(content.Demos));
        Json(pack, Scenes, content.Scenes);
        Json(pack, Contest, content.Contest);
        Json(pack, Minigame, content.Minigame);
        Json(pack, Sound, new SoundFile { Periods = content.Sound.Periods, Songs = [.. content.Sound.Files.Select(f => f.Name)] });
        foreach (var song in content.Sound.Files) Text(pack, SongPath(song.Name), SongText.Write(song));
    }

    internal static ScreenJobs LoadJobs(PackStack stack) => Parse(stack, Jobs, ScreenJobText.Read);

    internal static ColourData LoadColours(PackStack stack)
    {
        var c = FromJson<ColourData>(stack, Colours);
        foreach (var (p, n) in c.Palettes.Select((p, n) => (p, n)))
        {
            Size(Colours, $"palette {n} background", p.Background, 16);
            Size(Colours, $"palette {n} sprites", p.Sprites, 16);
        }
        AtLeast(Colours, "palettes", c.Palettes, 36);
        AtLeast(Colours, "banks", c.Banks, 27);
        return c;
    }

    internal static MessageDef?[] LoadMessages(PackStack stack) => Parse(stack, Messages, MessageText.Read);

    internal static DemoData LoadDemos(PackStack stack) => Parse(stack, Demos, DemoText.Read);

    internal static SceneTables LoadScenes(PackStack stack)
    {
        var s = FromJson<SceneTables>(stack, Scenes);
        Size(Scenes, "statusStart", s.StatusStart, 0x16);
        Size(Scenes, "scoreStart", s.ScoreStart, 18);
        Size(Scenes, "tallyStart", s.TallyStart, 12);
        Size(Scenes, "noMagicIcon", s.NoMagicIcon, 6);
        Size(Scenes, "continueTiles", s.ContinueTiles, 8);
        Size(Scenes, "statusJobs", s.StatusJobs, 7);
        Rows(Scenes, "textPlaces", s.TextPlaces, 3, 2);
        Rows(Scenes, "endLetters", s.EndLetters, 3, 5);
        Rows(Scenes, "changedBlocks", s.ChangedBlocks, 6, 16);
        Rows(Scenes, "helperRows", s.HelperRows, 8, 4);
        return s;
    }

    internal static ContestData LoadContest(PackStack stack)
    {
        var c = FromJson<ContestData>(stack, Contest);
        Size(Contest, "rivalOfLevel", c.RivalOfLevel, 15);
        AtLeast(Contest, "rivals", c.Rivals, c.RivalOfLevel.Max() + 1);
        foreach (var r in c.Rivals) Size(Contest, "a rival's colours", r.Colours, 3);
        Size(Contest, "cardsRemoved", c.CardsRemoved, 15);
        Size(Contest, "boardRow", c.BoardRow, 7);
        Size(Contest, "dealOfLevel", c.DealOfLevel, 15);
        Rows(Contest, "deals", c.Deals, 16, 16);
        Rows(Contest, "playerCards", c.PlayerCards, 4, 20);
        Size(Contest, "cardValues", c.CardValues, 11);
        Size(Contest, "cardPictures", c.CardPictures, 12);
        foreach (var p in c.CardPictures) Size(Contest, "a card picture", p.Tiles, 16);
        Size(Contest, "playerCells", c.PlayerCells, 21);
        Size(Contest, "rivalCells", c.RivalCells, 18);
        Size(Contest, "counterWrites", c.CounterWrites, 10);
        Rows(Contest, "countdown", c.Countdown, 9, 4);
        AtLeast(Contest, "differencePictures", c.DifferencePictures, 12);
        if (c.Deals.Concat(c.PlayerCards).Any(r => r.Any(card => card > 6))) throw new InvalidDataException($"{Contest}: a card dealt is not 0-6.");
        // A rival card of 0 is a taken one: a whole deal of them would be searched for ever.
        if (c.Deals.Any(r => r.Contains((byte)0))) throw new InvalidDataException($"{Contest}: the rival's deals need cards 1-6.");
        return c;
    }

    internal static MinigameData LoadMinigame(PackStack stack)
    {
        var m = FromJson<MinigameData>(stack, Minigame);
        Size(Minigame, "variantOfLevel", m.VariantOfLevel, 15);
        if (m.VariantOfLevel.Any(v => v > 4)) throw new InvalidDataException($"{Minigame}: a variant is not 0-4.");
        foreach (var (what, table) in new[] { ("goals", m.Goals), ("startX", m.StartX), ("palettes", m.Palettes), ("scenePalettes", m.ScenePalettes), ("solidFrom", m.SolidFrom) })
            Size(Minigame, what, table, 5);
        Size(Minigame, "clockStart", m.ClockStart, 6);
        Rows(Minigame, "boxCorners", m.BoxCorners, 4, 2);
        Size(Minigame, "boxQueuePlaces", m.BoxQueuePlaces, 4);
        Size(Minigame, "pageHigh", m.PageHigh, 4);
        Rows(Minigame, "resultFigures", m.ResultFigures, 3, 3);
        Size(Minigame, "resultPictures", m.ResultPictures, 4);
        Size(Minigame, "introColours", m.IntroColours, 20);
        Size(Minigame, "circleX", m.CircleX, 32);
        Size(Minigame, "circleY", m.CircleY, 32);
        Size(Minigame, "holeX", m.HoleX, 12);
        Size(Minigame, "holeY", m.HoleY, 12);
        Rows(Minigame, "moleTimings", m.MoleTimings, 10, 4);
        Size(Minigame, "molePictures", m.MolePictures, 20);
        Rows(Minigame, "stunFigures", m.StunFigures, 9, 3);
        Size(Minigame, "schedulePicks", m.SchedulePicks, 16);
        AtLeast(Minigame, "schedules", m.Schedules, m.SchedulePicks.Max() + 1);
        if (m.Schedules.Select(s => s.ClassicAddress).Distinct().Count() != m.Schedules.Length) throw new InvalidDataException($"{Minigame}: two schedules have the same classicAddress.");
        foreach (var s in m.Schedules)
        {
            if (s.Moles.Length > 63) throw new InvalidDataException($"{Minigame}: a schedule holds at most 63 moles.");
            if (s.Moles.Any(e => e.Hole > 11 || e.Kind > 9)) throw new InvalidDataException($"{Minigame}: a mole's hole is not 0-11 or its kind not 0-9.");
        }
        return m;
    }

    internal static SoundData LoadSound(PackStack stack)
    {
        var file = FromJson<SoundFile>(stack, Sound);
        var songs = file.Songs.Select(name => Parse(stack, SongPath(name), text => SongText.Read(name, text))).ToList();
        try { return new SoundData(file.Periods, songs); }
        catch (FormatException e) { throw new InvalidDataException($"{Sound}: {e.Message}", e); }
    }

    private static void Rows(string path, string what, byte[][] rows, int count, int size)
    {
        Size(path, what, rows, count);
        foreach (var row in rows) Size(path, $"a row of {what}", row, size);
    }

    private static string ReadText(PackStack stack, string path) =>
        File.ReadAllText((stack.Owner(path) ?? throw new FileNotFoundException($"No pack holds {path}.")).PathOf(path));

    private static T Parse<T>(PackStack stack, string path, Func<string, T> parse)
    {
        try { return parse(ReadText(stack, path)); }
        catch (FormatException e) { throw new InvalidDataException($"{path}: {e.Message}", e); }
    }

    private static T FromJson<T>(PackStack stack, string path) =>
        JsonSerializer.Deserialize<T>(ReadText(stack, path), ContentFiles.Json) ?? throw new InvalidDataException($"{path} is empty.");

    private static void Size<T>(string path, string what, T[] list, int size)
    {
        if (list == null || list.Length != size) throw new InvalidDataException($"{path}: {what} needs {size} values, has {list?.Length ?? 0}.");
    }

    private static void AtLeast<T>(string path, string what, T[] list, int size)
    {
        if (list == null || list.Length < size) throw new InvalidDataException($"{path}: {what} needs at least {size} entries, has {list?.Length ?? 0}.");
    }

    private static void Text(PackBuilder pack, string path, string text) => pack.Add(path, Encoding.UTF8.GetBytes(text));

    private static void Json<T>(PackBuilder pack, string path, T value) =>
        pack.Add(path, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, ContentFiles.Json) + "\n"));
}

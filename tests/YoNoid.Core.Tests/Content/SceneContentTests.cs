using YoNoid.Core.Content;
using YoNoid.Converter;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Content;

/// <summary>N20: the screens' and scenes' data loaded from a pack gives back the original's bytes, read here from the ROM at the original's addresses.</summary>
[Trait("Category", "Rom")]
public class SceneContentTests
{
    private static (GameContent Content, ObjectTables Rom) Load()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        return (TestContent.For(rom), new ObjectTables(rom));
    }

    private static byte[] Screen(ObjectTables t, int address, int count) => [.. Enumerable.Range(address, count).Select(t.Screen)];

    [SkippableFact]
    public void Screen_jobs_give_the_original_bytes()
    {
        var (c, t) = Load();
        Assert.Equal(46, c.Jobs.Jobs.Length);
        for (int n = 0; n < 46; n++)
        {
            int at = t.ScreenWord(0xA5F5 + n * 2);
            if (c.Jobs.Jobs[n] is not { } job)
            {
                Assert.True(n is 5 or 0x18);
                continue;
            }
            var bytes = new List<byte>();
            foreach (var w in job.Writes)
            {
                if (w.Kind == JobWriteKind.Mark)
                {
                    bytes.AddRange([1, w.High]);
                    continue;
                }
                bytes.AddRange([(byte)w.Kind, w.High, w.Low, w.Source]);
                var s = c.Jobs.Source(w.Source);
                int data = t.ScreenWord(0xA817 + w.Source * 2);
                if (data < 0x8000) Assert.Equal(data, s.Memory);
                else
                {
                    Assert.Equal((0, t.Screen(data)), (s.Memory, s.Count));
                    Assert.Equal(Screen(t, data + 1, w.Kind == JobWriteKind.Fill ? 1 : s.Count), w.Kind == JobWriteKind.Fill ? s.Tiles[..1] : s.Tiles);
                }
            }
            bytes.Add(0);
            Assert.Equal(Screen(t, at, bytes.Count), bytes);
        }
    }

    [Fact]
    public void Screen_job_text_reports_its_errors()
    {
        Assert.Equal(new JobWrite(JobWriteKind.Copy, 0xA3, 0x02, 1), ScreenJobText.Read("job 0\ncopy $2302 down source 1   # a column\nsource 1 tiles $10 $11").Jobs[0]!.Writes[0]);
        Assert.Contains("line 2", Assert.Throws<FormatException>(() => ScreenJobText.Read("job 0\npaint $2000")).Message);
        Assert.Contains("no source $01", Assert.Throws<FormatException>(() => ScreenJobText.Read("job 0\nfill $2000 across source 1")).Message);
        Assert.Contains("can only fill", Assert.Throws<FormatException>(() => ScreenJobText.Read("job 0\ncopy $2000 across source 1\nsource 1 repeat 4 0")).Message);
    }

    [SkippableFact]
    public void Colours_give_the_original_bytes()
    {
        var (c, t) = Load();
        for (int n = 0; n < 36; n++)
            Assert.Equal(Screen(t, t.ScreenWord(0xAA53 + n * 2) + 1, 32), Enumerable.Range(0, 32).Select(i => c.Colours.Colour(n, i)));
        for (int n = 0; n < 27; n++)
            Assert.Equal(Screen(t, t.ScreenWord(0xB099 + n * 2), 2), new[] { c.Colours.Banks[n].Sprites, c.Colours.Banks[n].Background });
    }

    private static byte[] Fixed(ObjectTables t, int address, int count) => [.. Enumerable.Range(address, count).Select(t.Fixed)];

    [SkippableFact]
    public void Messages_give_the_original_bytes()
    {
        var (c, t) = Load();
        int table = t.ScreenWord(0x8005), found = 0;
        for (int n = 0; n < 0x44; n++)
        {
            int at = t.ScreenWord(table + n * 2);
            if (c.Messages[n] is not { } m)
            {
                Assert.Equal(0, at);
                continue;
            }
            found++;
            Assert.Equal(at, m.ClassicAddress);
            Assert.Equal(Screen(t, at, m.Characters.Length + 1), (byte[])[.. m.Characters, .. new byte[1]]);
        }
        Assert.Equal(62, found);
    }

    [Fact]
    public void Message_text_is_written_as_it_looks()
    {
        var m = MessageText.Read("# a comment\nmessage $05 at $B000\n\"It's hot, OK?\"\n\" Yes<5F>!. \"\n")[5]!;
        Assert.Equal((byte[])[0x49, 0x74, 0x20, 0x73, 0xFE, 0x68, 0x6F, 0x74, 0x5B, 0xFE, 0x4F, 0x4B, 0x5D, 0xFF, 0xFE, 0x59, 0x65, 0x73, 0x5F, 0x5E, 0x5C, 0xFE], m.Characters);
        Assert.Contains("line 2", Assert.Throws<FormatException>(() => MessageText.Read("message 1 at 0\n\"a;b\"")).Message);
        Assert.Throws<FormatException>(() => MessageText.Read("message 1 at 0\n\"" + new string('a', 200) + "\""));
        Assert.Throws<FormatException>(() => MessageText.Read("message 1 at 0"));
    }

    [SkippableFact]
    public void Demos_give_the_original_bytes()
    {
        var (c, t) = Load();
        int first = t.ScreenWord(0xAF3F);
        Assert.Equal(Screen(t, first, 0xB099 - first), c.Demos.Bytes);
        for (int n = 0; n < 4; n++) Assert.Equal(t.ScreenWord(0xAF3F + n * 2) - first, c.Demos.Starts[n]);
        Assert.Throws<FormatException>(() => DemoText.Read("demo 1 first 1\njump 3\nend 0"));
    }

    [SkippableFact]
    public void Scene_tables_give_the_original_bytes()
    {
        var (c, t) = Load();
        var s = c.Scenes;
        Assert.Equal(Fixed(t, 0xD94A, 8), s.ContinueTiles);
        Assert.Equal(Fixed(t, 0xD9A8, 12 + 0x16 + 6 + 18), (byte[])[.. s.TallyStart, .. s.StatusStart, .. s.NoMagicIcon, .. s.ScoreStart]);
        Assert.Equal(Fixed(t, 0xE1B0, 14), (byte[])[.. Enumerable.Range(0, 7).Select(bit => (byte)~(0x80 >> bit)), .. s.StatusJobs]);
        Assert.Equal(Fixed(t, 0xF48C, 6), s.TextPlaces.SelectMany(r => r));
        Assert.Equal(Fixed(t, 0xF6DC, 15), s.EndLetters.SelectMany(r => r));
        for (int n = 0; n < 6; n++)
            Assert.Equal(Fixed(t, t.Fixed(0xDF2F + n * 2) | t.Fixed(0xDF30 + n * 2) << 8, 17), (byte[])[.. s.ChangedBlocks[n], .. new byte[] { 0xFF }]);
        for (int n = 0; n < 8; n++)
            for (int i = 0; i < 4; i++) Assert.Equal(t.InBank(3, 0xB1F2 + t.InBank(3, 0xB1EA + n) + i), s.HelperRows[n][i]);
    }

    [SkippableFact]
    public void Contest_tables_give_the_original_bytes()
    {
        var (c, t) = Load();
        var d = c.Contest;
        byte[] B5(int address, int count) => [.. Enumerable.Range(address, count).Select(a => t.InBank(5, a))];
        byte[] From<T>(IEnumerable<T> list, Func<T, byte> value) => [.. list.Select(value)];
        Assert.Equal(Fixed(t, 0xE59D, 15), d.RivalOfLevel);
        for (int i = 0; i < 3; i++) Assert.Equal(Fixed(t, 0xE5AC + 9 * i, 9), From(d.Rivals, r => r.Colours[i]));
        Assert.Equal(Fixed(t, 0xE5C7, 9), From(d.Rivals, r => r.Picture));
        Assert.Equal(Fixed(t, 0xE5D0, 9), From(d.Rivals, r => r.SpriteBank));
        Assert.Equal(B5(0xB0FA, 10), d.CounterWrites);
        Assert.Equal(B5(0xB18C, 15 + 7), (byte[])[.. d.CardsRemoved, .. d.BoardRow]);
        Assert.Equal(B5(0xB768, 36), d.Countdown.SelectMany(r => r));
        Assert.Equal(B5(0xB893, 12), d.DifferencePictures);
        Assert.Equal(B5(0xBAB0, 21), From(d.PlayerCells, x => x.High));
        Assert.Equal(B5(0xBAC5, 18), From(d.RivalCells, x => x.High));
        Assert.Equal(B5(0xBAD6, 21), From(d.PlayerCells, x => x.Low));
        Assert.Equal(B5(0xBAEB, 18), From(d.RivalCells, x => x.Low));
        Assert.Equal(B5(0xBAFC, 21), From(d.PlayerCells, x => x.ColoursLow));
        Assert.Equal(B5(0xBB11, 18), From(d.RivalCells, x => x.ColoursLow));
        Assert.Equal(B5(0xBB22, 18), From(d.RivalCells, x => x.CursorX));
        Assert.Equal(B5(0xBB33, 21), From(d.PlayerCells, x => x.CursorX));
        Assert.Equal(B5(0xBB48, 18), From(d.RivalCells, x => x.CursorY));
        Assert.Equal(B5(0xBB59, 21), From(d.PlayerCells, x => x.CursorY));
        Assert.Equal(B5(0xBD0E, 15 + 256 + 80 + 11), (byte[])[.. d.DealOfLevel, .. d.Deals.SelectMany(r => r), .. d.PlayerCards.SelectMany(r => r), .. d.CardValues]);
        Assert.Equal(B5(0xBE78, 24), d.CardPictures.SelectMany(p => new[] { (byte)p.ClassicAddress, (byte)(p.ClassicAddress >> 8) }));
        foreach (var p in d.CardPictures) Assert.Equal(B5(p.ClassicAddress, 17), (byte[])[.. p.Tiles, p.Colours]);
    }

    [SkippableFact]
    public void Minigame_tables_give_the_original_bytes()
    {
        var (c, t) = Load();
        var d = c.Minigame;
        byte[] B5(int address, int count) => [.. Enumerable.Range(address, count).Select(a => t.InBank(5, a))];
        Assert.Equal(Fixed(t, 0xE268, 6), d.ClockStart);
        Assert.Equal(Fixed(t, 0xE2BB, 10), (byte[])[.. d.Goals, .. d.StartX]);
        Assert.Equal(Fixed(t, 0xEB4E, 15), (byte[])[.. d.Palettes, .. d.SolidFrom, .. d.ScenePalettes]);
        Assert.Equal(B5(0xA9BA, 8), d.BoxCorners.SelectMany(r => r));
        Assert.Equal(B5(0xAA90, 4), d.PageHigh);
        Assert.Equal(B5(0xAB34, 15), d.VariantOfLevel);
        for (int i = 0; i < 4; i++) Assert.Equal(t.InBank(5, 0xAB43 + i * 2), d.BoxQueuePlaces[i]);
        for (int i = 0; i < 3; i++) Assert.Equal(B5(0xABEB + i * 4, 3), d.ResultFigures.Select(r => r[i]));
        Assert.Equal(B5(0xABF7, 4), d.ResultPictures);
        Assert.Equal(B5(0xAC64, 20), d.IntroColours);
        Assert.Equal(B5(0xACAA, 64), (byte[])[.. d.CircleX, .. d.CircleY]);
        Assert.Equal(B5(0x978E, 40), d.MoleTimings.SelectMany(r => r));
        Assert.Equal(B5(0x97B7, 20 + 24), (byte[])[.. d.MolePictures, .. d.HoleX, .. d.HoleY]);
        for (int i = 0; i < 3; i++) Assert.Equal(B5(0x9D0B + i * 3, 9), d.StunFigures.Select(r => r[i]));
        Assert.Equal(B5(0x9591, 32), d.SchedulePicks.Select(p => d.Schedules[p].ClassicAddress).SelectMany(a => new[] { (byte)a, (byte)(a >> 8) }));
        foreach (var s in d.Schedules)
        {
            byte[] bytes = [.. s.Moles.SelectMany(m => new[] { (byte)(m.Time >> 8), (byte)m.Time, m.Hole, m.Kind })];
            Assert.Equal(B5(s.ClassicAddress, bytes.Length), bytes);
            Assert.Equal(0xFF, t.InBank(5, s.ClassicAddress + bytes.Length + 2));
        }
    }

    [SkippableFact]
    public void Songs_give_the_original_bytes_at_the_original_addresses()
    {
        var (c, t) = Load();
        int bytes = 0;
        foreach (var file in c.Sound.Files)
            foreach (var block in file.Blocks)
            {
                Assert.Equal(block.Room, block.Items.Sum(i => i.Length));
                for (int a = block.Address; a < block.Address + block.Room; a++) Assert.Equal(t.Screen(a), c.Sound.Read(a));
                bytes += block.Room;
            }
        Assert.True(bytes >= 9000, $"{bytes} bytes");
        for (int n = 0; n < 0x37; n++)
        {
            int at = t.ScreenWord(0x8009 + n * 2);
            var tracks = c.Sound.Sounds[n]!;
            Assert.Equal(t.Screen(at) & 7, tracks.Length);
            foreach (var track in tracks)
            {
                Assert.Equal(((byte)(t.Screen(at) >> 4 & 7), (t.Screen(at) & 0x80) != 0, t.ScreenWord(at + 1)), (track.Channel, track.Notes, track.Address));
                at += 3;
            }
        }
        for (int n = 0x37; n < SoundData.SoundCount; n++) Assert.Null(c.Sound.Sounds[n]);
        for (int n = 0; n < 12; n++) Assert.Equal(t.Screen(0xB67C + n * 2) << 8 | t.Screen(0xB67D + n * 2), c.Sound.Periods[n]);
        for (int n = 0; n < 8; n++) Assert.Equal(t.Screen(0xB603 + n) + 1, SongText.Lengths[n]);
        for (int n = 0; n < 5; n++) Assert.Equal(t.Screen(0xB25F + n), n * 0x13);   // the engine's slot of each channel
    }

    private const string Song = """
        sound $40
          track pulse1 notes top

        at $9000 room 99
        top:
          voice 6 $B4 1 $21
          unit 6  o3  c x4  f# x2.   # a comment
          rest x1
          repeat forever top
        """;

    [Fact]
    public void A_song_assembles_from_its_text_and_moves_when_it_outgrows_its_room()
    {
        var periods = Enumerable.Range(1, 12).ToArray();
        byte[] expected = [0xFC, 6, 0xB4, 1, 0x21, 0xD6, 0xF3, 0x02, 0x69, 0xE0, 0xFE, 0xFF, 0x00, 0x90];
        var sounds = new SoundData(periods, [SongText.Read("new", Song)]);
        Assert.Equal(0x9000, sounds.Sounds[0x40]![0].Address);
        Assert.Equal(expected, Enumerable.Range(0x9000, expected.Length).Select(sounds.Read));

        sounds = new SoundData(periods, [SongText.Read("new", Song.Replace("room 99", "room 10"))]);
        expected[^1] = 0xC0;
        Assert.Equal(0xC000, sounds.Sounds[0x40]![0].Address);
        Assert.Equal(expected, Enumerable.Range(0xC000, expected.Length).Select(sounds.Read));
    }

    [Theory]
    [InlineData("rest x1", "rest x3", "not a length")]
    [InlineData("rest x1", "h x1", "not understood: h")]
    [InlineData("rest x1", "o3", "must be followed by its note")]
    [InlineData("forever top", "forever there", "no label there")]
    [InlineData("repeat forever top", "", "must close with end")]
    [InlineData("pulse1", "drums", "no channel named drums")]
    public void Song_text_reports_its_errors(string from, string to, string message) =>
        Assert.Contains(message, Assert.Throws<FormatException>(() => SongText.Read("new", Song.Replace(from, to))).Message);

    [Fact]
    public void Two_songs_cannot_share_a_place_or_a_number()
    {
        var periods = new int[12];
        Assert.Contains("twice", Assert.Throws<FormatException>(() => new SoundData(periods, [SongText.Read("a", Song), SongText.Read("b", Song.Replace("$9000", "$9100"))])).Message);
        Assert.Contains("already used", Assert.Throws<FormatException>(() => new SoundData(periods, [SongText.Read("a", Song), SongText.Read("b", Song.Replace("$40", "$41"))])).Message);
    }
}

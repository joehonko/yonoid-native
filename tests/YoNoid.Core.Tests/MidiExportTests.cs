using System.Text;
using YoNoid.Converter;
using YoNoid.Core.Audio;
using YoNoid.Core.Content;
using YoNoid.Core.Tests.Content;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>N21: the songs as MIDI files.</summary>
public class MidiExportTests
{
    private static readonly int[] Periods = [1710, 1614, 1524, 1438, 1358, 1281, 1209, 1142, 1078, 1017, 960, 906];

    private static SongNotes Collect(string text) => MidiExport.Collect(new SoundData(Periods, [SongText.Read("song", text)]), 0x20);

    /// <summary>What a MIDI file says: ticks per quarter, microseconds per quarter, markers and the notes by channel (start and length in ticks).</summary>
    private sealed record Midi(int Division, int Tempo, List<(int Tick, string Text)> Markers, Dictionary<int, List<(int Start, int Length, int Key, int Velocity)>> Notes, int Tracks);

    private static Midi Parse(byte[] file)
    {
        int at = 0;
        int Big(int count)
        {
            int v = 0;
            while (count-- > 0) v = v << 8 | file[at++];
            return v;
        }
        string Tag() { at += 4; return Encoding.ASCII.GetString(file, at - 4, 4); }
        int Delta()
        {
            int v = 0;
            byte b;
            do { b = file[at++]; v = v << 7 | b & 0x7F; } while ((b & 0x80) != 0);
            return v;
        }
        Assert.Equal(("MThd", 6, 1), (Tag(), Big(4), Big(2)));
        int tracks = Big(2), division = Big(2), tempo = 0;
        var markers = new List<(int, string)>();
        var notes = new Dictionary<int, List<(int, int, int, int)>>();
        for (int t = 0; t < tracks; t++)
        {
            Assert.Equal("MTrk", Tag());
            int end = Big(4) + at, tick = 0;
            bool closed = false;
            var sounding = new Dictionary<(int, int), (int Start, int Velocity)>();
            while (at < end)
            {
                Assert.False(closed);
                tick += Delta();
                int status = file[at++], channel = status & 0x0F;
                if (status == 0xFF)
                {
                    int type = file[at++], length = Delta();
                    if (type == 0x51) tempo = file[at] << 16 | file[at + 1] << 8 | file[at + 2];
                    if (type == 0x06) markers.Add((tick, Encoding.ASCII.GetString(file, at, length)));
                    closed = type == 0x2F;
                    at += length;
                }
                else if (status >> 4 == 0xC) at++;
                else
                {
                    int key = file[at++], velocity = file[at++];
                    Assert.True(key < 128 && velocity < 128);
                    if (status >> 4 == 9) sounding.Add((channel, key), (tick, velocity));   // throws when the note is still on
                    else
                    {
                        Assert.Equal(8, status >> 4);
                        Assert.True(sounding.Remove((channel, key), out var on));
                        if (!notes.TryGetValue(channel, out var list)) notes[channel] = list = [];
                        list.Add((on.Start, tick - on.Start, key, on.Velocity));
                    }
                }
            }
            Assert.True(closed && at == end);
            Assert.Empty(sounding);   // every note has an end
        }
        Assert.Equal(file.Length, at);
        return new Midi(division, tempo, markers, notes, tracks);
    }

    [Fact]
    public void A_song_becomes_its_notes()
    {
        var song = Collect("sound $20\n  track pulse1 notes a\n  track triangle notes b\n  track noise plain c\nat $9000 room 99\n"
            + "a:\n  voice 8 $BF 0 $00\n  o4  c x2  rest x1  level 5  f# x1.\n  tempo 6\n  o5  a x4\n  end\n"
            + "b:\n  voice 8 $FF 0 $00\n  o4  c x4\n  end\n"
            + "c:\n  voice 8 $30\n  noise $F1 $01  noise $01 $01  noise $81 $07  noise $81 $0A\n  end\n");
        Assert.Equal([new SongNote(0, 16, 60, 127), new(24, 12, 66, 67), new(36, 24, 81, 67)], song.Voices[0]);
        Assert.Equal([new SongNote(0, 32, 48, 109)], song.Voices[2]);   // an octave lower than a pulse
        Assert.Equal([new SongNote(0, 8, 42, 127), new(16, 8, 38, 85), new(24, 8, 36, 85)], song.Voices[3]);
        Assert.Equal((60, null), (song.Frames, song.LoopStart));
        var midi = Parse(MidiExport.ToMidi(song, "test"));
        Assert.Equal(4, midi.Tracks);   // the silent pulse 2 has none
        Assert.Empty(midi.Markers);
        Assert.Equal(song.Voices[0].Select(n => (n.Start * 12, n.Length * 12, n.Key, n.Velocity)), midi.Notes[0]);
        Assert.Equal(32, song.FramesPerQuarter);
        // A frame lasts as long as in the game.
        Assert.Equal(1 / 60.0988, midi.Tempo / 1e6 / midi.Division * 12, 6);
    }

    /// <summary>The song stops where it starts over, also with a repeat inside and a command before the closing repeat.</summary>
    [Fact]
    public void A_looping_song_runs_once_through_its_loop()
    {
        var song = Collect("sound $20\n  track pulse1 notes a\nat $9000 room 99\na:\n  voice 4 $BF 0 $00\n  o4  c x4\nb:\n  o4  d x1\n  repeat 2 b\n  e x1\n  tempo 4\n  repeat forever b\n");
        Assert.Equal([60, 62, 62, 62, 64], song.Voices[0].Select(n => n.Key).Take(5));
        Assert.Equal(16, song.Frames - song.LoopStart);   // d d d e, 4 frames each
        Assert.Equal(["loop start", "loop end"], Parse(MidiExport.ToMidi(song, "test")).Markers.Select(m => m.Text));
    }

    /// <summary>Every song of the game: the file reads back, and each note has the pitch the engine set in the sound registers on that frame.</summary>
    [SkippableFact]
    [Trait("Category", "Rom")]
    public void Every_song_of_the_game_exports_with_the_pitches_it_plays()
    {
        var content = TestContent.For(NesRom.Load(Fixtures.Require(Fixtures.RomPath)));
        for (int number = 0x20; number <= 0x36; number++)
        {
            var song = MidiExport.Collect(content.Sound, number);
            byte[] file = MidiExport.ToMidi(song, "x");
            Assert.Equal(file, MidiExport.ToMidi(MidiExport.Collect(content.Sound, number), "x"));
            var midi = Parse(file);
            Assert.Equal(song.Voices.Sum(v => v.Count), midi.Notes.Values.Sum(v => v.Count));
            Assert.True(song.Voices.Sum(v => v.Count) > 20);

            var engine = new SoundEngine(content.Sound);
            engine.Request((byte)number);
            var registers = new byte[0x20];
            var starts = Enumerable.Range(0, 3).Select(v => song.Voices[v].ToDictionary(n => n.Start)).ToArray();
            for (int frame = 0; frame < song.Frames; frame++)
            {
                engine.Update();
                foreach (var w in engine.Writes) registers[w.Address & 0x1F] = w.Value;
                engine.Writes.Clear();
                for (int v = 0; v < 3; v++)
                {
                    if (!starts[v].TryGetValue(frame, out var note)) continue;
                    int period = registers[4 * v + 2] | (registers[4 * v + 3] & 7) << 8;
                    // In period steps: the hardware cannot hit the note exactly and "detune" adds one. A semitone is 3.5 steps or more here.
                    double exact = Apu.CpuClock / ((v == 2 ? 32 : 16) * 440 * Math.Pow(2, (note.Key - 69) / 12.0)) - 1;
                    Assert.True(Math.Abs(period - exact) < 2 + 0.01 * exact, $"song ${number:X2} voice {v} frame {frame}: key {note.Key} is period {exact:F1}, {period} played");
                }
            }
        }
    }
}

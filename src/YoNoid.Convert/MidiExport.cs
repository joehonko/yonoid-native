using System.Text;
using YoNoid.Core.Audio;
using YoNoid.Core.Content;

namespace YoNoid.Converter;

/// <summary>One note of a song: when it starts and how long it lasts (frames), its MIDI key and strength (1-127).</summary>
public readonly record struct SongNote(int Start, int Length, int Key, int Velocity);

/// <summary>A song as notes: one list per voice (pulse 1, pulse 2, triangle, noise), its length and where it loops to (null: it ends).</summary>
public sealed record SongNotes(List<SongNote>[] Voices, int Frames, int? LoopStart, int FramesPerQuarter);

/// <summary>
/// N21: the songs as MIDI files, from the readable songs of a pack. The ported engine plays a song and every note it
/// starts is written down, so lengths, tempo changes and repeats are the game's to the frame. A song runs once through
/// its loop. Left out: fades inside a note, detune and sweeps. The notes are the original's music, so the files stay
/// in packs/generated/ (never committed).
/// </summary>
public static class MidiExport
{
    private const double StepRate = 60.0988;
    private const int MaxFrames = 10 * 60 * 60;
    private const int TicksPerFrame = 12;
    private const int Slots = 4, SlotSize = 0x13;
    // Places in an engine slot (SoundEngine).
    private const int Flags = 1, Pointer = 2, Duration = 4, Unit = 5, Volume = 6, BaseVolume = 7, Octave = 0xA, LoopCount = 0xD, InnerCount = 0xE, LoopAddress = 0xF, ReturnAddress = 0x11;
    private const int ClosedHat = 42, Snare = 38, Kick = 36;

    /// <summary>Plays a song and collects its notes, up to its end or to the moment it starts to repeat.</summary>
    public static SongNotes Collect(SoundData songs, int song)
    {
        var engine = new SoundEngine(songs);
        engine.Request((byte)song);
        var voices = Enumerable.Range(0, Slots).Select(_ => new List<SongNote>()).ToArray();
        var seen = new Dictionary<string, int>();
        var units = new Dictionary<int, int>();   // frames per unit -> frames played with it, over the melodic voices
        var before = new byte[Slots * SlotSize];
        int frame = 0, end = 0;
        int? loop = null;
        for (; frame < MaxFrames; frame++)
        {
            engine.Ram.AsSpan(0, before.Length).CopyTo(before);
            engine.Update();
            engine.Writes.Clear();
            if (Enumerable.Range(0, Slots).All(v => engine.SoundOn(v) == 0)) break;
            string state = State(songs, engine.Ram);
            if (seen.TryGetValue(state, out int first))
            {
                loop = first;
                break;
            }
            seen.Add(state, frame);
            for (int v = 0; v < Slots; v++)
            {
                var slot = engine.Ram.AsSpan(v * SlotSize, SlotSize);
                // A note starts on the frame the one before it runs out.
                if (slot[0] == 0 || before[v * SlotSize + Duration] != 1) continue;
                int length = slot[Duration] == 0 ? 256 : slot[Duration];
                int at = slot[Pointer] | slot[Pointer + 1] << 8;
                if (v < 3 && (slot[Flags] & 0x80) != 0) units[slot[Unit]] = units.GetValueOrDefault(slot[Unit]) + length;
                end = Math.Max(end, frame + length);
                if (Note(songs, v, slot, at) is var (key, velocity)) voices[v].Add(new SongNote(frame, length, key, velocity));
            }
        }
        if (frame == MaxFrames) throw new InvalidOperationException($"song ${song:X2} neither ends nor repeats within 10 minutes");
        if (loop == null) frame = Math.Max(frame, end);
        // A note that sounds on past the place where the song starts over ends there.
        foreach (var list in voices)
            for (int i = 0; i < list.Count; i++)
                if (list[i].Start + list[i].Length > frame) list[i] = list[i] with { Length = frame - list[i].Start };
        // The unit most of the song is written in is taken as a sixteenth, or a shorter note when that would be too fast a beat.
        int quarter = 4 * (units.Count == 0 ? 8 : units.OrderByDescending(u => u.Value).ThenBy(u => u.Key).First().Key);
        while (quarter < 20) quarter *= 2;
        while (quarter > 60 && quarter % 2 == 0) quarter /= 2;
        return new SongNotes(voices, frame, loop, quarter);
    }

    /// <summary>The note a slot has just started (the stream position stands after it); null for a rest or a silent one.</summary>
    private static (int Key, int Velocity)? Note(SoundData songs, int voice, ReadOnlySpan<byte> slot, int at)
    {
        bool constant = (slot[BaseVolume] & 0x10) != 0;   // else the hardware fades the note out from full volume
        if (voice == 3)
        {
            bool steady = (slot[Volume] & 0x10) != 0;
            int strength = steady ? slot[Volume] & 0x0F : 12;
            if (strength == 0) return null;
            int pitch = songs.Read(at - 1) & 0x0F;   // 0 = the brightest noise, 15 = the darkest
            return (pitch <= 3 ? ClosedHat : pitch <= 7 ? Snare : Kick, Velocity(strength));
        }
        if ((slot[Flags] & 0x80) == 0) return null;   // raw tones: no song of the game has them on these voices
        int note = songs.Read(at - 1);
        if (note >> 4 >= 12) return null;
        int level = voice == 2 ? 12 : constant ? slot[BaseVolume] & 0x0F : 12;   // the triangle has one strength
        if (level == 0) return null;
        // Octave byte 4 is the lowest (o2, its C is MIDI 36); the triangle sounds an octave lower for the same period.
        int key = 36 + (note >> 4) + 12 * (4 - slot[Octave]) - (voice == 2 ? 12 : 0);
        return (key, Velocity(level));
    }

    private static int Velocity(int level) => 37 + 6 * level;   // 1-15 -> 43-127

    /// <summary>
    /// What decides how the song goes on. The pass counter and the place of a "repeat forever" are left out: they count
    /// on with every pass, though nothing depends on them.
    /// </summary>
    private static string State(SoundData songs, byte[] ram)
    {
        var sb = new StringBuilder();
        for (int x = 0; x < Slots * SlotSize; x += SlotSize)
        {
            if (ram[x] == 0)
            {
                sb.Append("-;");
                continue;
            }
            bool forever = (ram[x + Flags] & 0x10) != 0 && RepeatsForever(songs, ram[x + LoopAddress] | ram[x + LoopAddress + 1] << 8, (ram[x + Flags] & 0x80) != 0);
            bool looping = (ram[x + Flags] & 0x10) != 0 && !forever;
            bool called = (ram[x + Flags] & 0x20) != 0;
            sb.Append(ram[x + Flags] & 0xEF).Append(',').Append(ram[x + Pointer] | ram[x + Pointer + 1] << 8).Append(',').Append(ram[x + Duration]).Append(',')
                .Append(ram[x + Unit]).Append(',').Append(ram[x + BaseVolume]).Append(',').Append(ram[x + Octave]).Append(',')
                // Once a "repeat forever" has the first counter, the repeats inside it count in the second.
                .Append(looping ? ram[x + LoopCount] : ram[x + InnerCount]).Append(',').Append(looping ? ram[x + InnerCount] : 0).Append(',')
                .Append(called ? ram[x + ReturnAddress] | ram[x + ReturnAddress + 1] << 8 : 0).Append(';');
        }
        return sb.ToString();
    }

    /// <summary>The engine keeps where it started reading when it met the repeat: commands may stand before the repeat itself.</summary>
    private static bool RepeatsForever(SoundData songs, int at, bool notes)
    {
        while (true)
        {
            switch (songs.Read(at))
            {
                case 0xF8 or 0xFA or 0xFB: at += 2; break;
                case 0xFC: at += notes ? 5 : 3; break;
                default: return songs.Read(at) == 0xFE && songs.Read(at + 1) == 0xFF;
            }
        }
    }

    /// <summary>A standard MIDI file (format 1): a track with name, tempo and loop markers, then one per voice that plays.</summary>
    public static byte[] ToMidi(SongNotes song, string name)
    {
        (string Name, int Channel, int Program)[] parts =
        [
            ("Pulse 1", 0, 80),      // square lead
            ("Pulse 2", 1, 80),
            ("Triangle", 2, 38),     // synth bass
            ("Noise", 9, 0),         // the drum channel
        ];
        int tempo = (int)Math.Round(song.FramesPerQuarter / StepRate * 1_000_000);
        var head = new List<(int Tick, int Order, byte[] Data)>
        {
            (0, 0, Meta(0x03, Encoding.ASCII.GetBytes(name))),
            (0, 1, Meta(0x51, [(byte)(tempo >> 16), (byte)(tempo >> 8), (byte)tempo])),
        };
        if (song.LoopStart is { } loop)
        {
            head.Add((loop * TicksPerFrame, 2, Meta(0x06, "loop start"u8.ToArray())));
            head.Add((song.Frames * TicksPerFrame, 2, Meta(0x06, "loop end"u8.ToArray())));
        }
        var tracks = new List<byte[]> { Track(head, song.Frames) };
        for (int v = 0; v < parts.Length; v++)
        {
            if (song.Voices[v].Count == 0) continue;
            var (part, channel, program) = parts[v];
            var events = new List<(int, int, byte[])> { (0, 0, Meta(0x03, Encoding.ASCII.GetBytes(part))), (0, 1, [(byte)(0xC0 | channel), (byte)program]) };
            foreach (var n in song.Voices[v])
            {
                events.Add((n.Start * TicksPerFrame, 3, [(byte)(0x90 | channel), (byte)n.Key, (byte)n.Velocity]));
                events.Add(((n.Start + n.Length) * TicksPerFrame, 2, [(byte)(0x80 | channel), (byte)n.Key, 0]));   // before a note starting then
            }
            tracks.Add(Track(events, song.Frames));
        }
        var file = new List<byte>();
        file.AddRange("MThd"u8);
        Big(file, 6, 4);
        Big(file, 1, 2);
        Big(file, tracks.Count, 2);
        Big(file, song.FramesPerQuarter * TicksPerFrame, 2);
        foreach (var t in tracks)
        {
            file.AddRange("MTrk"u8);
            Big(file, t.Length, 4);
            file.AddRange(t);
        }
        return [.. file];
    }

    private static byte[] Meta(byte type, byte[] data) => [0xFF, type, (byte)data.Length, .. data];

    private static byte[] Track(List<(int Tick, int Order, byte[] Data)> events, int frames)
    {
        var bytes = new List<byte>();
        int at = 0;
        foreach (var (tick, _, data) in events.OrderBy(e => e.Tick).ThenBy(e => e.Order).Append((frames * TicksPerFrame, 9, Meta(0x2F, []))))
        {
            int delta = tick - at;
            at = tick;
            for (int shift = 21; shift > 0; shift -= 7)
                if (delta >> shift != 0) bytes.Add((byte)(0x80 | (delta >> shift & 0x7F)));
            bytes.Add((byte)(delta & 0x7F));
            bytes.AddRange(data);
        }
        return [.. bytes];
    }

    private static void Big(List<byte> bytes, int value, int count)
    {
        for (int i = count - 1; i >= 0; i--) bytes.Add((byte)(value >> 8 * i));
    }

    /// <summary>What each song is for: the levels from the content, the other screens by the number the game asks for.</summary>
    public static string NameOf(GameContent content, int song)
    {
        // The same song without its intro, for when it comes back after the power-up song (GameFlow.StartMusic).
        int full = song switch { 0x21 => 0x20, 0x30 => 0x22, 0x31 => 0x23, 0x32 => 0x26, 0x28 => 0x27, _ => song };
        var levels = Enumerable.Range(1, content.Game.LevelScreens.Length).Where(n => content.Game.LevelScreens[n - 1] is var s && s < content.Screens.Length && content.Screens[s]?.Music == full).ToList();
        string name = full switch
        {
            _ when levels.Count > 0 => (levels.Count == 1 ? "level-" : "levels-") + string.Join('-', levels),
            0x29 => "minigame",
            0x2A => "speed-power-up",
            0x2C => "contest",
            0x2D => "last-contest",
            0x2E => "minigame-jingle",
            0x2F => "game-over",
            0x33 => "map",
            0x34 => "ending",
            0x35 => "title",
            0x36 => "level-clear",
            _ => "song",
        };
        return full == song ? name : name + "-no-intro";
    }

    /// <summary>Writes every song of the content into <paramref name="outDir"/> (one with the same notes as an earlier one is left out); returns a line about each.</summary>
    public static List<string> Write(GameContent content, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var lines = new List<string>();
        var written = new List<(string Name, SongNotes Notes)>();
        for (int song = VoiceVolumes.FirstSong; song < SoundData.SoundCount; song++)
        {
            if (content.Sound.Sounds[song] == null) continue;
            string name = $"{song:X2}-{NameOf(content, song)}";
            var notes = Collect(content.Sound, song);
            if (written.FirstOrDefault(w => w.Notes.Frames == notes.Frames && w.Notes.Voices.Zip(notes.Voices).All(v => v.First.SequenceEqual(v.Second))).Name is { } same)
            {
                lines.Add($"{name}: the same notes as {same}, not written");
                continue;
            }
            written.Add((name, notes));
            File.WriteAllBytes(Path.Combine(outDir, name + ".mid"), ToMidi(notes, name));
            lines.Add($"{name}.mid  {notes.Frames / StepRate:F0} s, {notes.Voices.Sum(v => v.Count)} notes, {60 * StepRate / notes.FramesPerQuarter:F0} beats a minute"
                + (notes.LoopStart is { } l ? $", loops to {l / StepRate:F1} s" : ""));
        }
        return lines;
    }
}

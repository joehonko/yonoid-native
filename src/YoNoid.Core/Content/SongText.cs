using System.Globalization;
using System.Text;

namespace YoNoid.Core.Content;

/// <summary>What one item of a song's track is (rom-notes, classic "Milestone 9 research": stream commands).</summary>
public enum SongItemKind
{
    /// <summary>Bytes no track reaches, kept as they are.</summary>
    Bytes,
    /// <summary>Commands: instrument (FC), frames per unit (FB), volume register (FA), detune and its sister (F8), call (FD), repeat (FE), end or return (FF).</summary>
    Voice, Tempo, Volume, Detune, MarkFe, Call, Repeat, End,
    /// <summary>What may stand before a note: sweep (F9, pulse only), unit (Dn), volume nibble (Cn), octave (F0-F4).</summary>
    Sweep, Unit, Level, Octave,
    /// <summary>A music note or rest (one byte); a plain track's tone on a pulse channel, the triangle or the noise (two bytes).</summary>
    Note, Tone, Wave, Noise,
}

/// <summary>One item of a track. Calls and repeats name their target; its address is filled in when the sounds are put together.</summary>
public sealed record SongItem(SongItemKind Kind, byte[] Bytes, string? Target = null)
{
    public int Length => Bytes.Length + (Target != null ? 2 : 0);
}

/// <summary>A run of items at the original's address; <paramref name="Room"/> is how many bytes fit there. Labels are by item index.</summary>
public sealed record SongBlock(int Address, int Room, SongItem[] Items, SortedDictionary<int, string> Labels);

/// <summary>One channel of a sound: 0 pulse 1, 1 pulse 2, 2 triangle, 3 noise, 4 the saved copy of pulse 1.</summary>
public sealed record SongTrack(byte Channel, bool Notes, string Start);

public sealed record SongSound(int Number, SongTrack[] Tracks);

/// <summary>One song file: the sounds (songs, jingles, effects) that share data, and that data.</summary>
public sealed record SongFile(string Name, SongSound[] Sounds, SongBlock[] Blocks);

/// <summary>The text form of a <see cref="SongFile"/> (<c>content/sounds/sNN.txt</c>, docs/pack-format.md "Scenes and sound").</summary>
public static class SongText
{
    /// <summary>A note's length in units, by its low three bits (the last one is never used: the original reads on into its code there).</summary>
    public static readonly byte[] Lengths = [1, 2, 4, 8, 16, 32, 48, 167];

    private static readonly string[] Channels = ["pulse1", "pulse2", "triangle", "noise", "saved"];
    private static readonly string[] Pitches = ["c", "c#", "d", "d#", "e", "f", "f#", "g", "g#", "a", "a#", "b"];
    private const int Rest = 14;

    public static string Write(SongFile file)
    {
        var sb = new StringBuilder();
        foreach (var s in file.Sounds)
        {
            sb.Append(CultureInfo.InvariantCulture, $"sound ${s.Number:X2}\n");
            foreach (var t in s.Tracks) sb.Append(CultureInfo.InvariantCulture, $"  track {Channels[t.Channel]} {(t.Notes ? "notes" : "plain")} {t.Start}\n");
        }
        foreach (var block in file.Blocks)
        {
            sb.Append(CultureInfo.InvariantCulture, $"\nat ${block.Address:X4} room {block.Room}\n");
            int onLine = 0;
            void Break()
            {
                if (onLine > 0) sb.Append('\n');
                onLine = 0;
            }
            for (int i = 0; i < block.Items.Length; i++)
            {
                if (block.Labels.TryGetValue(i, out var label))
                {
                    Break();
                    sb.Append(label).Append(":\n");
                }
                var item = block.Items[i];
                bool alone = item.Kind <= SongItemKind.End;
                if (alone) Break();
                sb.Append(onLine == 0 ? "  " : "  ").Append(Format(item));
                onLine++;
                if (alone || (item.Kind >= SongItemKind.Note && onLine >= 8)) Break();
            }
            Break();
        }
        return sb.ToString();
    }

    private static string Format(SongItem item)
    {
        var b = item.Bytes;
        return item.Kind switch
        {
            SongItemKind.Bytes => "bytes " + string.Join(' ', b.Select(Hex)),
            SongItemKind.Voice => b.Length == 3 ? $"voice {b[1]} {Hex(b[2])}" : $"voice {b[1]} {Hex(b[2])} {b[3]} {Hex(b[4])}",
            SongItemKind.Tempo => $"tempo {b[1]}",
            SongItemKind.Volume => $"volume {Hex(b[1])}",
            SongItemKind.Detune => "detune",
            SongItemKind.MarkFe => "mark-fe",
            SongItemKind.Call => $"call {item.Target}",
            SongItemKind.Repeat => $"repeat {(b[1] == 0xFF ? "forever" : b[1].ToString(CultureInfo.InvariantCulture))} {item.Target}",
            SongItemKind.End => "end",
            SongItemKind.Sweep => $"sweep {Hex(b[1])}",
            SongItemKind.Unit => $"unit {b[0] & 0x0F}",
            SongItemKind.Level => $"level {b[0] & 0x0F}",
            SongItemKind.Octave => $"o{6 - (b[0] & 0x0F)}",
            SongItemKind.Note => $"{(b[0] >> 4 == Rest ? "rest" : Pitches[b[0] >> 4])} x{Lengths[b[0] & 7]}{((b[0] & 8) != 0 ? "." : "")}",
            SongItemKind.Tone => $"tone {Hex(b[0])} {Hex(b[1])}",
            SongItemKind.Wave => $"wave {Hex(b[0])} {Hex(b[1])}",
            SongItemKind.Noise => $"noise {Hex(b[0])} {Hex(b[1])}",
            _ => throw new ArgumentOutOfRangeException(nameof(item)),
        };
    }

    private static string Hex(byte b) => $"${b:X2}";

    public static SongFile Read(string name, string text)
    {
        var sounds = new List<(int Number, List<SongTrack> Tracks)>();
        var blocks = new List<SongBlock>();
        var items = new List<SongItem>();
        var labels = new SortedDictionary<int, string>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        (int Address, int Room)? open = null;
        int last = 0;
        void Close()
        {
            if (open is not { } o) return;
            if (items.Count == 0) throw ContentText.Error(last, "an empty block");
            if (labels.ContainsKey(items.Count)) throw ContentText.Error(last, "a label with nothing after it");
            var end = items[^1];
            if (end.Kind is not (SongItemKind.End or SongItemKind.Bytes) && !(end.Kind == SongItemKind.Repeat && end.Bytes[1] == 0xFF))
                throw ContentText.Error(last, "a block must close with end or repeat forever");
            blocks.Add(new SongBlock(o.Address, o.Room, [.. items], new(labels)));
            items.Clear();
            labels.Clear();
        }
        foreach (var (line, w) in ContentText.Lines(text))
        {
            if (w[0] == "sound" && w.Length == 2 && open == null) sounds.Add((ContentText.Number(w[1], line, 0x7F), []));
            else if (w[0] == "track" && w.Length == 4 && open == null && sounds.Count > 0)
            {
                int channel = Array.IndexOf(Channels, w[1]);
                if (channel < 0) throw ContentText.Error(line, $"no channel named {w[1]}");
                if (w[2] is not ("notes" or "plain")) throw ContentText.Error(line, "a track is notes or plain");
                if (w[2] == "notes" && channel == 3) throw ContentText.Error(line, "the noise channel plays plain tracks only");
                sounds[^1].Tracks.Add(new SongTrack((byte)channel, w[2] == "notes", w[3]));
            }
            else if (w is ["at", _, "room", _])
            {
                Close();
                open = (ContentText.Number(w[1], line, 0xFFFF), ContentText.Number(w[3], line, 0x7FFF));
            }
            else if (open == null) throw ContentText.Error(line, $"not understood: {string.Join(' ', w)}");
            else Items(line, w);
            last = line;
        }
        Close();
        foreach (var (number, tracks) in sounds)
        {
            if (tracks.Count is 0 or > 7) throw new FormatException($"sound ${number:X2} needs 1 to 7 tracks");
            foreach (var t in tracks.Where(t => !names.Contains(t.Start))) throw new FormatException($"sound ${number:X2}: no label {t.Start}");
        }
        foreach (var i in blocks.SelectMany(b => b.Items).Where(i => i.Target != null && !names.Contains(i.Target))) throw new FormatException($"no label {i.Target}");
        return new SongFile(name, [.. sounds.Select(s => new SongSound(s.Number, [.. s.Tracks]))], [.. blocks]);

        void Items(int line, string[] w)
        {
            int at = 0;
            string Word() => at < w.Length ? w[at++] : throw ContentText.Error(line, $"{w[^1]}: something is missing after it");
            byte Byte() => ContentText.Byte(Word(), line);
            byte Nibble() => (byte)ContentText.Number(Word(), line, 15);
            void Add(SongItemKind kind, string? target, params byte[] bytes)
            {
                var before = items.Count > 0 ? items[^1].Kind : SongItemKind.End;
                bool note = kind >= SongItemKind.Note;
                // The engine reads these as a note's prefixes, in this order: anything else after one would be read as a note.
                bool wrong = before switch
                {
                    SongItemKind.Sweep => !note && kind is not (SongItemKind.Unit or SongItemKind.Level or SongItemKind.Octave),
                    SongItemKind.Unit or SongItemKind.Level => kind is not (SongItemKind.Unit or SongItemKind.Level or SongItemKind.Octave or SongItemKind.Note),
                    SongItemKind.Octave => kind != SongItemKind.Note,
                    _ => false,
                };
                if (wrong) throw ContentText.Error(line, $"{before.ToString().ToLowerInvariant()} must be followed by its note");
                items.Add(new SongItem(kind, bytes, target));
            }
            while (at < w.Length)
            {
                string word = w[at++];
                if (word.EndsWith(':'))
                {
                    if (!names.Add(word[..^1])) throw ContentText.Error(line, $"the label {word} is there twice");
                    if (!labels.TryAdd(items.Count, word[..^1])) throw ContentText.Error(line, "two labels at one place");
                    continue;
                }
                switch (word)
                {
                    case "bytes":
                        var raw = new List<byte>();
                        while (at < w.Length) raw.Add(Byte());
                        if (raw.Count == 0) throw ContentText.Error(line, "bytes needs values");
                        Add(SongItemKind.Bytes, null, [.. raw]);
                        break;
                    case "voice":
                        if (w.Length - at == 2) Add(SongItemKind.Voice, null, 0xFC, Byte(), Byte());
                        else Add(SongItemKind.Voice, null, 0xFC, Byte(), Byte(), Byte(), Byte());
                        break;
                    case "tempo": Add(SongItemKind.Tempo, null, 0xFB, Byte()); break;
                    case "volume": Add(SongItemKind.Volume, null, 0xFA, Byte()); break;
                    case "detune": Add(SongItemKind.Detune, null, 0xF8, 0xFF); break;
                    case "mark-fe": Add(SongItemKind.MarkFe, null, 0xF8, 0xFE); break;
                    case "call": Add(SongItemKind.Call, Word(), 0xFD); break;
                    case "repeat":
                        string count = Word();
                        Add(SongItemKind.Repeat, Word(), 0xFE, count == "forever" ? (byte)0xFF : (byte)ContentText.Number(count, line, 0xFE));
                        break;
                    case "end": Add(SongItemKind.End, null, 0xFF); break;
                    case "sweep": Add(SongItemKind.Sweep, null, 0xF9, Byte()); break;
                    case "unit": Add(SongItemKind.Unit, null, (byte)(0xD0 | Nibble())); break;
                    case "level": Add(SongItemKind.Level, null, (byte)(0xC0 | Nibble())); break;
                    case "o2" or "o3" or "o4" or "o5" or "o6": Add(SongItemKind.Octave, null, (byte)(0xF0 | 6 - (word[1] - '0'))); break;
                    case "tone": Add(SongItemKind.Tone, null, Plain(), Byte()); break;
                    case "wave": Add(SongItemKind.Wave, null, Plain(), Byte()); break;
                    case "noise": Add(SongItemKind.Noise, null, Plain(), Byte()); break;
                    default:
                        int pitch = word == "rest" ? Rest : Array.IndexOf(Pitches, word);
                        if (pitch < 0) throw ContentText.Error(line, $"not understood: {word}");
                        string length = Word();
                        bool dotted = length.EndsWith('.');
                        int n = length.StartsWith('x') && byte.TryParse(length.AsSpan(1, length.Length - (dotted ? 2 : 1)), NumberStyles.None, CultureInfo.InvariantCulture, out byte units) ? Array.IndexOf(Lengths, units) : -1;
                        if (n < 0) throw ContentText.Error(line, $"{length} is not a length (x1, x2, x4, x8, x16, x32 or x48, with a dot for half as much again)");
                        Add(SongItemKind.Note, null, (byte)(pitch << 4 | (dotted ? 8 : 0) | n));
                        break;
                }
            }

            // A plain tone's first byte: from $F8 on the engine would read a command, except right after a sweep.
            byte Plain()
            {
                byte b = Byte();
                return b < 0xF8 || (items.Count > 0 && items[^1].Kind == SongItemKind.Sweep) ? b : throw ContentText.Error(line, $"${b:X2} cannot start a tone (it is a command)");
            }
        }
    }
}

/// <summary>
/// The game's sounds (N20): songs, jingles and effects by number, and their streams put together in one address space. The
/// original's streams stay at their addresses (the sound engine's memory holds positions, compared by the replays); a
/// block that no longer fits its room goes to free space from $C000.
/// </summary>
public sealed class SoundData
{
    public const int SoundCount = 0x80;
    private const int Base = 0x8000, Free = 0xC000, End = 0xFF00;

    private readonly byte[] _streams = new byte[0x10000 - Base];

    public IReadOnlyList<SongFile> Files { get; }
    /// <summary>The 12 notes' periods in the lowest octave (o2; C first).</summary>
    public int[] Periods { get; }
    /// <summary>The tracks of each sound number, with their streams' addresses; null where there is no sound.</summary>
    public SoundTrack[]?[] Sounds { get; } = new SoundTrack[]?[SoundCount];

    public SoundData(int[] periods, IReadOnlyList<SongFile> files)
    {
        if (periods.Length != 12 || periods.Any(p => p is < 0 or > 0xFFFF)) throw new FormatException("12 note periods are needed, each 0 to 65535");
        Periods = periods;
        Files = files;
        Array.Fill(_streams, (byte)0xFF);   // (an end mark wherever nothing is)
        var used = new bool[_streams.Length];
        int free = Free;
        foreach (var file in files)
        {
            var places = new int[file.Blocks.Length];
            var labels = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int b = 0; b < places.Length; b++)
            {
                var block = file.Blocks[b];
                int length = block.Items.Sum(i => i.Length);
                bool fits = length <= block.Room && block.Address >= Base && block.Address + length <= Free;
                places[b] = fits ? block.Address : free;
                if (!fits) free += length;
                if (free > End) throw new FormatException($"{file.Name}: no free space left for the songs");
                int at = places[b];
                for (int i = 0; i < block.Items.Length; i++)
                {
                    if (block.Labels.TryGetValue(i, out var label)) labels[label] = at;
                    at += block.Items[i].Length;
                }
            }
            for (int b = 0; b < places.Length; b++)
            {
                int at = places[b];
                foreach (var item in file.Blocks[b].Items)
                {
                    foreach (byte v in item.Bytes) Put(at++, v);
                    if (item.Target == null) continue;
                    Put(at++, (byte)labels[item.Target]);
                    Put(at++, (byte)(labels[item.Target] >> 8));
                }
            }
            foreach (var s in file.Sounds)
            {
                if (Sounds[s.Number] != null) throw new FormatException($"{file.Name}: sound ${s.Number:X2} is there twice");
                Sounds[s.Number] = [.. s.Tracks.Select(t => new SoundTrack(t.Channel, t.Notes, labels[t.Start]))];
            }

            void Put(int address, byte value)
            {
                if (used[address - Base]) throw new FormatException($"{file.Name}: ${address:X4} is already used by another block");
                used[address - Base] = true;
                _streams[address - Base] = value;
            }
        }
    }

    /// <summary>A byte of the streams; outside them an end mark.</summary>
    public byte Read(int address) => address >= Base ? _streams[address - Base] : (byte)0xFF;
}

/// <summary>A track ready to play: its channel (see <see cref="SongTrack"/>), note format and stream address.</summary>
public readonly record struct SoundTrack(byte Channel, bool Notes, int Address);

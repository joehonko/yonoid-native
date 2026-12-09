using YoNoid.Core.Content;
using YoNoid.RomTools;

namespace YoNoid.Converter;

/// <summary>
/// The original's 55 sounds as song files (N20): every track is followed through its calls and repeats, sounds that share
/// data go into one file, and bytes no track reaches between two stretches of a file are kept.
/// </summary>
public static class RomSound
{
    private const int Table = 0x8009, Count = 0x37, PeriodTable = 0xB67C;

    public static SoundData Build(ObjectTables t)
    {
        var items = new SortedDictionary<int, (SongItemKind Kind, int Length, int Target)>();
        var users = new Dictionary<int, SortedSet<int>>();   // per item: the sounds that play it
        var targets = new SortedSet<int>();
        var sounds = new List<(int Channel, bool Notes, int Address)>[Count];
        for (int n = 0; n < Count; n++)
        {
            int at = t.ScreenWord(Table + n * 2);
            sounds[n] = [];
            for (int k = t.Screen(at) & 7; k > 0; k--, at += 3) sounds[n].Add((t.Screen(at) >> 4 & 7, (t.Screen(at) & 0x80) != 0, t.ScreenWord(at + 1)));
            foreach (var (channel, notes, address) in sounds[n])
            {
                targets.Add(address);
                Follow(t, n, channel, notes, address, items, users, targets);
            }
        }

        // Sounds sharing an item belong together.
        int[] group = [.. Enumerable.Range(0, Count)];
        foreach (var set in users.Values)
            foreach (int n in set)
            {
                int from = group[n], to = group[set.Min];
                if (from != to) for (int i = 0; i < Count; i++) if (group[i] == Math.Max(from, to)) group[i] = Math.Min(from, to);
            }

        var files = new List<SongFile>();
        var all = items.ToList();
        foreach (int g in group.Distinct().Order())
        {
            var names = targets.Where(a => group[users[a].Min] == g).Select((a, i) => (a, i)).ToDictionary(x => x.a, x => $"l{x.i}");
            var blocks = new List<SongBlock>();
            for (int i = 0; i < all.Count;)
            {
                if (group[users[all[i].Key].Min] != g) { i++; continue; }
                int start = all[i].Key, at = start;
                var list = new List<SongItem>();
                var labels = new SortedDictionary<int, string>();
                for (; i < all.Count && group[users[all[i].Key].Min] == g; i++)
                {
                    var (address, (kind, length, target)) = all[i];
                    if (address < at) throw new InvalidDataException($"Sound data at ${address:X4} is read in two ways.");
                    if (address > at) list.Add(new SongItem(SongItemKind.Bytes, Bytes(t, at, address - at)));
                    if (names.TryGetValue(address, out var label)) labels[list.Count] = label;
                    list.Add(new SongItem(kind, Bytes(t, address, target != 0 ? length - 2 : length), target != 0 ? names[target] : null));
                    at = address + length;
                }
                blocks.Add(new SongBlock(start, at - start, [.. list], labels));
            }
            files.Add(new SongFile($"s{g:x2}", [.. Enumerable.Range(0, Count).Where(n => group[n] == g)
                .Select(n => new SongSound(n, [.. sounds[n].Select(s => new SongTrack((byte)s.Channel, s.Notes, names[s.Address]))]))], [.. blocks]));
        }
        return new SoundData([.. Enumerable.Range(0, 12).Select(n => t.Screen(PeriodTable + n * 2) << 8 | t.Screen(PeriodTable + n * 2 + 1))], files);
    }

    private static byte[] Bytes(ObjectTables t, int address, int count) => [.. Enumerable.Range(address, count).Select(t.Screen)];

    private static void Follow(ObjectTables t, int sound, int channel, bool notes, int start, SortedDictionary<int, (SongItemKind, int, int)> items,
        Dictionary<int, SortedSet<int>> users, SortedSet<int> targets)
    {
        var runs = new Stack<int>([start]);
        var seen = new HashSet<(int, SongItemKind)>();
        while (runs.Count > 0)
        {
            int at = runs.Pop();
            var before = SongItemKind.End;
            while (seen.Add((at, before is SongItemKind.Sweep or SongItemKind.Unit or SongItemKind.Level or SongItemKind.Octave ? before : SongItemKind.End)))
            {
                byte b = t.Screen(at);
                bool pulse = channel is 0 or 1 or 4;
                bool prefixed = before is SongItemKind.Sweep or SongItemKind.Unit or SongItemKind.Level or SongItemKind.Octave;
                var (kind, length) = b switch
                {
                    _ when prefixed && !notes => (SongItemKind.Tone, 2),   // (after a sweep anything is a tone: sound data at $8346 has a call there, played as tones)
                    0xFD when !prefixed => (SongItemKind.Call, 3),
                    0xFE when !prefixed => (SongItemKind.Repeat, 4),
                    0xFF when !prefixed => (SongItemKind.End, 1),
                    0xF8 when !prefixed && pulse => (t.Screen(at + 1) switch { 0xFF => SongItemKind.Detune, 0xFE => SongItemKind.MarkFe, _ => throw Bad(at) }, 2),
                    0xFC when !prefixed => (SongItemKind.Voice, notes ? 5 : 3),
                    0xFB when !prefixed => (SongItemKind.Tempo, 2),
                    0xFA when !prefixed => (SongItemKind.Volume, 2),
                    0xF9 when !prefixed && pulse => (SongItemKind.Sweep, 2),
                    >= 0xF8 => throw Bad(at),
                    _ when !notes => (pulse ? SongItemKind.Tone : channel == 2 ? SongItemKind.Wave : SongItemKind.Noise, 2),
                    >= 0xD0 and < 0xE0 when before != SongItemKind.Octave => (SongItemKind.Unit, 1),
                    >= 0xC0 and < 0xD0 when before != SongItemKind.Octave => (SongItemKind.Level, 1),
                    >= 0xF0 and <= 0xF4 when before != SongItemKind.Octave => (SongItemKind.Octave, 1),
                    < 0xC0 or (>= 0xE0 and < 0xF0) => (SongItemKind.Note, 1),
                    _ => throw Bad(at),
                };
                int target = kind == SongItemKind.Call ? t.ScreenWord(at + 1) : kind == SongItemKind.Repeat ? t.ScreenWord(at + 2) : 0;
                if (!items.TryAdd(at, (kind, length, target)) && items[at] != (kind, length, target)) throw Bad(at);
                if (!users.TryGetValue(at, out var set)) users[at] = set = [];
                set.Add(sound);
                if (target != 0)
                {
                    targets.Add(target);
                    runs.Push(target);
                }
                if (kind == SongItemKind.End || (kind == SongItemKind.Repeat && t.Screen(at + 1) == 0xFF)) break;
                before = kind;
                at += length;
            }
        }
        static InvalidDataException Bad(int at) => new($"Sound data at ${at:X4} is not understood.");
    }
}

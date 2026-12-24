using System.Globalization;
using System.Text;

namespace YoNoid.Core.Content;

/// <summary>
/// The readable form of object scripts and paths (decision 0007): one command per line, numbers in hex (<c>$1F</c>) or
/// decimal, labels (<c>name:</c>) for the relative jump, <c>#</c> comments. <see cref="Disassemble"/> and
/// <see cref="Assemble"/> round-trip every original script to the same bytes. Bytes no run reaches are kept as a
/// <c>bytes</c> line. Command meanings: rom-notes N7, "script commands".
/// </summary>
public static class ScriptText
{
    /// <summary>Single commands of group $40 (index = low five bits): name and number of argument bytes.</summary>
    private static readonly (string Name, int Args)[] Group40 =
    [
        ("move", 1), ("wait", 1), ("yield", 0), ("restart", 0), ("head-centre", 0), ("turn", 0), ("turn-level", 0),
        ("turn-level-mirrored", 0), ("goto", 1), ("picture-bit0-clear", 0), ("picture-bit0-set", 0), ("become", 1),
        ("attributes-set", 1), ("attributes-clear", 1), ("toughness", 1), ("emit", 3), ("drop", 3), ("vanish", 0),
        ("picture", 1), ("turn-level-mirrored-yield", 0), ("turn-level-yield", 0), ("face-set", 0), ("face-clear", 0),
        ("start-over", 0), ("head-player", 0), ("flee", 0), ("hand", 2), ("shift", 2), ("world-set", 1),
        ("world-clear", 1), ("aim", 0), ("sound", 1),
    ];

    /// <summary>Groups that carry a number n in the command byte's low five bits.</summary>
    private static readonly (string Name, byte Base, int Args)[] Groups =
    [
        ("dir", 0x00, 0), ("speed", 0x20, 0), ("dir-player", 0x60, 0), ("dir-centre", 0x80, 0),
        ("jump", 0xA0, 1), ("nop", 0xC0, 0), ("jump-now", 0xE0, 1),
    ];

    private const string Sway = "sway";   // $AF: restart level 1's sway (the one value of group $A0 that is not a jump)

    /// <summary>Length in bytes of the command <paramref name="op"/> starts.</summary>
    public static int Length(byte op) => (op & 0xE0) switch
    {
        0x40 => 1 + Group40[op & 0x1F].Args,
        0xA0 => op == 0xAF ? 1 : 2,
        0xE0 => 2,
        _ => 1,
    };

    /// <summary>Commands after which a run does not go on to the next byte.</summary>
    public static bool EndsRun(byte op) => op is 0x43 or 0x57 or 0x51 or 0x4F or 0x48;

    /// <summary>The positions a run can start a command at, from position 0 (relative jumps followed).</summary>
    public static SortedSet<int> CommandStarts(byte[] bytes)
    {
        var starts = new SortedSet<int>();
        var runs = new Stack<int>();
        runs.Push(0);
        while (runs.Count > 0)
        {
            int y = runs.Pop();
            while (y < bytes.Length && starts.Add(y))
            {
                byte op = bytes[y];
                if (op == 0x48 && y + 1 < bytes.Length) runs.Push((byte)(bytes[y + 1] + y + 1));
                if (EndsRun(op)) break;
                y += Length(op);
            }
        }
        return starts;
    }

    /// <summary>
    /// The position of a command from which a run goes on past the script's last byte (its arguments or the command after it
    /// are missing), or -1. The game would read beyond the script there.
    /// </summary>
    public static int RunsOff(byte[] bytes)
    {
        if (bytes.Length == 0) return 0;
        foreach (int y in CommandStarts(bytes))
        {
            int next = y + Length(bytes[y]);
            if (next > bytes.Length || (next == bytes.Length && !EndsRun(bytes[y]))) return y;
            if (bytes[y] == 0x48 && (byte)(bytes[y + 1] + y + 1) >= bytes.Length) return y;
        }
        return -1;
    }

    public static string Disassemble(byte[] bytes)
    {
        var starts = CommandStarts(bytes);
        var labels = new SortedDictionary<int, string>();
        foreach (int y in starts)
            if (bytes[y] == 0x48) labels.TryAdd((byte)(bytes[y + 1] + y + 1), "");
        int n = 0;
        foreach (int key in labels.Keys.ToList()) labels[key] = $"l{n++}";

        var sb = new StringBuilder();
        int at = 0;
        while (at < bytes.Length)
        {
            if (labels.TryGetValue(at, out var label)) sb.Append(label).Append(":\n");
            if (!starts.Contains(at))
            {
                var raw = new List<string>();
                do raw.Add(Hex(bytes[at++]));
                while (at < bytes.Length && !starts.Contains(at) && !labels.ContainsKey(at));
                sb.Append("bytes ").Append(string.Join(' ', raw)).Append('\n');
                continue;
            }
            byte op = bytes[at];
            int length = Length(op);
            var args = bytes.Skip(at + 1).Take(length - 1).ToArray();
            sb.Append(Command(op, args, at, labels)).Append('\n');
            at += length;
        }
        return sb.ToString();
    }

    private static string Command(byte op, byte[] args, int at, SortedDictionary<int, string> labels)
    {
        if (op == 0xAF) return Sway;
        if ((op & 0xE0) == 0x40)
        {
            var (name, _) = Group40[op & 0x1F];
            if (op == 0x48) return $"{name} {labels[(byte)(args[0] + at + 1)]}";
            return args.Length == 0 ? name : $"{name} {string.Join(' ', args.Select(Hex))}";
        }
        var g = Groups.First(g => g.Base == (op & 0xE0));
        string text = $"{g.Name} {op & 0x1F}";
        return args.Length == 0 ? text : $"{text} {string.Join(' ', args.Select(Hex))}";
    }

    /// <summary>Assembles script text. <paramref name="names"/> turns names in values (a kind, script or picture of new content) into numbers.</summary>
    public static byte[] Assemble(string text, Func<string, int?>? names = null)
    {
        var lines = Lines(text).ToList();
        // First pass: positions of labels.
        var labels = new Dictionary<string, int>(StringComparer.Ordinal);
        int at = 0;
        foreach (var (words, number) in lines)
        {
            if (words[0].EndsWith(':'))
            {
                if (!labels.TryAdd(words[0][..^1], at)) throw Error(number, $"label {words[0]} defined twice");
                continue;
            }
            at += words[0] == "bytes" ? words.Length - 1 : 1 + ArgCount(words[0], number);
        }

        var bytes = new List<byte>();
        foreach (var (words, number) in lines)
        {
            string name = words[0];
            if (name.EndsWith(':')) continue;
            if (name == "bytes")
            {
                bytes.AddRange(words.Skip(1).Select(w => Byte(w, number, names)));
                continue;
            }
            if (name == Sway)
            {
                Expect(words, 1, number);
                bytes.Add(0xAF);
                continue;
            }
            int index = Array.FindIndex(Group40, c => c.Name == name);
            if (index >= 0)
            {
                Expect(words, 1 + Group40[index].Args, number);
                bytes.Add((byte)(0x40 + index));
                if (name == "goto")
                {
                    if (!labels.TryGetValue(words[1], out int target)) throw Error(number, $"no label {words[1]}");
                    bytes.Add((byte)(target - bytes.Count));
                }
                else bytes.AddRange(words.Skip(1).Select(w => Byte(w, number, names)));
                continue;
            }
            var g = Groups.FirstOrDefault(g => g.Name == name);
            if (g.Name == null) throw Error(number, $"unknown command {name}");
            Expect(words, 2 + g.Args, number);
            int n = Number(words[1], number, names);
            if (n is < 0 or > 0x1F || (g.Base == 0xA0 && n == 0x0F)) throw Error(number, $"{name} takes 0-31 (jump: not 15)");
            bytes.Add((byte)(g.Base + n));
            bytes.AddRange(words.Skip(2).Select(w => Byte(w, number, names)));
        }
        if (bytes.Count > 0x100) throw new FormatException($"A script holds at most 256 bytes (positions are bytes); this one has {bytes.Count}.");
        return bytes.ToArray();
    }

    private static int ArgCount(string name, int line)
    {
        if (name == Sway) return 0;
        int index = Array.FindIndex(Group40, c => c.Name == name);
        if (index >= 0) return Group40[index].Args;
        var g = Groups.FirstOrDefault(g => g.Name == name);
        return g.Name != null ? g.Args : throw Error(line, $"unknown command {name}");
    }

    // ---- Paths: emit k, delay s, repeat n k, end, continue $addr (rom-notes N7, "path commands").

    public static string DisassemblePath(byte[] bytes)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < bytes.Length;)
        {
            byte b = bytes[i];
            switch (b)
            {
                case 0xFF: sb.Append($"delay {Hex(bytes[i + 1])}\n"); i += 2; break;
                case 0xFE: sb.Append($"repeat {Hex(bytes[i + 1])} {Hex(bytes[i + 2])}\n"); i += 3; break;
                case 0xFD: sb.Append("end\n"); i++; break;
                case 0xFC: sb.Append($"continue ${bytes[i + 1] | bytes[i + 2] << 8:X4}\n"); i += 3; break;
                default: sb.Append($"emit {Hex(b)}\n"); i++; break;
            }
        }
        return sb.ToString();
    }

    public static byte[] AssemblePath(string text)
    {
        var bytes = new List<byte>();
        foreach (var (words, number) in Lines(text))
            switch (words[0])
            {
                case "emit":
                    Expect(words, 2, number);
                    byte k = Byte(words[1], number);
                    if (k >= 0xFC) throw Error(number, "a path emits kinds below $FC");
                    bytes.Add(k);
                    break;
                case "delay": Expect(words, 2, number); bytes.Add(0xFF); bytes.Add(Byte(words[1], number)); break;
                case "repeat": Expect(words, 3, number); bytes.Add(0xFE); bytes.Add(Byte(words[1], number)); bytes.Add(Byte(words[2], number)); break;
                case "end": Expect(words, 1, number); bytes.Add(0xFD); break;
                case "continue":
                    Expect(words, 2, number);
                    int a = Number(words[1], number);
                    bytes.Add(0xFC); bytes.Add((byte)a); bytes.Add((byte)(a >> 8));
                    break;
                default: throw Error(number, $"unknown path command {words[0]}");
            }
        return bytes.ToArray();
    }

    // ---- Helpers.

    private static IEnumerable<(string[] Words, int Number)> Lines(string text)
    {
        int number = 0;
        foreach (var raw in text.Split('\n'))
        {
            number++;
            int hash = raw.IndexOf('#');
            var words = (hash >= 0 ? raw[..hash] : raw).Split((char[])[' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 0) yield return (words, number);
        }
    }

    private static string Hex(byte b) => $"${b:X2}";

    private static int Number(string word, int line, Func<string, int?>? names = null)
    {
        if (names?.Invoke(word) is int named) return named;
        bool ok = word.StartsWith('$')
            ? int.TryParse(word.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int n)
            : int.TryParse(word, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
        return ok ? n : throw Error(line, $"not a number: {word}");
    }

    private static byte Byte(string word, int line, Func<string, int?>? names = null)
    {
        int n = Number(word, line, names);
        return n is >= -128 and <= 255 ? (byte)n : throw Error(line, $"not a byte: {word}");
    }

    private static void Expect(string[] words, int count, int line)
    {
        if (words.Length != count) throw Error(line, $"{words[0]} takes {count - 1} value(s)");
    }

    private static FormatException Error(int line, string message) => new($"line {line}: {message}");
}

using System.Globalization;
using System.Text;

namespace YoNoid.Core.Content;

/// <summary>
/// One message of the text box: the characters as the box reads them (without the closing 0) and the original's address
/// of the text, which the box leaves in two bytes the level code also uses.
/// </summary>
public sealed record MessageDef(int ClassicAddress, byte[] Characters);

/// <summary>
/// The text form of the messages (<c>content/messages.txt</c>): <c>message $20 at $BB93</c>, then one quoted line per line
/// of the box. The original's font keeps its punctuation at other codes; here it is written as it looks.
/// </summary>
public static class MessageText
{
    /// <summary>The longest message the box's buffer holds.</summary>
    public const int MaxLength = 0x6F;
    private const byte NewLine = 0xFF;
    private const int Count = 0x80;

    private static readonly (byte Code, char Shown)[] Signs = [(0xFE, ' '), (0x20, '\''), (0x5B, ','), (0x5C, '.'), (0x5D, '?'), (0x5E, '!')];

    public static string Write(MessageDef?[] messages)
    {
        var sb = new StringBuilder("# The text box's messages. <5F> is a character by its code; \"at\" is the original's address (keep it).\n");
        for (int n = 0; n < messages.Length; n++)
        {
            if (messages[n] is not { } m) continue;
            sb.Append(CultureInfo.InvariantCulture, $"\nmessage ${n:X2} at ${m.ClassicAddress:X4}\n\"");
            foreach (byte c in m.Characters)
            {
                if (c == NewLine) sb.Append("\"\n\"");
                else if (Signs.FirstOrDefault(s => s.Code == c) is { Code: not 0 } sign) sb.Append(sign.Shown);
                else if (char.IsAsciiLetterOrDigit((char)c)) sb.Append((char)c);
                else sb.Append(CultureInfo.InvariantCulture, $"<{c:X2}>");
            }
            sb.Append("\"\n");
        }
        return sb.ToString();
    }

    public static MessageDef?[] Read(string text)
    {
        var messages = new MessageDef?[Count];
        int number = -1, address = 0, line = 0;
        List<byte>? characters = null;
        void Finish()
        {
            if (number < 0) return;
            if (characters == null) throw ContentText.Error(line, $"message ${number:X2} has no text (an empty one is \"\")");
            if (characters.Count > MaxLength) throw ContentText.Error(line, $"message ${number:X2} has {characters.Count} characters, at most {MaxLength} fit");
            messages[number] = new MessageDef(address, [.. characters]);
        }
        foreach (string raw in text.Split('\n'))
        {
            line++;
            string t = raw.Trim();
            if (t.Length == 0 || t[0] == '#') continue;
            if (t[0] != '"')
            {
                var w = t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length != 4 || w[0] != "message" || w[2] != "at") throw ContentText.Error(line, "expected: message $NN at $ADDR, or a quoted line");
                Finish();
                number = ContentText.Number(w[1], line, Count - 1);
                if (messages[number] != null) throw ContentText.Error(line, $"message {w[1]} is there twice");
                address = ContentText.Number(w[3], line, 0xFFFF);
                characters = null;
                continue;
            }
            if (number < 0) throw ContentText.Error(line, "a text line before the first message");
            if (t.Length < 2 || t[^1] != '"') throw ContentText.Error(line, "the closing quote is missing");
            if (characters == null) characters = [];
            else characters.Add(NewLine);
            for (int i = 1; i < t.Length - 1; i++)
            {
                char c = t[i];
                if (c == '<')
                {
                    if (i + 3 >= t.Length - 1 || t[i + 3] != '>') throw ContentText.Error(line, "expected a code like <5F>");
                    byte code = ContentText.Byte("$" + t.Substring(i + 1, 2), line);
                    if (code == 0) throw ContentText.Error(line, "code 00 ends a message and cannot be in one");
                    characters.Add(code);
                    i += 3;
                }
                else if (Signs.FirstOrDefault(s => s.Shown == c) is { Code: not 0 } sign) characters.Add(sign.Code);
                else if (char.IsAsciiLetterOrDigit(c)) characters.Add((byte)c);
                else throw ContentText.Error(line, $"the font has no \"{c}\"");
            }
        }
        Finish();
        return messages;
    }
}

/// <summary>
/// The title's demos: lists of (buttons, frames) pairs, one list after the other as in the original, so that a list played
/// past its end goes on into the next one as there. A list starts with a byte that is never read and ends with one more.
/// </summary>
public sealed record DemoData(byte[] Bytes, int[] Starts)
{
    public byte At(int demo, int index) => Starts[demo] + index < Bytes.Length ? Bytes[Starts[demo] + index] : (byte)0;
}

/// <summary>The text form of the demos (<c>content/demos.txt</c>): <c>demo 1 first 1</c>, then <c>right+a 32</c> lines and <c>end $FF</c>.</summary>
public static class DemoText
{
    private static readonly string[] Names = ["right", "left", "down", "up", "start", "select", "b", "a"];

    public static string Write(DemoData demos)
    {
        var sb = new StringBuilder("# The title's demos: buttons held, and for how many frames.\n");
        for (int d = 0; d < demos.Starts.Length; d++)
        {
            int at = demos.Starts[d], end = (d + 1 < demos.Starts.Length ? demos.Starts[d + 1] : demos.Bytes.Length) - 1;
            sb.Append(CultureInfo.InvariantCulture, $"\ndemo {d + 1} first {demos.Bytes[at++]}\n");
            for (; at < end; at += 2)
            {
                byte b = demos.Bytes[at];
                sb.Append(b == 0 ? "none" : string.Join('+', Names.Where((_, i) => (b & 1 << i) != 0))).Append(CultureInfo.InvariantCulture, $" {demos.Bytes[at + 1]}\n");
            }
            sb.Append(CultureInfo.InvariantCulture, $"end ${demos.Bytes[end]:X2}\n");
        }
        return sb.ToString();
    }

    public static DemoData Read(string text)
    {
        var bytes = new List<byte>();
        var starts = new List<int>();
        bool open = false;
        foreach (var (line, w) in ContentText.Lines(text))
        {
            if (w is ["demo", _, "first", _])
            {
                if (open) throw ContentText.Error(line, "the demo before has no end");
                if (ContentText.Byte(w[1], line) != starts.Count + 1) throw ContentText.Error(line, $"expected demo {starts.Count + 1}");
                starts.Add(bytes.Count);
                bytes.Add(ContentText.Byte(w[3], line));
                open = true;
            }
            else if (w.Length != 2 || !open) throw ContentText.Error(line, $"not understood: {string.Join(' ', w)}");
            else if (w[0] == "end")
            {
                bytes.Add(ContentText.Byte(w[1], line));
                if (bytes.Count - starts[^1] > 0x100) throw ContentText.Error(line, $"demo {starts.Count} is longer than 127 lines");
                open = false;
            }
            else
            {
                int held = 0;
                foreach (string name in w[0] == "none" ? [] : w[0].Split('+'))
                {
                    int bit = Array.IndexOf(Names, name);
                    held |= bit >= 0 ? 1 << bit : throw ContentText.Error(line, $"no button named {name}");
                }
                bytes.Add((byte)held);
                bytes.Add(ContentText.Byte(w[1], line));
            }
        }
        if (open || starts.Count != 4) throw new FormatException("four demos are needed, each with an end");
        return new DemoData([.. bytes], [.. starts]);
    }
}

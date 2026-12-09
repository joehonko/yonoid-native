using System.Globalization;
using System.Text;

namespace YoNoid.Core.Content;

/// <summary>
/// The original's screen-update jobs (N20; rom-notes, classic "Screen-update jobs"): a job is a list of writes to video
/// memory, each taking its tiles from a numbered source. Jobs and sources keep the original's numbers.
/// </summary>
public sealed record ScreenJobs
{
    /// <summary>Jobs by number; null where the original's table has none.</summary>
    public required ScreenJob?[] Jobs { get; init; }
    /// <summary>Sources by number; null where no job uses one.</summary>
    public required JobSource?[] Sources { get; init; }

    public ScreenJob Job(int number) => (number >= 0 && number < Jobs.Length ? Jobs[number] : null) ?? throw new NotSupportedException($"There is no screen job ${number:X2}.");
    public JobSource Source(int number) => Sources[number]!;   // (checked when the content is loaded)
}

public sealed record ScreenJob(JobWrite[] Writes);

/// <summary>What one entry of a job does: copy the source's tiles, repeat its first one, or only put the queue's end mark.</summary>
public enum JobWriteKind { Mark = 0, Copy = 1, Fill = 2 }

/// <summary>One entry of a job. <paramref name="High"/> is the video address' high byte; bit 7 = write downwards.</summary>
public readonly record struct JobWrite(JobWriteKind Kind, byte High, byte Low, byte Source);

/// <summary>
/// Where a job's tiles come from: own tiles, one tile with a count (for filling), or a row of the game's memory named by
/// the original's address (<see cref="Memory"/> not 0; the row's first byte is its count).
/// </summary>
public sealed record JobSource(int Memory, byte Count, byte[] Tiles);

/// <summary>The text form of <see cref="ScreenJobs"/> (<c>content/screen-jobs.txt</c>, docs/pack-format.md).</summary>
public static class ScreenJobText
{
    public static string Write(ScreenJobs jobs)
    {
        var sb = new StringBuilder("# Screen jobs: writes to video memory, and the sources their tiles come from.\n");
        for (int n = 0; n < jobs.Jobs.Length; n++)
        {
            if (jobs.Jobs[n] is not { } job) continue;
            sb.Append(CultureInfo.InvariantCulture, $"\njob ${n:X2}\n");
            foreach (var w in job.Writes)
                sb.Append(w.Kind == JobWriteKind.Mark ? "  mark\n"
                    : $"  {(w.Kind == JobWriteKind.Copy ? "copy" : "fill")} ${(w.High & 0x7F) << 8 | w.Low:X4} {((w.High & 0x80) != 0 ? "down" : "across")} source ${w.Source:X2}\n");
        }
        sb.Append('\n');
        for (int n = 0; n < jobs.Sources.Length; n++)
        {
            if (jobs.Sources[n] is not { } s) continue;
            sb.Append(CultureInfo.InvariantCulture, $"source ${n:X2} ");
            if (s.Memory != 0) sb.Append(CultureInfo.InvariantCulture, $"memory ${s.Memory:X4}\n");
            else if (s.Tiles.Length == s.Count) sb.Append("tiles ").Append(string.Join(' ', s.Tiles.Select(t => $"${t:X2}"))).Append('\n');
            else sb.Append(CultureInfo.InvariantCulture, $"repeat {s.Count} ${s.Tiles[0]:X2}\n");
        }
        return sb.ToString();
    }

    public static ScreenJobs Read(string text)
    {
        var jobs = new SortedDictionary<int, List<JobWrite>>();
        var sources = new SortedDictionary<int, JobSource>();
        List<JobWrite>? current = null;
        foreach (var (line, w) in ContentText.Lines(text))
        {
            switch (w[0])
            {
                case "job" when w.Length == 2:
                    if (!jobs.TryAdd(ContentText.Byte(w[1], line), current = [])) throw ContentText.Error(line, $"job {w[1]} is there twice");
                    break;
                case "mark" when w.Length == 1 && current != null:
                    current.Add(new JobWrite(JobWriteKind.Mark, 0x7F, 0, 0));
                    break;
                case "copy" or "fill" when w.Length == 5 && w[2] is "across" or "down" && w[3] == "source" && current != null:
                    int address = ContentText.Number(w[1], line, 0x3EFF + 0x100);
                    current.Add(new JobWrite(w[0] == "copy" ? JobWriteKind.Copy : JobWriteKind.Fill,
                        (byte)(address >> 8 | (w[2] == "down" ? 0x80 : 0)), (byte)address, ContentText.Byte(w[4], line)));
                    break;
                case "source" when w.Length >= 4:
                    current = null;
                    var source = w[2] switch
                    {
                        "memory" when w.Length == 4 => new JobSource(ContentText.Number(w[3], line, 0x7FF), 0, []),
                        "repeat" when w.Length == 5 => new JobSource(0, ContentText.Byte(w[3], line), [ContentText.Byte(w[4], line)]),
                        "tiles" => new JobSource(0, ContentText.Byte((w.Length - 3).ToString(CultureInfo.InvariantCulture), line), [.. w.Skip(3).Select(t => ContentText.Byte(t, line))]),
                        _ => throw ContentText.Error(line, "expected memory, repeat or tiles"),
                    };
                    if (!sources.TryAdd(ContentText.Byte(w[1], line), source)) throw ContentText.Error(line, $"source {w[1]} is there twice");
                    break;
                default: throw ContentText.Error(line, $"not understood: {string.Join(' ', w)}");
            }
        }
        foreach (var (n, writes) in jobs)
            foreach (var j in writes.Where(j => j.Kind != JobWriteKind.Mark))
            {
                if (!sources.TryGetValue(j.Source, out var s)) throw new FormatException($"job ${n:X2}: there is no source ${j.Source:X2}");
                if (j.Kind == JobWriteKind.Copy && s.Memory == 0 && s.Tiles.Length < s.Count) throw new FormatException($"job ${n:X2}: source ${j.Source:X2} is one repeated tile and can only fill");
            }
        var jobTable = new ScreenJob?[jobs.Count == 0 ? 0 : jobs.Keys.Max() + 1];
        foreach (var (n, writes) in jobs) jobTable[n] = new ScreenJob([.. writes]);
        var sourceTable = new JobSource?[sources.Count == 0 ? 0 : sources.Keys.Max() + 1];
        foreach (var (n, s) in sources) sourceTable[n] = s;
        return new ScreenJobs { Jobs = jobTable, Sources = sourceTable };
    }
}

/// <summary>What the text content files share: lines split into words, <c>#</c> comments, numbers in hex (<c>$1F</c>) or decimal.</summary>
public static class ContentText
{
    public static IEnumerable<(int Line, string[] Words)> Lines(string text)
    {
        int line = 0;
        foreach (string raw in text.Split('\n'))
        {
            line++;
            int comment = raw.IndexOf('#');
            // (a note name's sharp, "f#", is not a comment: a comment starts the line or follows a space)
            while (comment > 0 && !char.IsWhiteSpace(raw[comment - 1])) comment = raw.IndexOf('#', comment + 1);
            var words = (comment < 0 ? raw : raw[..comment]).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 0) yield return (line, words);
        }
    }

    public static FormatException Error(int line, string message) => new($"line {line}: {message}");

    public static int Number(string word, int line, int max)
    {
        bool ok = word.StartsWith('$')
            ? int.TryParse(word.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int n)
            : int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        if (!ok || n < 0 || n > max) throw Error(line, $"\"{word}\" is not a number from 0 to {max}");
        return n;
    }

    public static byte Byte(string word, int line) => (byte)Number(word, line, 0xFF);
}

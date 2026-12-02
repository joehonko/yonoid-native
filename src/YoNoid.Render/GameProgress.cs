using System.Globalization;

namespace YoNoid.Render;

/// <summary>
/// N13 step 7 (level select): the furthest level played on this PC, kept in <c>%APPDATA%\YoNoid\progress.txt</c> as a
/// <c>furthest=N</c> line. The window raises it when a level starts playing for real (not the demo); the options menu
/// offers a new game on any level up to it. It only chooses where a new game starts, which save files already record,
/// so it is no rules change. A missing or unreadable file means level 1.
/// </summary>
public sealed class GameProgress
{
    public const int LastLevel = 14;

    /// <summary>The furthest level reached (1-14).</summary>
    public int Furthest { get; private set; } = 1;

    public static string PathToFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "YoNoid", "progress.txt");

    public static GameProgress Load(string path)
    {
        var p = new GameProgress();
        try
        {
            foreach (var line in File.ReadAllLines(path))
            {
                var parts = line.Split('=', 2);
                if (parts.Length == 2 && parts[0].Trim().Equals("furthest", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int level))
                    p.Furthest = Math.Clamp(level, 1, LastLevel);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return p;
    }

    /// <summary>A level is being played: true when it is further than any before (then <see cref="Save"/>).</summary>
    public bool Reach(int level)
    {
        if (level < 1 || level > LastLevel || level <= Furthest) return false;
        Furthest = level;
        return true;
    }

    /// <summary>Writes the file; false if it could not be written.</summary>
    public bool Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, $"furthest={Furthest.ToString(CultureInfo.InvariantCulture)}\n");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

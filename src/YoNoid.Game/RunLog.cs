namespace YoNoid.Game;

/// <summary>
/// N15 step 5: the game's messages (pack problems, layers left out, setup errors) go to the console when there is one and
/// always to <c>log.txt</c> in the player's folder (<c>%AppData%\YoNoid</c>, <c>~/.config/YoNoid</c>), so a game started
/// by double-click, from a desktop icon or the Steam Deck still leaves them somewhere to read. The file holds the last run only.
/// </summary>
public static class RunLog
{
    public static string PathToFile => Path.Combine(YoNoid.Converter.RomSearch.UserDataDir, "log.txt");

    private static bool _started;

    public static void Write(string message)
    {
        Console.Error.WriteLine(message);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathToFile)!);
            string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}";
            if (!_started) File.WriteAllText(PathToFile, line);
            else File.AppendAllText(PathToFile, line);
            _started = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

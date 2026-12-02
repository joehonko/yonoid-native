namespace YoNoid.Converter;

/// <summary>What a ROM search found: the first ROM of the supported version, and the files that looked like ROMs but were not it.</summary>
public sealed record RomSearchResult(string? Found, IReadOnlyList<string> Rejected);

/// <summary>
/// First run without a console (N15 step 5, after another native port's): the game looks for the player's ROM by itself in a
/// few fixed folders, so a double-click, a desktop icon or the Steam Deck's Game Mode can build the pack with no typing.
/// Any <c>.nes</c> file (any letter case) in the folders, not their subfolders, is checked by SHA-1 (<see cref="PackSetup"/>,
/// with or without its header); the first that is the supported version wins.
/// </summary>
public static class RomSearch
{
    /// <summary>Files larger than this are not ROMs of this game and are not read.</summary>
    public const long MaxRomBytes = 4 << 20;

    /// <summary>
    /// The folders searched, in order: the program's folder (for an AppImage the folder the <c>.AppImage</c> file is in, since
    /// the program's own folder is the read-only image), then a folder named YoNoid in Documents (Windows) or the home folder,
    /// then the user data folder (<c>%AppData%\YoNoid</c>, <c>~/.config/YoNoid</c>), which also holds the pack. Duplicates are
    /// left out.
    /// </summary>
    public static IReadOnlyList<string> Folders(string programDir, string? appImage, string home, string documents, string userDataDir, bool windows)
    {
        var list = new List<string>();
        void Add(string? dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
            var comparison = windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!list.Any(d => string.Equals(d, full, comparison))) list.Add(full);
        }
        Add(!string.IsNullOrWhiteSpace(appImage) ? Path.GetDirectoryName(Path.GetFullPath(appImage)) : programDir);
        Add(windows ? (string.IsNullOrWhiteSpace(documents) ? null : Path.Combine(documents, "YoNoid"))
                    : (string.IsNullOrWhiteSpace(home) ? null : Path.Combine(home, "YoNoid")));
        Add(userDataDir);
        return list;
    }

    /// <summary>The player's data folder: <c>%AppData%\YoNoid</c> on Windows, <c>~/.config/YoNoid</c> on Linux.</summary>
    public static string UserDataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "YoNoid");

    /// <summary>The folders for this computer (<see cref="Folders(string, string?, string, string, string, bool)"/>).</summary>
    public static IReadOnlyList<string> DefaultFolders() => Folders(
        AppContext.BaseDirectory,
        Environment.GetEnvironmentVariable("APPIMAGE"),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify),
        UserDataDir,
        OperatingSystem.IsWindows());

    /// <summary>True for a file name ending in .nes, in any letter case.</summary>
    public static bool LooksLikeRom(string path) => Path.GetExtension(path).Equals(".nes", StringComparison.OrdinalIgnoreCase);

    /// <summary>Checks the ROM-like files in <paramref name="folders"/> (sorted by name in each folder) and stops at the first
    /// one of the supported version. Missing or unreadable folders are skipped.</summary>
    public static RomSearchResult Find(IEnumerable<string> folders)
    {
        var rejected = new List<string>();
        foreach (var folder in folders)
        {
            string[] files;
            try { files = Directory.Exists(folder) ? Directory.GetFiles(folder) : []; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var file in files.Where(LooksLikeRom).Order(StringComparer.Ordinal))
            {
                if (IsSupportedRom(file)) return new RomSearchResult(file, rejected);
                rejected.Add(file);
            }
        }
        return new RomSearchResult(null, rejected);
    }

    /// <summary>True when <paramref name="path"/> is the supported version of the game; false for anything else, including files that cannot be read.</summary>
    public static bool IsSupportedRom(string path)
    {
        try
        {
            if (new FileInfo(path).Length > MaxRomBytes) return false;
            PackSetup.LoadReferenceRom(path);
            return true;
        }
        catch (Exception e) when (e is PackSetupException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }
}

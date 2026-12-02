using YoNoid.Core.State;

namespace YoNoid.Game;

/// <summary>
/// The save slots on disk (N8 step 3, decision 0008): <c>%APPDATA%\YoNoid\saves\slot1.sav</c> to <c>slot3.sav</c>.
/// Writing goes to a temporary file first, so a crash while saving never spoils the slot's last save.
/// </summary>
public static class SaveSlots
{
    public const int Count = 3;

    public static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "YoNoid", "saves");

    public static string PathOf(int slot) => Path.Combine(Folder, $"slot{slot}.sav");

    public static void Write(int slot, Action<Stream> write)
    {
        Directory.CreateDirectory(Folder);
        string path = PathOf(slot), temporary = path + ".new";
        using (var file = File.Create(temporary)) write(file);
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>The slot's file in memory, or null when the slot is empty.</summary>
    public static byte[]? Read(int slot)
    {
        string path = PathOf(slot);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    /// <summary>"EMPTY", or when and where it was saved, for the toast.</summary>
    public static string Describe(int slot)
    {
        try
        {
            if (Read(slot) is not { } bytes) return "EMPTY";
            return SaveFile.ReadInfo(new MemoryStream(bytes)) is { } info ? $"{When(info)} - {Place(info)}" : "NOT A SAVE FILE";
        }
        catch (IOException) { return "CANNOT BE READ"; }
        catch (UnauthorizedAccessException) { return "CANNOT BE READ"; }
    }

    /// <summary>The save's local time for toasts: "OCT 18 14:05".</summary>
    public static string When(SaveInfo info) =>
        info.SavedUtc.ToLocalTime().ToString("MMM d HH:mm", System.Globalization.CultureInfo.InvariantCulture).ToUpperInvariant();

    /// <summary>"LEVEL 3" (from "level 3, mode Level.7").</summary>
    public static string Place(SaveInfo info) => info.Where.Split(',')[0].ToUpperInvariant();
}

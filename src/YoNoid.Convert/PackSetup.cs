using YoNoid.Assets.Pack;
using YoNoid.RomTools;

namespace YoNoid.Converter;

/// <summary>A pack could not be set up; the message is meant for the player.</summary>
public sealed class PackSetupException(string message) : Exception(message);

/// <summary>
/// First-run pack handling (N15, after another native port's PackSetup): where the game looks for its packs, and building them
/// from the player's own ROM. A pack folder holds <c>base/</c> (the base pack), <c>colours/</c> and <c>smooth/</c> (the
/// generated layers). Lookup order: the folder given on the command line, the player's folder
/// (<c>%AppData%\YoNoid\pack</c>, <c>~/.config/YoNoid/pack</c> on Linux), then the repository's <c>packs/generated</c>
/// (development). A build goes into a temporary folder and is moved into place only after every part validates, so a
/// failed build leaves nothing behind. It replaces the pack's own folders and nothing else: a pack folder can be one the
/// player keeps other files in (<c>--pack-dir</c>).
/// </summary>
public static class PackSetup
{
    public static string DefaultUserPackDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "YoNoid", "pack");

    /// <summary>The base pack inside a pack folder.</summary>
    public static string BaseOf(string packDir) => Path.Combine(packDir, "base");

    /// <summary>True when the folder holds a base pack (its manifest).</summary>
    public static bool IsPack(string? packDir) => packDir != null && File.Exists(Path.Combine(BaseOf(packDir), AssetPack.ManifestFile));

    /// <summary>The first pack folder in lookup order, or null.</summary>
    public static string? Resolve(string? cliPack, string userPackDir, string? repoPack)
    {
        foreach (var candidate in new[] { cliPack, userPackDir, repoPack })
            if (IsPack(candidate)) return Path.GetFullPath(candidate!);
        return null;
    }

    /// <summary>
    /// Null when the pack was made by this version of the converter; otherwise the "rebuild your pack" message. A pack from
    /// an older converter can lack content the game now reads, so it is refused rather than half used.
    /// </summary>
    public static string? OutdatedMessage(string packDir)
    {
        string generator;
        try { generator = AssetPack.Load(BaseOf(packDir)).Manifest.Generator; }
        catch (Exception e) when (e is IOException or FormatException or NotSupportedException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return $"The pack at {packDir} cannot be read ({e.Message}). Build it again from your ROM.";
        }
        return generator == BasePackConverter.Generator ? null
            : $"The pack at {packDir} was made by an older version ({generator}; this game needs {BasePackConverter.Generator}). Build it again from your ROM.";
    }

    /// <summary>Loads the player's ROM (with or without its header) and refuses anything but the reference version.</summary>
    public static NesRom LoadReferenceRom(string romPath)
    {
        if (!File.Exists(romPath)) throw new PackSetupException($"ROM file not found: {romPath}");
        NesRom rom;
        try { rom = NesRom.FromPlayerFile(File.ReadAllBytes(romPath)); }
        catch (RomFormatException e) { throw new PackSetupException($"{Path.GetFileName(romPath)}: {e.Message} {Accepted}"); }
        catch (IOException e) { throw new PackSetupException($"{romPath} cannot be read: {e.Message}"); }
        return CheckReference(rom, Path.GetFileName(romPath));
    }

    public static NesRom CheckReference(NesRom rom, string name = "the ROM")
    {
        if (!rom.IsReference)
            throw new PackSetupException($"{name} is not the supported version of Yo! Noid (NES, USA). Its SHA-1 is {rom.Sha1}. {Accepted} "
                + "Other regions, revisions and patched or hacked ROMs are not supported.");
        return rom;
    }

    private static string Accepted =>
        $"The game needs the ROM whose data after the 16-byte header has SHA-1 {NesRom.ReferenceHeaderlessSha1} (the whole file with its usual header: {NesRom.ReferenceSha1}).";

    /// <summary>
    /// The folders a pack is made of. The base comes last when a new pack is moved in, and leaves first when the old one is
    /// moved out: a folder without it is no pack, so a swap that is cut short is seen and built again.
    /// </summary>
    private static readonly string[] Parts = ["colours", "smooth", "base"];

    private static string FullFolder(string packDir) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(packDir));

    /// <summary>
    /// Refuses a pack folder where a build would replace something that is not a pack: a whole drive, or a folder with a
    /// <c>base</c>, <c>colours</c> or <c>smooth</c> folder of the player's own. Other files there do not matter: they stay.
    /// </summary>
    public static void CheckTarget(string packDir)
    {
        packDir = FullFolder(packDir);
        if (Path.GetDirectoryName(packDir) == null)
            throw new PackSetupException($"{packDir} is a whole drive. Give the game pack a folder of its own.");
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (IsPack(packDir) || string.Equals(packDir, FullFolder(DefaultUserPackDir), comparison)) return;
        foreach (string dir in Parts.Select(part => Path.Combine(packDir, part)))
            if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any()
                && !Directory.EnumerateDirectories(dir).Prepend(dir).Any(d => File.Exists(Path.Combine(d, AssetPack.ManifestFile))))
                throw new PackSetupException($"{dir} is not a game pack, and building one here would replace it. Nothing was changed. Choose another folder, or move that one away.");
    }

    /// <summary>
    /// Moves a complete new pack from <paramref name="built"/> (on the same drive) into <paramref name="packDir"/>. Only the
    /// pack's own folders there are replaced, all of them, so that no old layer stays over a new base; every other file
    /// stays. The old ones are set aside, not deleted, until the new ones are in place (a failed move puts them back).
    /// </summary>
    public static void PutInPlace(string built, string packDir, Action<string>? log = null)
    {
        packDir = FullFolder(packDir);
        CheckTarget(packDir);
        if (!Directory.Exists(packDir))
        {
            Directory.Move(built, packDir);
            return;
        }
        string old = Path.Combine(packDir, ".pack-old-" + Guid.NewGuid().ToString("N"));
        var done = new Stack<(string From, string To)>();
        void Move(string fromDir, string toDir, string part)
        {
            string from = Path.Combine(fromDir, part), to = Path.Combine(toDir, part);
            if (!Directory.Exists(from)) return;
            Directory.CreateDirectory(toDir);
            Directory.Move(from, to);
            done.Push((from, to));
        }
        try
        {
            foreach (string part in Parts.Reverse()) Move(packDir, old, part);
            foreach (string part in Parts) Move(built, packDir, part);
        }
        catch
        {
            while (done.TryPop(out var move)) Directory.Move(move.To, move.From);
            if (Directory.Exists(old)) Directory.Delete(old);   // empty again
            throw;
        }
        try { if (Directory.Exists(old)) Directory.Delete(old, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"The new pack is in place, but the old one could not be deleted ({e.Message}). You can delete {old}.");
        }
    }

    /// <summary>
    /// Builds the base pack and the generated layers from the ROM into <paramref name="packDir"/>: converts and validates
    /// everything in a temporary folder, then moves it into place (<see cref="PutInPlace"/>).
    /// </summary>
    public static void Build(NesRom rom, string packDir, Action<string>? log = null)
    {
        CheckReference(rom);
        log ??= _ => { };
        packDir = FullFolder(packDir);
        CheckTarget(packDir);
        // On the pack folder's own drive, also when that folder is a link to another one.
        string work = Directory.Exists(packDir) ? packDir : Path.GetDirectoryName(packDir)!;
        Directory.CreateDirectory(work);
        var temp = Path.Combine(work, ".pack-build-" + Guid.NewGuid().ToString("N"));
        var errors = new List<string>();
        try
        {
            log("Building the game's pictures and data from your ROM (once)...");
            BasePackConverter.Run(rom, new NesPalette(), BaseOf(temp));
            var problems = PackValidator.Validate(AssetPack.Load(BaseOf(temp))).Where(p => p.Severity == ProblemSeverity.Error).ToList();
            if (problems.Count > 0) throw new PackSetupException("The built pack failed its check: " + string.Join("; ", problems.Take(3)));
            log("Colouring the sprites...");
            string colours = Path.Combine(temp, "colours");
            if (GeneratedLayers.WriteColours(BaseOf(temp), colours, _ => { }, errors.Add) > 0)
                throw new PackSetupException("The sprite colour layers failed their check: " + string.Join("; ", errors.Take(3)));
            if (GeneratedLayers.HasSmooth) log("Smoothing the art...");   // N16: labs builds only
            if (GeneratedLayers.HasSmooth && GeneratedLayers.WriteSmooth(BaseOf(temp), colours, Path.Combine(temp, "smooth"), _ => { }, errors.Add) > 0)
                throw new PackSetupException("The smooth art layers failed their check: " + string.Join("; ", errors.Take(3)));
            PutInPlace(temp, packDir, log);
            log($"Pack ready: {packDir}");
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }
}

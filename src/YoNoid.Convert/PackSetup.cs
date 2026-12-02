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
/// (development). A build goes into a temporary sibling folder and is renamed into place only after every part
/// validates, so a failed build leaves nothing behind.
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
        $"The game needs the file with SHA-1 {NesRom.ReferenceSha1} (with header) or {NesRom.ReferenceHeaderlessSha1} (without header).";

    /// <summary>
    /// Builds the base pack and the generated layers from the ROM into <paramref name="packDir"/>: converts and validates
    /// everything in a temporary sibling folder, then renames it into place (an existing pack there is replaced only after
    /// the new one is complete, and put back if the move fails).
    /// </summary>
    public static void Build(NesRom rom, string packDir, Action<string>? log = null)
    {
        CheckReference(rom);
        log ??= _ => { };
        packDir = Path.GetFullPath(packDir);
        var parent = Path.GetDirectoryName(packDir)!;
        Directory.CreateDirectory(parent);
        var temp = Path.Combine(parent, ".pack-build-" + Guid.NewGuid().ToString("N"));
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
            // The old pack is set aside, not deleted, until the new one is in place (a failed move puts it back).
            string? old = Directory.Exists(packDir) ? Path.Combine(parent, ".pack-old-" + Guid.NewGuid().ToString("N")) : null;
            if (old != null) Directory.Move(packDir, old);
            try { Directory.Move(temp, packDir); }
            catch
            {
                if (old != null) Directory.Move(old, packDir);
                throw;
            }
            if (old != null) Directory.Delete(old, recursive: true);
            log($"Pack ready: {packDir}");
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }
}

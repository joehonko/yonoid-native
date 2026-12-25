using System.Text.Json;
using YoNoid.Assets.Pack;
using YoNoid.Converter;
using YoNoid.Converter.Colours;
#if YONOID_LABS
using YoNoid.Converter.Smoothing;
#endif
using YoNoid.RomTools;

// Converts the user's ROM into the base asset pack.
//   dotnet run -c Release --project src/YoNoid.Convert -- [--rom <file.nes>] [--out <folder>] [--palette <file.pal>] [--no-preview]
// Defaults: the ROM is found at Mesen/Yo! Noid (USA).nes above the current folder; the output is packs/generated/base.
// Art workflow (docs/art-workflow.md), from the base pack, no ROM needed:
//   ... -- --export-art <folder> [--scale N] [--only fx.17,fx.1*,ls0a.*] [--chr all|3,25] [--base <pack folder>]
//        Writes a starter layer pack: the chosen pictures (default all) and CHR sheets (default none), N times larger (default 4).
//   ... -- --seal <folder> [--base <pack folder>]   After editing a layer: refresh its manifest and check it.
// Level editing (docs/content-workflow.md):
//   ... -- --export-level <folder> --level N [--base <pack folder>]   Copies level N's Tiled map and block picture into a
//        layer (new or existing) to edit in Tiled; then --seal <folder> and play with --pack <folder>.
// Sprite colours (N8 step 7), also made after the base pack unless --no-colours:
//   ... -- --colour-layer [--out <folder>] [--base <pack folder>] [--no-preview]   Writes packs/generated/colours/natural
//        and .../shaded from the base pack and the colour tables in src/YoNoid.Convert/Colours/, and previews.
// Smoothed art (N10):
//   ... -- --smooth-sample [--base <pack folder>]   Writes packs/generated/preview/smooth-sample-*.png: the candidate
//        filters side by side on Noid, level 1 characters and a piece of level 1, in each sprite colour look.
//   ... -- --smooth-layer [--base <pack folder>]   Writes packs/generated/smooth/original, natural and shaded (decision
//        0009); also made after the base pack and after --colour-layer unless --no-smooth.
// Cleaner sound (N10c):
//   ... -- --sound-sample   Writes packs/generated/preview/sound-sample/*.wav: a few songs in the original sound and
//        the clean candidates (mono, stereo, stereo with reverb), from the ROM.
//   ... -- --export-midi [--base <pack>] [--out <folder>]   Writes the songs as MIDI files (N21) into packs/generated/midi/,
//        from the base pack's readable songs; needs no ROM.
// First-run pack (N15): the pack the game plays from, built atomically into the player's folder:
//   ... -- --setup [--rom <file.nes>] [--pack-dir <folder>]   Checks the ROM by SHA-1 (with or without its header),
//        builds base, colour and smooth layers into a temporary folder, validates them, then puts them in place
//        (default %AppData%\YoNoid\pack, ~/.config/YoNoid/pack on Linux).

string? romPath = null, outDir = null, palPath = null, exportArt = null, seal = null, basePath = null, only = null, chr = null, exportLevel = null;
int level = 0;
bool setup = false;
string? packDir = null;
bool preview = true, colourLayer = false, colours = true, smoothSample = false, smoothLayer = false, smooth = true, soundSample = false, exportMidi = false;
int artScale = 4;
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--rom" when i + 1 < args.Length: romPath = args[++i]; break;
        case "--setup": setup = true; break;
        case "--pack-dir" when i + 1 < args.Length: packDir = args[++i]; break;
        case "--out" when i + 1 < args.Length: outDir = args[++i]; break;
        case "--palette" when i + 1 < args.Length: palPath = args[++i]; break;
        case "--no-preview": preview = false; break;
        case "--colour-layer": colourLayer = true; break;
        case "--no-colours": colours = false; break;
        case "--smooth-sample": smoothSample = true; break;
        case "--sound-sample": soundSample = true; break;
        case "--export-midi": exportMidi = true; break;
        case "--smooth-layer": smoothLayer = true; break;
        case "--no-smooth": smooth = false; break;
        case "--export-art" when i + 1 < args.Length: exportArt = args[++i]; break;
        case "--seal" when i + 1 < args.Length: seal = args[++i]; break;
        case "--base" when i + 1 < args.Length: basePath = args[++i]; break;
        case "--scale" when i + 1 < args.Length && int.TryParse(args[i + 1], out int s): artScale = s; i++; break;
        case "--only" when i + 1 < args.Length: only = args[++i]; break;
        case "--chr" when i + 1 < args.Length: chr = args[++i]; break;
        case "--export-level" when i + 1 < args.Length: exportLevel = args[++i]; break;
        case "--level" when i + 1 < args.Length && int.TryParse(args[i + 1], out int n): level = n; i++; break;
        default:
            Console.Error.WriteLine($"Unknown or incomplete argument: {args[i]}");
            return 2;
    }
}

if (setup)
{
    romPath ??= FindUp("Mesen/Yo! Noid (USA).nes");
    if (romPath == null)
    {
        Console.Error.WriteLine("Which ROM? Pass --rom <file.nes> (Yo! Noid, NES, USA; with or without its header).");
        return 1;
    }
    try
    {
        var setupRom = PackSetup.LoadReferenceRom(romPath);
        PackSetup.Build(setupRom, packDir ?? PackSetup.DefaultUserPackDir, Console.WriteLine);
        return 0;
    }
    catch (Exception e) when (e is PackSetupException or IOException or UnauthorizedAccessException or InvalidOperationException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (colourLayer)
{
    basePath ??= Path.Combine(FindUp("YoNoid.slnx", directory: true) ?? Directory.GetCurrentDirectory(), "packs", "generated", "base");
    if (!File.Exists(Path.Combine(basePath, AssetPack.ManifestFile)))
    {
        Console.Error.WriteLine($"No base pack at {basePath}. Make it first: dotnet run -c Release --project src/YoNoid.Convert");
        return 1;
    }
    try
    {
        string colourDir = outDir ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(basePath))!, "colours");
        int code = WriteColours(basePath, colourDir, preview);
        return code != 0 || !smooth || !GeneratedLayers.HasSmooth ? code : WriteSmooth(basePath, colourDir);
    }
    catch (Exception e) when (e is InvalidOperationException or IOException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (exportMidi)
{
    basePath ??= Path.Combine(FindUp("YoNoid.slnx", directory: true) ?? Directory.GetCurrentDirectory(), "packs", "generated", "base");
    if (!File.Exists(Path.Combine(basePath, AssetPack.ManifestFile)))
    {
        Console.Error.WriteLine($"No base pack at {basePath}. Make it first: dotnet run -c Release --project src/YoNoid.Convert");
        return 1;
    }
    try
    {
        string midiDir = Path.GetFullPath(outDir ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(basePath))!, "midi"));
        foreach (string line in MidiExport.Write(ContentFiles.Load(PackStack.Load(basePath)), midiDir)) Console.WriteLine(line);
        Console.WriteLine($"Written to {midiDir}");
        return 0;
    }
    catch (Exception e) when (e is InvalidOperationException or IOException or InvalidDataException or JsonException or FormatException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (smoothLayer)
{
    basePath ??= Path.Combine(FindUp("YoNoid.slnx", directory: true) ?? Directory.GetCurrentDirectory(), "packs", "generated", "base");
    if (!File.Exists(Path.Combine(basePath, AssetPack.ManifestFile)))
    {
        Console.Error.WriteLine($"No base pack at {basePath}. Make it first: dotnet run -c Release --project src/YoNoid.Convert");
        return 1;
    }
    try
    {
        return WriteSmooth(basePath, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(basePath))!, "colours"));
    }
    catch (Exception e) when (e is InvalidOperationException or IOException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

if (smoothSample)
{
    basePath ??= Path.Combine(FindUp("YoNoid.slnx", directory: true) ?? Directory.GetCurrentDirectory(), "packs", "generated", "base");
    if (!File.Exists(Path.Combine(basePath, AssetPack.ManifestFile)))
    {
        Console.Error.WriteLine($"No base pack at {basePath}. Make it first: dotnet run -c Release --project src/YoNoid.Convert");
        return 1;
    }
#if YONOID_LABS
    string generated = Path.GetDirectoryName(Path.GetFullPath(basePath))!;
    var sheets = SmoothSample.Write(AssetPack.Load(basePath), Path.Combine(generated, "colours"), Path.Combine(generated, "preview"));
    foreach (string sheet in sheets) Console.WriteLine($"Sample sheet: {sheet}");
#else
    Console.Error.WriteLine("Smooth art is not part of this build.");
#endif
    return 0;
}

if (exportArt != null || seal != null || exportLevel != null)
{
    basePath ??= Path.Combine(FindUp("YoNoid.slnx", directory: true) ?? Directory.GetCurrentDirectory(), "packs", "generated", "base");
    if (!File.Exists(Path.Combine(basePath, AssetPack.ManifestFile)))
    {
        Console.Error.WriteLine($"No base pack at {basePath}. Make it first: dotnet run -c Release --project src/YoNoid.Convert");
        return 1;
    }
    var basePack = AssetPack.Load(basePath);
    try
    {
        string layerDir;
        if (exportLevel != null)
        {
            if (level < 1)
            {
                Console.Error.WriteLine("--export-level needs --level N (1-14).");
                return 2;
            }
            string map = ArtTools.ExportLevel(basePack, exportLevel, level);
            Console.WriteLine($"Level {level}'s map is in {map}: open it in Tiled, edit, save, then: --seal {exportLevel}");
            layerDir = exportLevel;
        }
        else if (exportArt != null)
        {
            var banks = chr == null ? [] : chr == "all"
                ? Enumerable.Range(0, basePack.Manifest.Counts.GetValueOrDefault("chrBanks", 0)).ToList()
                : chr.Split(',').Select(int.Parse).ToList();
            var (frames, sheets) = ArtTools.ExportStarter(basePack, exportArt, artScale, only?.Split(','), banks);
            Console.WriteLine($"Wrote a layer with {frames} frame images and {sheets} CHR sheets at {artScale}x into {exportArt}");
            layerDir = exportArt;
        }
        else
        {
            var sealedManifest = ArtTools.Seal(seal!);
            Console.WriteLine($"Sealed {seal}: {sealedManifest.Files.Count} files listed.");
            layerDir = seal!;
        }
        var layerProblems = PackValidator.Validate(AssetPack.Load(layerDir), new PackStack(basePack));
        foreach (var p in layerProblems) Console.Error.WriteLine(p);
        Console.WriteLine(layerProblems.Count == 0 ? "Layer validates." : $"{layerProblems.Count} problem(s) found.");
        return layerProblems.Any(p => p.Severity == ProblemSeverity.Error) ? 1 : 0;
    }
    catch (Exception e) when (e is InvalidOperationException or ArgumentException or FormatException or IOException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

romPath ??= FindUp("Mesen/Yo! Noid (USA).nes");
if (romPath == null || !File.Exists(romPath))
{
    Console.Error.WriteLine("ROM not found. Pass --rom <file.nes> (or run from a folder below the one holding Mesen/Yo! Noid (USA).nes).");
    return 1;
}
outDir ??= Path.Combine(FindUp("YoNoid.slnx", directory: true) ?? Directory.GetCurrentDirectory(), "packs", "generated", "base");

NesRom rom;
try { rom = NesRom.FromPlayerFile(File.ReadAllBytes(romPath)); }
catch (RomFormatException e)
{
    Console.Error.WriteLine($"{romPath}: {e.Message}");
    return 1;
}
if (!rom.IsReferenceVersion)
    Console.Error.WriteLine($"Warning: this is not the reference ROM (CRC32 {rom.FileCrc32:X8}); offsets may be wrong.");
var palette = palPath != null ? NesPalette.FromPalFile(palPath) : new NesPalette();

if (soundSample)
{
    string sampleDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outDir))!, "preview", "sound-sample");
    foreach (string line in SoundSample.Write(RomSound.Build(new ObjectTables(rom)), sampleDir)) Console.WriteLine(line);
    return 0;
}

Console.WriteLine($"Converting {romPath}\n  into {outDir}");
Manifest manifest;
try
{
    manifest = BasePackConverter.Run(rom, palette, outDir);
}
catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException || !rom.IsReferenceVersion)
{
    Console.Error.WriteLine(rom.IsReferenceVersion ? e.Message : $"This ROM cannot be converted ({e.Message}); only the reference version is supported.");
    return 1;
}

Console.WriteLine($"Wrote {manifest.Files.Count + 1} files.");
foreach (var (name, count) in manifest.Counts) Console.WriteLine($"  {name}: {count}");
foreach (var s in manifest.Skipped) Console.WriteLine($"  skipped {s.What}: {(s.Reason.Length > 100 ? s.Reason[..100] + "... (full list in manifest.json)" : s.Reason)}");

var problems = PackValidator.Validate(AssetPack.Load(outDir));
foreach (var p in problems) Console.Error.WriteLine(p);
Console.WriteLine(problems.Count == 0 ? "Pack validates." : $"{problems.Count} problem(s) found.");
if (preview && !problems.Any(p => p.Severity == ProblemSeverity.Error))
{
    string previewDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outDir))!, "preview");
    PreviewWriter.Write(outDir, previewDir);
    Console.WriteLine($"Preview pictures (level maps and sprite sheets) in {previewDir}");
}
if (problems.Any(p => p.Severity == ProblemSeverity.Error)) return 1;
try
{
    string colourDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outDir))!, "colours");
    int code = colours ? WriteColours(outDir, colourDir, preview) : 0;
    return code != 0 || !smooth || !GeneratedLayers.HasSmooth ? code : WriteSmooth(outDir, colourDir);
}
catch (Exception e) when (e is InvalidOperationException or IOException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

// The smoothed art layers (N10) and the sprite colour layers (N8 step 7): GeneratedLayers, with the console as the log.
static int WriteSmooth(string basePath, string colourDir) =>
    GeneratedLayers.WriteSmooth(basePath, colourDir, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(basePath))!, "smooth"), Console.WriteLine, Console.Error.WriteLine) > 0 ? 1 : 0;

static int WriteColours(string basePath, string colourDir, bool preview) =>
    GeneratedLayers.WriteColours(basePath, colourDir, Console.WriteLine, Console.Error.WriteLine,
        preview ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(colourDir))!, "preview") : null) > 0 ? 1 : 0;

static string? FindUp(string relative, bool directory = false)
{
    for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir != null; dir = dir.Parent)
    {
        string candidate = Path.Combine(dir.FullName, relative);
        if (File.Exists(candidate)) return directory ? dir.FullName : candidate;
    }
    return null;
}

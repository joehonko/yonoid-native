using System.Text.Json;
using YoNoid.Assets.Png;

namespace YoNoid.Assets.Pack;

/// <summary>An asset pack on disk, loaded. Reads files only; it knows nothing about the ROM or the original's tables.</summary>
public sealed class AssetPack
{
    public const string ManifestFile = "manifest.json", PalettesFileName = "palettes.json", FramesFileName = "frames.json";

    public string Directory { get; }
    public Manifest Manifest { get; }
    public PalettesFile Palettes { get; }
    public FramesFile Frames { get; }
    /// <summary>False for a layer without its own palettes.json (<see cref="Palettes"/> is then empty and the stack uses a lower pack's).</summary>
    public bool HasPalettes { get; }

    private AssetPack(string directory, Manifest manifest, PalettesFile? palettes, FramesFile frames)
    {
        Directory = directory;
        Manifest = manifest;
        Palettes = palettes ?? new PalettesFile();
        HasPalettes = palettes != null;
        Frames = frames;
    }

    /// <summary>
    /// Loads the JSON parts of a pack. Images are read on demand (<see cref="LoadImage"/>). Run <see cref="PackValidator"/>
    /// to check it. A base pack needs palettes.json; a layer (manifest <c>layer: true</c>) holds only what it changes.
    /// </summary>
    public static AssetPack Load(string directory)
    {
        if (!System.IO.Directory.Exists(directory)) throw new DirectoryNotFoundException($"Pack folder not found: {directory}");
        var manifest = Read<Manifest>(directory, ManifestFile, required: true)!;
        if (manifest.Format != Manifest.CurrentFormat)
            throw new NotSupportedException($"Pack format {manifest.Format} is not supported (this build reads format {Manifest.CurrentFormat}).");
        var palettes = Read<PalettesFile>(directory, PalettesFileName, required: !manifest.IsLayer);
        var frames = Read<FramesFile>(directory, FramesFileName, required: false) ?? new FramesFile();
        var animations = Read<AnimationsFile>(directory, AnimationsFileName, required: false) ?? new AnimationsFile();
        var backgrounds = Read<BackgroundsFile>(directory, BackgroundsFileName, required: false) ?? new BackgroundsFile();
        return new AssetPack(directory, manifest, palettes, frames) { Animations = animations, Backgrounds = backgrounds };
    }

    public const string AnimationsFileName = "animations.json";

    /// <summary>Extra frames for pictures (layers; empty when the pack has no animations.json).</summary>
    public AnimationsFile Animations { get; private init; } = new();

    public const string BackgroundsFileName = "backgrounds.json";

    /// <summary>Whole background pictures (layers; empty when the pack has no backgrounds.json).</summary>
    public BackgroundsFile Backgrounds { get; private init; } = new();

    /// <summary>True if the manifest lists this pack-relative file.</summary>
    public bool Has(string relativePath) => Manifest.Files.ContainsKey(relativePath);

    /// <summary>Loads one of the pack's images by its pack-relative path.</summary>
    public PngImage LoadImage(string relativePath) => PngCodec.Load(PathOf(relativePath));

    public static string LevelPath(int level) => $"levels/level{level:D2}.json";

    /// <summary>The numbers of the levels the pack holds, found from its manifest.</summary>
    public IEnumerable<int> LevelNumbers => Manifest.Files.Keys
        .Select(f => System.Text.RegularExpressions.Regex.Match(f, @"^levels/level(\d\d)\.json$"))
        .Where(m => m.Success)
        .Select(m => int.Parse(m.Groups[1].Value))
        .Order();

    public static string ScreenPath(int screen) => $"screens/screen{screen:D2}.json";

    public IEnumerable<int> ScreenNumbers => Manifest.Files.Keys
        .Select(f => System.Text.RegularExpressions.Regex.Match(f, @"^screens/screen(\d\d)\.json$"))
        .Where(m => m.Success)
        .Select(m => int.Parse(m.Groups[1].Value))
        .Order();

    public ScreenFile LoadScreenFile(int screen)
    {
        string name = ScreenPath(screen);
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<ScreenFile>(File.ReadAllText(PathOf(name)), PackJson.Options)
                ?? throw new FormatException($"{name} is empty.");
        }
        catch (System.Text.Json.JsonException e)
        {
            throw new FormatException($"{name} is not valid: {e.Message}", e);
        }
    }

    public LevelFile LoadLevelFile(int level)
    {
        string name = LevelPath(level);
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<LevelFile>(File.ReadAllText(PathOf(name)), PackJson.Options)
                ?? throw new FormatException($"{name} is empty.");
        }
        catch (System.Text.Json.JsonException e)
        {
            throw new FormatException($"{name} is not valid: {e.Message}", e);
        }
    }

    /// <summary>A level's tile layout (block map from its Tiled file, tiles from its block definitions).</summary>
    public LevelGrid LoadLevel(int level, out LevelFile file)
    {
        file = LoadLevelFile(level);
        var (columns, rows, blocks) = TiledMap.Read(File.ReadAllText(PathOf(file.Map)));
        if (columns != file.Columns || rows != file.Rows) throw new FormatException($"{file.Map} is {columns}x{rows}, level {level} says {file.Columns}x{file.Rows}.");
        return new LevelGrid(file, blocks);
    }

    public string PathOf(string relativePath) => Path.Combine(Directory, relativePath.Replace('/', Path.DirectorySeparatorChar));

    public static string ChrBankPath(int bank) => $"chr/bank{bank:D2}.png";

    /// <summary>A CHR sheet by its path (<see cref="ChrBankPath"/>); other files in <c>chr/</c> (an art tool's own, a system's) are not.</summary>
    public static bool IsChrSheet(string relativePath) => System.Text.RegularExpressions.Regex.IsMatch(relativePath, @"^chr/bank[0-9][0-9]\.png$");

    private static T? Read<T>(string directory, string name, bool required) where T : class
    {
        string path = Path.Combine(directory, name);
        if (!File.Exists(path))
        {
            if (required) throw new FileNotFoundException($"Pack file missing: {name}", path);
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), PackJson.Options) ?? throw new FormatException($"{name} is empty.");
        }
        catch (JsonException e)
        {
            throw new FormatException($"{name} is not valid: {e.Message}", e);
        }
    }
}

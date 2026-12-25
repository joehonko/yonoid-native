using System.Text.Json;
using YoNoid.Assets.Png;

namespace YoNoid.Assets.Pack;

/// <summary>
/// The art workflow (docs/art-workflow.md): export a starter layer to paint over, and seal a layer after editing it.
/// Works on packs only, never the ROM.
/// </summary>
public static class ArtTools
{
    public const string Generator = "YoNoid art export";

    /// <summary>
    /// Writes a new layer pack into <paramref name="directory"/> (which must not exist or be empty): for every layout
    /// matching <paramref name="only"/> (null = all), one of its base images enlarged <paramref name="scale"/> times
    /// (nearest), keyed by layout id so it stands for the picture with any CHR banks; and the CHR sheets of
    /// <paramref name="chrBanks"/> enlarged the same way. The images stay indexed (pixel = slot * 4 + value), so the
    /// game colours them with the live palette; they can be repainted freely or replaced by full-colour images.
    /// Returns the number of frame images and sheets written.
    /// </summary>
    public static (int Frames, int Sheets) ExportStarter(AssetPack basePack, string directory, int scale, IReadOnlyList<string>? only, IReadOnlyList<int> chrBanks, string? name = null)
    {
        if (scale is < 1 or > FrameEntry.MaxScale) throw new ArgumentOutOfRangeException(nameof(scale), $"Scale must be 1-{FrameEntry.MaxScale}.");
        if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
            throw new InvalidOperationException($"{directory} is not empty; choose a new folder (art is never overwritten).");
        var layer = new PackBuilder(Generator, null) { IsLayer = true, Name = name ?? Path.GetFileName(Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar)) };

        // One image per layout: the one most of its bank combinations share (the odd tiles of a piece come from the
        // background bank, so a picture can differ between places; the common look is the best starting point).
        int frames = 0;
        foreach (var group in basePack.Frames.Frames.GroupBy(f => FrameKey.TryParse(f.Key, out var k) ? k.LayoutId : ""))
        {
            if (group.Key == "" || (only != null && !only.Any(p => Matches(group.Key, p)))) continue;
            var entry = group.GroupBy(f => f.Value.File, StringComparer.Ordinal).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First().First().Value;
            var image = Enlarge(basePack.LoadImage(entry.File), scale);
            string file = $"frames/{group.Key}.png";
            layer.AddImage(file, image);
            layer.Frames.Frames[group.Key] = new FrameEntry
            {
                File = file, Width = image.Width, Height = image.Height,
                OriginX = entry.OriginX * scale, OriginY = entry.OriginY * scale, Scale = scale,
            };
            frames++;
        }
        foreach (int bank in chrBanks)
        {
            string path = AssetPack.ChrBankPath(bank);
            if (!basePack.Has(path)) throw new ArgumentException($"The base pack has no CHR bank {bank}.");
            layer.AddImage(path, Enlarge(basePack.LoadImage(path), scale));
        }
        if (frames == 0 && chrBanks.Count == 0) throw new ArgumentException("Nothing matched: no frames and no CHR banks to export.");
        layer.Write(directory);
        return (frames, chrBanks.Count);
    }

    /// <summary>A layout id matches a pattern: exact (<c>fx.17</c>), a prefix ending in '*' (<c>fx.1*</c>, <c>ls0a.*</c>), or <c>*</c>.</summary>
    public static bool Matches(string layoutId, string pattern) =>
        pattern.EndsWith('*') ? layoutId.StartsWith(pattern[..^1], StringComparison.Ordinal) : layoutId == pattern;

    /// <summary>Nearest-neighbour enlargement, keeping the image's kind (indexed with its palette, or true colour).</summary>
    public static PngImage Enlarge(PngImage image, int scale)
    {
        int w = image.Width * scale, h = image.Height * scale;
        if (image.IsIndexed)
        {
            var pixels = new byte[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) pixels[y * w + x] = image.Indices![y / scale * image.Width + x / scale];
            return PngImage.CreateIndexed(w, h, pixels, image.Palette!);
        }
        var argb = new int[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) argb[y * w + x] = image.Argb![y / scale * image.Width + x / scale];
        return PngImage.CreateArgb(w, h, argb);
    }

    /// <summary>
    /// Starts or extends a layer for editing level <paramref name="level"/> in Tiled (N7): copies the base pack's map
    /// (<c>levels/levelNN.tmj</c>, blocks and objects) and its block picture into <paramref name="directory"/> (files
    /// already there are kept), writes the manifest of a new layer or refreshes it. Returns the map's path.
    /// </summary>
    public static string ExportLevel(AssetPack basePack, string directory, int level, string? name = null)
    {
        string json = AssetPack.LevelPath(level);
        if (!basePack.Has(json)) throw new ArgumentException($"The base pack has no level {level}.");
        var file = JsonSerializer.Deserialize<LevelFile>(File.ReadAllText(basePack.PathOf(json)), PackJson.Options)!;
        if (!File.Exists(Path.Combine(directory, AssetPack.ManifestFile)))
        {
            if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
                throw new InvalidOperationException($"{directory} is not empty and is not a pack; refusing to write there.");
            Directory.CreateDirectory(directory);
            new PackBuilder("YoNoid.Convert --export-level", null) { IsLayer = true, Name = name ?? Path.GetFileName(Path.GetFullPath(directory)) }.Write(directory);
        }
        foreach (string path in new[] { file.Map, file.Tileset })
        {
            string target = Path.Combine(directory, path.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(target)) continue;   // keep edits already made
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(basePack.PathOf(path), target);
        }
        Seal(directory);
        return Path.Combine(directory, file.Map.Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>
    /// After editing a layer by hand: lists every file in the folder in its manifest with its current hash (files that
    /// were deleted drop out), keeping the manifest's name and layer flag. Returns the new manifest. Run the validator
    /// afterwards to check the content.
    /// </summary>
    public static Manifest Seal(string directory)
    {
        string manifestPath = Path.Combine(directory, AssetPack.ManifestFile);
        if (!File.Exists(manifestPath)) throw new FileNotFoundException($"{directory} has no manifest.json; it is not a pack.", manifestPath);
        Manifest manifest;
        try { manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(manifestPath), PackJson.Options) ?? throw new FormatException("manifest.json is empty."); }
        catch (JsonException e) { throw new FormatException($"manifest.json is not valid: {e.Message}", e); }
        manifest.Files.Clear();
        foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(directory, file).Replace('\\', '/');
            if (relative == AssetPack.ManifestFile) continue;
            manifest.Files[relative] = PackBuilder.Hash(File.ReadAllBytes(file));
        }
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, PackJson.Options) + "\n");
        return manifest;
    }
}

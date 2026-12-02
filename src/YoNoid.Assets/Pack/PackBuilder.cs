using System.Security.Cryptography;
using System.Text.Json;
using YoNoid.Assets.Png;

namespace YoNoid.Assets.Pack;

/// <summary>
/// Collects a pack's files in memory and writes them out with the manifest last (it lists every other file with its
/// SHA-256). The converter and the tests use it; the output is deterministic for the same input.
/// </summary>
public sealed class PackBuilder(string generator, string? sourceRomCrc32)
{
    private readonly SortedDictionary<string, byte[]> _files = new(StringComparer.Ordinal);

    public PalettesFile Palettes { get; set; } = new();
    public FramesFile Frames { get; } = new();
    public AnimationsFile Animations { get; } = new();
    public BackgroundsFile Backgrounds { get; } = new();
    public SortedDictionary<string, int> Counts { get; } = new(StringComparer.Ordinal);
    public List<SkippedItem> Skipped { get; } = [];

    /// <summary>Optional pack name for the manifest.</summary>
    public string? Name { get; set; }
    /// <summary>Write a layer pack: palettes.json and frames.json only when they hold something.</summary>
    public bool IsLayer { get; set; }

    public bool Contains(string relativePath) => _files.ContainsKey(relativePath);

    /// <summary>Decodes an image already added (the converter's own tests read back what it produced).</summary>
    public PngImage GetImage(string relativePath) => PngCodec.Decode(_files[relativePath]);

    /// <summary>Adds a file at a pack-relative path (forward slashes). Adding the same path twice with different bytes is a mistake.</summary>
    public void Add(string relativePath, byte[] bytes)
    {
        if (relativePath is AssetPack.ManifestFile or "" || relativePath.StartsWith('/') || relativePath.Contains(".."))
            throw new ArgumentException($"Bad pack path: {relativePath}");
        if (_files.TryGetValue(relativePath, out var existing))
        {
            if (!existing.AsSpan().SequenceEqual(bytes)) throw new InvalidOperationException($"{relativePath} added twice with different content.");
            return;
        }
        _files[relativePath] = bytes;
    }

    public void AddImage(string relativePath, PngImage image) => Add(relativePath, PngCodec.Encode(image));

    public void AddJson<T>(string relativePath, T value) =>
        Add(relativePath, System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, PackJson.Options) + "\n"));

    /// <summary>Writes every file and the manifest into <paramref name="directory"/> (created if needed; existing files are overwritten).</summary>
    public Manifest Write(string directory)
    {
        if (!IsLayer || Palettes.SystemColors.Count > 0) AddJson(AssetPack.PalettesFileName, Palettes);
        if (!IsLayer || Frames.Frames.Count > 0 || Frames.Layouts.Count > 0) AddJson(AssetPack.FramesFileName, Frames);
        if (Animations.Animations.Count > 0) AddJson(AssetPack.AnimationsFileName, Animations);
        if (Backgrounds.Levels.Count > 0 || Backgrounds.Screens.Count > 0) AddJson(AssetPack.BackgroundsFileName, Backgrounds);
        var manifest = new Manifest
        {
            Generator = generator, SourceRomCrc32 = sourceRomCrc32, Name = Name, Layer = IsLayer ? true : null,
            Counts = new(Counts, StringComparer.Ordinal), Skipped = Skipped,
        };
        foreach (var (path, bytes) in _files)
        {
            manifest.Files[path] = Hash(bytes);
            string full = Path.Combine(directory, path.Replace('/', Path.DirectorySeparatorChar));
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
        }
        File.WriteAllText(Path.Combine(directory, AssetPack.ManifestFile), JsonSerializer.Serialize(manifest, PackJson.Options) + "\n");
        return manifest;
    }

    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}

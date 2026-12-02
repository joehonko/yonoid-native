using YoNoid.Assets.Png;

namespace YoNoid.Assets.Pack;

/// <summary>
/// The base pack with layer packs on top (redrawn art, extra frames, later new content). Every lookup asks the top
/// layer first and falls through to the base: a later layer replaces or adds by key (file path, frame key, layout id,
/// image name). Layers never remove anything.
/// </summary>
public sealed class PackStack
{
    public AssetPack Base { get; }
    /// <summary>Layers from the bottom (just above the base) to the top.</summary>
    public IReadOnlyList<AssetPack> Layers { get; }
    /// <summary>The palettes of the top-most pack that has a palettes.json (the base always has one).</summary>
    public PalettesFile Palettes { get; }

    public PackStack(AssetPack basePack, IEnumerable<AssetPack>? layers = null)
    {
        if (basePack.Manifest.IsLayer) throw new FormatException($"{basePack.Directory} is a layer pack, not a base pack.");
        Base = basePack;
        Layers = (layers ?? []).ToList();
        foreach (var layer in Layers)
            if (!layer.Manifest.IsLayer) throw new FormatException($"{layer.Directory} is not a layer pack (its manifest needs \"layer\": true).");
        Palettes = TopDown.First(p => p.HasPalettes).Palettes;
    }

    /// <summary>Loads the base pack and the layers in order (the last one ends up on top).</summary>
    public static PackStack Load(string baseDirectory, IEnumerable<string>? layerDirectories = null) =>
        new(AssetPack.Load(baseDirectory), (layerDirectories ?? []).Select(AssetPack.Load));

    /// <summary>The top layer first, the base last.</summary>
    public IEnumerable<AssetPack> TopDown
    {
        get
        {
            for (int i = Layers.Count - 1; i >= 0; i--) yield return Layers[i];
            yield return Base;
        }
    }

    /// <summary>The top-most pack that holds this pack-relative file, or null.</summary>
    public AssetPack? Owner(string relativePath) => TopDown.FirstOrDefault(p => p.Has(relativePath));

    public bool Has(string relativePath) => Owner(relativePath) != null;

    /// <summary>A file's image from the top-most pack that holds it.</summary>
    public PngImage LoadImage(string relativePath) =>
        (Owner(relativePath) ?? throw new FileNotFoundException($"No pack holds {relativePath}.")).LoadImage(relativePath);

    /// <summary>A layout's pieces from the top-most pack that defines it, or null.</summary>
    public List<FramePiece>? Layout(string layoutId)
    {
        foreach (var p in TopDown)
            if (p.Frames.Layouts.TryGetValue(layoutId, out var pieces)) return pieces;
        return null;
    }

    /// <summary>
    /// The image to draw for a picture drawn with given banks, as a whole: per pack from the top, its exact frame key,
    /// then (layers only) its layout id, which stands for any banks. Null if no pack has one.
    /// </summary>
    public (AssetPack Pack, FrameEntry Entry)? FindFrame(FrameKey key)
    {
        string exact = key.ToString(), layout = key.LayoutId;
        foreach (var p in TopDown)
        {
            if (p.Frames.Frames.TryGetValue(exact, out var e)) return (p, e);
            if (p.Manifest.IsLayer && p.Frames.Frames.TryGetValue(layout, out e)) return (p, e);
        }
        return null;
    }

    /// <summary>A picture's animation from the top-most pack that has one, or null.</summary>
    public Animation? Animation(string layoutId)
    {
        foreach (var p in TopDown)
            if (p.Animations.Animations.TryGetValue(layoutId, out var a)) return a;
        return null;
    }

    /// <summary>Like <see cref="FindFrame"/> but only in layers: art that replaces the base's own drawing of a picture.</summary>
    public (AssetPack Pack, FrameEntry Entry)? FindLayerFrame(FrameKey key)
    {
        string exact = key.ToString(), layout = key.LayoutId;
        for (int i = Layers.Count - 1; i >= 0; i--)
        {
            var p = Layers[i];
            if (p.Frames.Frames.TryGetValue(exact, out var e) || p.Frames.Frames.TryGetValue(layout, out e)) return (p, e);
        }
        return null;
    }

    /// <summary>An image by any frames.json key (frame key, layout id or free name) from the top-most pack that has it.</summary>
    public (AssetPack Pack, FrameEntry Entry)? FindImage(string name)
    {
        foreach (var p in TopDown)
            if (p.Frames.Frames.TryGetValue(name, out var e)) return (p, e);
        return null;
    }
}

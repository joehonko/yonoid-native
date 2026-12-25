using YoNoid.Assets.Pack;
using YoNoid.Render;

namespace YoNoid.Game;

/// <summary>Loads the base pack and the chosen layer packs for the native picture, checking each layer against what lies below it.</summary>
public static class PackLoader
{
    /// <summary>The layers the last <see cref="Load"/> left out (errors, or not loadable); the game shows a notice for them.</summary>
    public static List<string> LeftOut { get; } = [];

    /// <summary>A short notice for the game window when layers were left out, or null.</summary>
    public static string? LeftOutNotice => LeftOut.Count == 0 ? null : $"{LeftOut.Count} LAYER{(LeftOut.Count > 1 ? "S" : "")} LEFT OUT: SEE LOG.TXT";

    /// <summary>The sprite colours were asked for but their layer is missing or has errors (the base pack's colours show).</summary>
    public static bool ColoursMissing { get; private set; }

    /// <summary>The smoothed art was asked for but its layers are missing or have errors (the unsmoothed pictures show).</summary>
    public static bool SmoothMissing { get; private set; }

    /// <summary>The generated colour layer of a look (N8 step 7), beside the base pack: <c>packs/generated/colours/natural</c> or <c>shaded</c>.</summary>
    public static string ColourLayerPath(string basePath, SpriteColours look) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(basePath).TrimEnd(Path.DirectorySeparatorChar))!, "colours", look.ToString().ToLowerInvariant());

    /// <summary>A generated smooth layer (N10): <c>packs/generated/smooth/original</c>, <c>natural</c> or <c>shaded</c>.</summary>
    public static string SmoothLayerPath(string basePath, SpriteColours look) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(basePath).TrimEnd(Path.DirectorySeparatorChar))!, "smooth", look.ToString().ToLowerInvariant());

    /// <summary>
    /// The base pack (packs/generated/base) with the layers on top in order. A layer that is missing or has errors is
    /// left out and reported in <paramref name="messages"/>; warnings are reported but the layer is used. With <paramref name="colours"/>
    /// the generated colour layer of that look goes first, just above the base; with <paramref name="smooth"/> the smooth
    /// layers follow (the originals, then that look's). Null without a base pack.
    /// </summary>
    public static PackGraphics? Load(IReadOnlyList<string> layers, List<string> messages, SpriteColours colours = SpriteColours.Original, bool smooth = false)
    {
        LeftOut.Clear();
        ColoursMissing = SmoothMissing = false;
        string? packs = ViewerOptions.FindPacks();
        if (packs == null)
        {
            messages.Add($"No game pack found yet: the first-run screen builds it from your own ROM into {YoNoid.Converter.PackSetup.DefaultUserPackDir} "
                + "(from the source code: dotnet run -c Release --project src/YoNoid.Convert -- --setup --rom <file.nes>).");
            return null;
        }
        if (YoNoid.Converter.PackSetup.OutdatedMessage(packs) is { } outdated)
        {
            messages.Add(outdated + " Run: dotnet run -c Release --project src/YoNoid.Convert -- --setup --rom <file.nes>"
                + (packs == ViewerOptions.FindRepoPacks() ? " (or, for the repository's packs/generated: dotnet run -c Release --project src/YoNoid.Convert)" : ""));
            return null;
        }
        string basePath = YoNoid.Converter.PackSetup.BaseOf(packs);
        PackStack stack;
        try
        {
            stack = new PackStack(AssetPack.Load(basePath));
            _ = new PackGraphics(stack);   // (its colours are read at once)
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            messages.Add($"The game pack at {packs} cannot be loaded: {e.Message} Build it again from your ROM (--setup).");
            return null;
        }
        // The sprite colours lie just above the base, under the user's own layers (their art wins).
        if (colours != SpriteColours.Original)
        {
            string dir = ColourLayerPath(basePath, colours);
            if (!File.Exists(Path.Combine(dir, AssetPack.ManifestFile)))
            {
                messages.Add($"Sprite colours: no colour layer at {dir}. Make it with: dotnet run -c Release --project src/YoNoid.Convert -- --colour-layer");
                ColoursMissing = true;
            }
            else if (!TryAdd(ref stack, dir, messages)) ColoursMissing = true;
        }
        // The smoothed art (decision 0009): the smoothed originals, then the smoothed colours of the look, still under the user's layers.
        if (smooth)
        {
            // Both or none: the smoothed originals alone would hide the colours.
            var looks = colours != SpriteColours.Original && !ColoursMissing ? new[] { SpriteColours.Original, colours } : [SpriteColours.Original];
            var withSmooth = stack;
            foreach (var look in looks)
            {
                string dir = SmoothLayerPath(basePath, look);
                if (!File.Exists(Path.Combine(dir, AssetPack.ManifestFile)))
                {
                    messages.Add($"Smooth art: no smooth layer at {dir}. Make it with: dotnet run -c Release --project src/YoNoid.Convert -- --smooth-layer");
                    SmoothMissing = true;
                }
                else if (!TryAdd(ref withSmooth, dir, messages)) SmoothMissing = true;
                if (SmoothMissing) break;
            }
            if (!SmoothMissing) stack = withSmooth;
        }
        foreach (string dir in layers)
            if (!TryAdd(ref stack, dir, messages)) LeftOut.Add(dir);
        return new PackGraphics(stack);
    }

    /// <summary>Puts a layer on top of the stack if it loads and has no errors (checked against what lies below); false otherwise, with the reasons in <paramref name="messages"/>.</summary>
    private static bool TryAdd(ref PackStack stack, string dir, List<string> messages)
    {
        try
        {
            var layer = AssetPack.Load(dir);
            var problems = PackValidator.Validate(layer, stack);
            foreach (var p in problems) messages.Add($"{dir}: {p}");
            if (problems.Any(p => p.Severity == ProblemSeverity.Error))
            {
                messages.Add($"{dir}: left out because of the errors above (after fixing, run --seal on it).");
                return false;
            }
            stack = new PackStack(stack.Base, [.. stack.Layers, layer]);
            messages.Add($"Layer loaded: {layer.Manifest.Name ?? dir}");
            return true;
        }
        catch (Exception e) when (e is IOException or FormatException or NotSupportedException or UnauthorizedAccessException)
        {
            messages.Add($"{dir}: cannot be loaded: {e.Message}");
            return false;
        }
    }
}

using YoNoid.Assets.Pack;
using YoNoid.Converter.Colours;
#if YONOID_LABS
using YoNoid.Converter.Smoothing;
#endif

namespace YoNoid.Converter;

/// <summary>
/// The generated layers beside the base pack: the sprite colours (N8 step 7, <c>colours/natural</c> and <c>shaded</c>) and
/// the smoothed art (N10, <c>smooth/original</c>, <c>natural</c>, <c>shaded</c>), each checked against the stack it goes on.
/// Used by the converter's command line and by the first-run pack build (<see cref="PackSetup"/>).
/// </summary>
public static class GeneratedLayers
{
    /// <summary>Writes the colour layers from the base pack into <paramref name="colourDir"/>; the number of validation errors.</summary>
    public static int WriteColours(string basePath, string colourDir, Action<string> log, Action<string> error, string? previewDir = null)
    {
        var basePack = AssetPack.Load(basePath);
        var report = ColourLayer.Write(basePack, colourDir);
        log($"Sprite colours in {colourDir} ({string.Join(", ", ColourLayer.Looks)}): {report.Pictures} pictures, {report.Keys} frame keys, {report.Images} images each.");
        foreach (var (table, missing) in report.Uncovered.Where(u => u.Value > 0))
            error($"  {table}: {missing} pixels have a shade without a rule (shown pink).");
        int errors = 0;
        foreach (string look in ColourLayer.Looks)
        {
            var problems = PackValidator.Validate(AssetPack.Load(Path.Combine(colourDir, look)), new PackStack(basePack));
            foreach (var p in problems) error($"{look}: {p}");
            errors += problems.Count(p => p.Severity == ProblemSeverity.Error);
            log(problems.Count == 0 ? $"Layer {look} validates." : $"Layer {look}: {problems.Count} problem(s) found.");
        }
        if (previewDir != null && errors == 0)
        {
            var files = ColourLayer.WritePreviews(basePack, colourDir, previewDir);
            log($"Colour previews (original, natural, shaded): {files.Count} in {previewDir}");
        }
        return errors;
    }

    /// <summary>N16: true when this build has the smoothed art (labs, private builds only).</summary>
#if YONOID_LABS
    public static readonly bool HasSmooth = true;
#else
    public static readonly bool HasSmooth = false;
#endif

    /// <summary>Writes the smooth layers from the base pack and the colour layers into <paramref name="smoothDir"/>; the number of validation errors.</summary>
    public static int WriteSmooth(string basePath, string colourDir, string smoothDir, Action<string> log, Action<string> error)
    {
#if !YONOID_LABS
        log("Smooth art is not part of this build.");
        return 0;
#else
        var basePack = AssetPack.Load(basePath);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var report = SmoothLayer.Write(basePack, colourDir, smoothDir);
        log($"Smoothed art in {smoothDir} ({watch.Elapsed.TotalSeconds:F1} s): "
            + string.Join(", ", report.Looks.Select(l => $"{l.Key} {l.Value.Keys} frame keys, {l.Value.Images} images")));
        int errors = 0;
        var original = AssetPack.Load(Path.Combine(smoothDir, "original"));
        foreach (string look in report.Looks.Keys)
        {
            // Natural and Shaded go on the base, their colour layer and the smoothed originals, as the game loads them.
            var below = look == "original" ? new PackStack(basePack)
                : new PackStack(basePack, [AssetPack.Load(Path.Combine(colourDir, look)), original]);
            var problems = PackValidator.Validate(look == "original" ? original : AssetPack.Load(Path.Combine(smoothDir, look)), below);
            foreach (var p in problems) error($"smooth {look}: {p}");
            errors += problems.Count(p => p.Severity == ProblemSeverity.Error);
            log(problems.Count == 0 ? $"Smooth layer {look} validates." : $"Smooth layer {look}: {problems.Count} problem(s) found.");
        }
        return errors;
#endif
    }
}

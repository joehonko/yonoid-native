using YoNoid.Assets.Pack;
using YoNoid.RomTools;

namespace YoNoid.Converter;

/// <summary>Turns the user's ROM into the base pack. Each exporter adds its files and counts to one <see cref="PackBuilder"/>; the manifest is written last.</summary>
public static class BasePackConverter
{
    /// <summary>
    /// Names this converter in the manifest. Raise the number when the pack's content changes in a way the game depends on:
    /// the game refuses a pack made by another number (<see cref="PackSetup.OutdatedMessage"/>; N15).
    /// </summary>
    public const string Generator = "YoNoid.Convert 0.3";

    public static Manifest Run(NesRom rom, NesPalette systemPalette, string outputDirectory)
    {
        CheckOutput(outputDirectory);
        var pack = new PackBuilder(Generator, rom.FileCrc32.ToString("X8"));
        PaletteExporter.Export(rom, systemPalette, pack);
        ChrExporter.Export(rom, pack);
        FrameExporter.Export(rom, pack);
        LevelExporter.Export(rom, pack);
        ScreenExporter.Export(rom, systemPalette, pack);
        ContentFiles.Write(RomContent.Build(rom), pack);
        ContentFiles.WriteCheckpoints(Comfort.CheckpointTable.All, pack);   // N13: the checkpoints rule's restart points (new data)
        ClassicFiles.Write(RomClassic.Build(rom), pack);
        // Only now, with everything converted: a ROM that does not convert must not cost the pack that is there.
        if (Directory.Exists(outputDirectory)) Directory.Delete(outputDirectory, recursive: true);
        Directory.CreateDirectory(outputDirectory);
        return pack.Write(outputDirectory);
    }

    /// <summary>
    /// The output folder may only hold an earlier pack of ours (it has a manifest) or nothing; an earlier pack is cleared
    /// so no stale files are left behind. Anything else is refused rather than deleted.
    /// </summary>
    private static void CheckOutput(string directory)
    {
        if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any() && !File.Exists(Path.Combine(directory, AssetPack.ManifestFile)))
            throw new InvalidOperationException($"{directory} is not empty and is not a pack (no manifest.json); refusing to write there.");
    }
}

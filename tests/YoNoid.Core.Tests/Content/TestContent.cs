using YoNoid.Assets.Pack;
using YoNoid.Converter;
using YoNoid.Core.Content;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Content;

/// <summary>
/// The test ROM's content as the game loads it: the converter writes a pack (palettes, levels with their Tiled maps,
/// content) once per test run, and the content is read back from it, each level's Tiled map applied (N7 steps 6 and 8).
/// Every replay plays this content, so the replays check the pack format and the level maps too.
/// </summary>
public static class TestContent
{
    private static readonly Lock Gate = new();
    private static (uint Crc, string Directory, GameContent Content)? _cached;
    private static (uint Crc, ClassicData Data)? _classic;

    public static GameContent For(NesRom rom) => Pack(rom).Content;

    /// <summary>The folder of the test run's pack (a temporary folder, left for the system to clean).</summary>
    public static string PackDirectory(NesRom rom) => Pack(rom).Directory;

    private static (string Directory, GameContent Content) Pack(NesRom rom)
    {
        lock (Gate)
        {
            if (_cached is { } c && c.Crc == rom.FileCrc32) return (c.Directory, c.Content);
            string dir = Path.Combine(Path.GetTempPath(), "yonoid-testpack-" + Guid.NewGuid().ToString("N"));
            var builder = new PackBuilder("test", null);
            PaletteExporter.Export(rom, new NesPalette(), builder);
            LevelExporter.Export(rom, builder);
            ContentFiles.Write(RomContent.Build(rom), builder);
            ContentFiles.WriteCheckpoints(YoNoid.Converter.Comfort.CheckpointTable.All, builder);   // as the converter does (N13)
            builder.Write(dir);
            var content = ContentFiles.Load(new PackStack(AssetPack.Load(dir)));
            _cached = (rom.FileCrc32, dir, content);
            return (dir, content);
        }
    }

    /// <summary>The test ROM's classic data (program banks and graphics), once per test run.</summary>
    public static ClassicData ClassicFor(NesRom rom)
    {
        lock (Gate)
        {
            if (_classic is { } c && c.Crc == rom.FileCrc32) return c.Data;
            var data = RomClassic.Build(rom);
            _classic = (rom.FileCrc32, data);
            return data;
        }
    }

    /// <summary>Writes <paramref name="content"/> alone to a temporary pack and loads it back.</summary>
    public static GameContent ThroughPack(GameContent content)
    {
        string dir = Path.Combine(Path.GetTempPath(), "yonoid-content-" + Guid.NewGuid().ToString("N"));
        try
        {
            var builder = new PackBuilder("test", null);
            ContentFiles.Write(content, builder);
            builder.Write(dir);
            return ContentFiles.Load(new PackStack(AssetPack.Load(dir)));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    /// <summary>The test pack with a layer holding <paramref name="files"/> (pack path to bytes) on top; the content loaded from both.</summary>
    public static GameContent WithLayer(NesRom rom, IReadOnlyDictionary<string, byte[]> files, out string layerDirectory)
    {
        layerDirectory = Path.Combine(Path.GetTempPath(), "yonoid-layer-" + Guid.NewGuid().ToString("N"));
        var builder = new PackBuilder("test", null) { IsLayer = true, Name = "test layer" };
        foreach (var (path, bytes) in files) builder.Add(path, bytes);
        builder.Write(layerDirectory);
        var stack = new PackStack(AssetPack.Load(PackDirectory(rom)), [AssetPack.Load(layerDirectory)]);
        return ContentFiles.Load(stack);
    }
}

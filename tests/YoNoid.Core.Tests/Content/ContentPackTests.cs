using System.Text.Json;
using YoNoid.Assets.Pack;
using YoNoid.Converter;
using YoNoid.Core.Content;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Content;

/// <summary>N7 step 6: the content written to a pack and read back equals the content built from the ROM; scripts round-trip as text.</summary>
[Trait("Category", "Rom")]
public class ContentPackTests
{
    private static string J<T>(T value) => JsonSerializer.Serialize(value, ContentFiles.Json);

    [SkippableFact]
    public void Scripts_and_paths_round_trip_through_their_text()
    {
        var c = RomContent.Build(NesRom.Load(Fixtures.Require(Fixtures.RomPath)));
        foreach (var s in c.Scripts.Where(s => s != null))
            Assert.Equal(s!.Bytes, ScriptText.Assemble(ScriptText.Disassemble(s.Bytes)));
        foreach (var p in c.Paths.Where(p => p != null))
            Assert.Equal(p!.Bytes, ScriptText.AssemblePath(ScriptText.DisassemblePath(p.Bytes)));
    }

    [SkippableFact]
    public void Content_read_back_from_a_pack_equals_the_rom_content()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var c = RomContent.Build(rom);
        var loaded = TestContent.ThroughPack(c);

        Assert.Equal(J(c.Kinds), J(loaded.Kinds));
        Assert.Equal(J(c.Objects), J(loaded.Objects));
        Assert.Equal(J(c.Common), J(loaded.Common));
        Assert.Equal(J(c.Game), J(loaded.Game));
        Assert.Equal(J(c.Player), J(loaded.Player));
        Assert.Equal(J(new SortedDictionary<int, StartObject[]>(c.StartObjects)), J(new SortedDictionary<int, StartObject[]>(loaded.StartObjects)));
        for (int n = 0; n < Math.Max(c.Screens.Length, loaded.Screens.Length); n++)
            Assert.Equal(J(n < c.Screens.Length ? c.Screens[n] : null), J(n < loaded.Screens.Length ? loaded.Screens[n] : null));
        for (int s = 0; s < 0x100; s++) Assert.Equal(J(c.Scripts[s]), J(loaded.Scripts[s]));
        for (int p = 0; p < c.Paths.Length; p++) Assert.Equal(J(c.Paths[p]), J(loaded.Paths[p]));
    }

    [SkippableFact]
    public void Classic_data_round_trips_through_its_pack_files()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var data = RomClassic.Build(rom);
        string dir = Path.Combine(Path.GetTempPath(), "yonoid-classic-" + Guid.NewGuid().ToString("N"));
        try
        {
            var builder = new PackBuilder("test", null);
            ClassicFiles.Write(data, builder);
            builder.Write(dir);
            var stack = new PackStack(AssetPack.Load(dir));
            Assert.True(ClassicFiles.Has(stack));
            var loaded = ClassicFiles.Load(stack);
            Assert.Equal(data.SpriteLayouts.Bytes, loaded.SpriteLayouts.Bytes);
            Assert.Equal(rom.Chr.ToArray(), loaded.Chr);
            Assert.Equal(new ObjectTables(rom).InBankWord(0, 0x8005), loaded.SpriteLayouts.ReadWord(0x8005));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    /// <summary>N20: saves made when this data was raw classic/ files must still load; a layer that changes it is other content.</summary>
    [Fact]
    public void The_scene_files_count_in_the_signature_only_in_a_layer()
    {
        string root = Path.Combine(Path.GetTempPath(), "yonoid-signature-" + Guid.NewGuid().ToString("N"));
        AssetPack Pack(string name, bool layer, params string[] files)
        {
            var b = new PackBuilder("test", null) { IsLayer = layer, Name = layer ? name : null };
            foreach (string f in files) b.Add(f, "x"u8.ToArray());
            b.Write(Path.Combine(root, name));
            return AssetPack.Load(Path.Combine(root, name));
        }
        try
        {
            string before = ContentFiles.Signature(new PackStack(Pack("base", false, "content/kinds.json")));
            var after = Pack("base", false, "content/kinds.json", "content/messages.txt", "content/sounds/s20.txt");
            Assert.Equal(before, ContentFiles.Signature(new PackStack(after)));
            Assert.NotEqual(before, ContentFiles.Signature(new PackStack(after, [Pack("texts", true, "content/messages.txt")])));
            Assert.NotEqual(before, ContentFiles.Signature(new PackStack(after, [Pack("songs", true, "content/sounds/s20.txt")])));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [SkippableFact]
    public void A_script_assembles_from_its_text()
    {
        var bytes = ScriptText.Assemble("""
            # a hopper: speed 2, walks left, jumps, loops
            speed 2
            dir 6
            top:
            move $20
            jump 4 $03
            turn
            goto top
            """);
        Assert.Equal(new byte[] { 0x22, 0x06, 0x40, 0x20, 0xA4, 0x03, 0x45, 0x48, 0xFA }, bytes);
        Assert.Throws<FormatException>(() => ScriptText.Assemble("fly 3"));
        Assert.Throws<FormatException>(() => ScriptText.Assemble("goto nowhere"));
    }
}

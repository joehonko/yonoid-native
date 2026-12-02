using System.Text;
using YoNoid.Assets.Pack;
using YoNoid.Converter.Comfort;
using YoNoid.Core.Content;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Content;

/// <summary>
/// N13 step 5: the restart points of the checkpoints rule are pack data (<c>content/checkpoints.json</c>): the base pack
/// has the approved table, a layer can replace it, bad points are refused, a level edited above them keeps none, and
/// the file stays out of the content signature unless a game uses checkpoints.
/// </summary>
[Trait("Category", "Rom")]
public class CheckpointDataTests
{
    private static NesRom Rom() => NesRom.Load(Fixtures.Require(Fixtures.RomPath));

    private static byte[] Points(string json) => Encoding.UTF8.GetBytes($"{{ \"checkpoints\": [ {json} ] }}");

    [SkippableFact]
    public void The_base_pack_has_the_approved_points()
    {
        var content = TestContent.For(Rom());
        Assert.Equal(26, content.Checkpoints.Count);
        Assert.Equal(CheckpointTable.All.OrderBy(c => c.Level), content.Checkpoints);
        for (int level = 1; level <= 14; level++) Assert.Contains(content.Checkpoints, c => c.Level == level);
        Assert.Equal(new CheckpointDef(9, 1, 0, 0), content.Checkpoints.Single(c => c.Level == 9));
        Assert.Equal([new CheckpointDef(13, 0, 1920, 168, 72), new CheckpointDef(13, 0, 720, 152, 112)], content.Checkpoints.Where(c => c.Level == 13));
    }

    [SkippableFact]
    public void A_layer_replaces_the_points_and_they_are_put_in_order()
    {
        var content = TestContent.WithLayer(Rom(), new Dictionary<string, byte[]>
        {
            [ContentFiles.Checkpoints] = Points("""
                { "level": 3, "part": 0, "camera": 3000, "dropX": 64 },
                { "level": 3, "part": 0, "camera": 1000, "dropX": 48 },
                { "level": 13, "part": 0, "camera": 720, "dropX": 48, "dropY": 100 },
                { "level": 13, "part": 0, "camera": 1920, "dropX": 48 }
                """),
        }, out _);
        Assert.Equal(
            [new CheckpointDef(3, 0, 1000, 48), new CheckpointDef(3, 0, 3000, 64), new CheckpointDef(13, 0, 1920, 48), new CheckpointDef(13, 0, 720, 48, 100)],
            content.Checkpoints);
    }

    [SkippableTheory]
    [InlineData("""{ "level": 1, "part": 0, "camera": 3900, "dropX": 48 }""", "camera 3900 is outside 0-3840")]
    [InlineData("""{ "level": 2, "part": 1, "camera": 0, "dropX": 0 }""", "only level 9")]
    [InlineData("""{ "level": 4, "part": 0, "camera": 64, "dropX": 250 }""", "drop x 250")]
    [InlineData("""{ "level": 15, "part": 0, "camera": 0, "dropX": 48 }""", "no such level")]
    [InlineData("""{ "level": 13, "part": 0, "camera": 2880, "dropX": 48 }""", "outside 0-2640")]
    [InlineData("""{ "level": 13, "part": 0, "camera": 2000, "dropX": 48 }""", "not a whole page")]
    [InlineData("""{ "level": 6, "part": 0, "camera": 512, "dropX": 48, "dropY": 220 }""", "drop y 220")]
    public void Bad_points_are_refused(string point, string message)
    {
        var e = Assert.Throws<InvalidDataException>(() => TestContent.WithLayer(Rom(), new Dictionary<string, byte[]> { [ContentFiles.Checkpoints] = Points(point) }, out _));
        Assert.Contains(message, e.Message);
    }

    [SkippableFact]
    public void A_level_edited_above_the_points_keeps_none()
    {
        var rom = Rom();
        string map = File.ReadAllText(Path.Combine(TestContent.PackDirectory(rom), "levels", "level01.tmj"));
        string layer = Path.Combine(Path.GetTempPath(), "yonoid-layer-" + Guid.NewGuid().ToString("N"));
        var builder = new PackBuilder("test", null) { IsLayer = true, Name = "edited level 1" };
        builder.Add("levels/level01.tmj", Encoding.UTF8.GetBytes(map));
        builder.Write(layer);
        var notes = new List<string>();
        var content = ContentFiles.Load(new PackStack(AssetPack.Load(TestContent.PackDirectory(rom)), [AssetPack.Load(layer)]), notes);
        Assert.DoesNotContain(content.Checkpoints, c => c.Level == 1);
        Assert.Contains(content.Checkpoints, c => c.Level == 2);
        Assert.Contains(notes, n => n.StartsWith("level 1: its map was edited after the restart points", StringComparison.Ordinal));
    }

    [SkippableFact]
    public void The_points_count_in_a_save_signature_only_with_checkpoints()
    {
        var rom = Rom();
        var baseStack = new PackStack(AssetPack.Load(TestContent.PackDirectory(rom)));
        TestContent.WithLayer(rom, new Dictionary<string, byte[]> { [ContentFiles.Checkpoints] = Points("""{ "level": 5, "part": 0, "camera": 512, "dropX": 48 }""") }, out string layer);
        var layered = new PackStack(AssetPack.Load(TestContent.PackDirectory(rom)), [AssetPack.Load(layer)]);
        Assert.Equal(ContentFiles.Signature(baseStack), ContentFiles.Signature(layered));   // other points: the same content
        string a = ContentFiles.CheckpointSignature(baseStack), b = ContentFiles.CheckpointSignature(layered);
        Assert.NotEqual(a, b);
        string content = ContentFiles.Signature(baseStack);
        Assert.Equal(content, ContentFiles.SaveSignature(content, a, usesCheckpoints: false));
        Assert.NotEqual(ContentFiles.SaveSignature(content, a, true), ContentFiles.SaveSignature(content, b, true));
    }
}

using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Core.Tests.Content;
using YoNoid.Render;

namespace YoNoid.Core.Tests;

/// <summary>What the game does with packs that are not as they should be, on a made-up base pack (no ROM needed).</summary>
public sealed class SyntheticPackTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "yonoid-synthetic-" + Guid.NewGuid().ToString("N"));
    private string Base => Path.Combine(_dir, "base");
    private string Layer => Path.Combine(_dir, "layer");

    public SyntheticPackTests() => SyntheticContent.WritePack(Base, "test");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void The_made_up_base_pack_validates_and_loads()
    {
        var pack = AssetPack.Load(Base);
        Assert.Empty(PackValidator.Validate(pack));
        var content = ContentFiles.Load(new PackStack(pack));
        Assert.Equal(0xBE, content.Kinds.Length);
    }

    [Fact]
    public void Files_beside_the_tile_sheets_of_a_layer_are_no_sheets()
    {
        var b = new PackBuilder("test", null) { IsLayer = true };
        b.AddImage(AssetPack.ChrBankPath(3), PngImage.CreateIndexed(256, 256, new byte[256 * 256], [0, 1, 2, 3]));
        b.Write(Layer);
        // What an art program and a file manager leave there; --seal lists every file of the folder.
        File.WriteAllText(Path.Combine(Layer, "chr", "bank03.psd"), "8BPS");
        File.WriteAllText(Path.Combine(Layer, "chr", ".DS_Store"), "x");
        ArtTools.Seal(Layer);

        var stack = new PackStack(AssetPack.Load(Base));
        var layer = AssetPack.Load(Layer);
        Assert.Empty(PackValidator.Validate(layer, stack));
        Assert.Equal(2, new PackGraphics(new PackStack(stack.Base, [layer])).ArtScale);
    }

    [Theory]
    [InlineData("frames.json", """{ "layouts": null }""")]
    [InlineData("frames.json", """{ "frames": { "fx.17": null } }""")]
    [InlineData("animations.json", """{ "animations": { "fx.17": { "frames": null } } }""")]
    [InlineData("backgrounds.json", """{ "levels": { "1": null } }""")]
    [InlineData("content/additions.json", """{ "scripts": [ null ] }""")]
    [InlineData("content/kinds.json", "[ null ]")]
    [InlineData("content/contest.json", """{ "rivalOfLevel": [] }""")]
    public void Layer_data_of_the_wrong_shape_is_an_error_not_a_crash(string file, string text)
    {
        var b = new PackBuilder("test", null) { IsLayer = true };
        b.Add(file, System.Text.Encoding.UTF8.GetBytes(text));
        b.Write(Layer);
        var problems = PackValidator.Validate(AssetPack.Load(Layer), new PackStack(AssetPack.Load(Base)));
        Assert.Contains(problems, p => p.Severity == ProblemSeverity.Error);
    }

    [Theory]
    [InlineData("start:\nspeed 3\nmove 8\ngoto start\n", true)]
    [InlineData("wait 10\nvanish\n", true)]
    [InlineData("speed 3\nturn\n", false)]
    [InlineData("speed 3\nmove 8\n", false)]
    [InlineData("", false)]
    public void A_layers_script_must_not_run_past_its_end(string text, bool good)
    {
        var b = new PackBuilder("test", null) { IsLayer = true };
        b.Add("content/scripts/new.txt", System.Text.Encoding.UTF8.GetBytes(text));
        b.Add(ContentAdditions.File, """{ "scripts": [ { "name": "new", "file": "content/scripts/new.txt" } ] }"""u8.ToArray());
        b.Write(Layer);
        var problems = PackValidator.Validate(AssetPack.Load(Layer), new PackStack(AssetPack.Load(Base)));
        if (good) Assert.Empty(problems);
        else Assert.Contains("past its end", Assert.Single(problems).Message, StringComparison.Ordinal);
    }

    /// <summary>The committed sample layer goes onto the made-up base (its level placement aside, which needs the level's map).</summary>
    [Fact]
    public void The_sample_enemys_script_is_whole()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "YoNoid.slnx"))) dir = Path.GetDirectoryName(dir);
        string text = File.ReadAllText(Path.Combine(dir!, "packs", "samples", "new-enemy", "content", "scripts", "hopper.txt"));
        Assert.Equal(-1, YoNoid.Core.Content.ScriptText.RunsOff(YoNoid.Core.Content.ScriptText.Assemble(text)));
    }

    [Theory]
    [InlineData("a:\n  repeat forever a\n")]
    [InlineData("a:\n  call a\n  end\n")]
    public void A_song_that_never_plays_a_note_ends_instead_of_hanging(string track)
    {
        var song = YoNoid.Core.Content.SongText.Read("s", "sound $20\n  track pulse1 notes a\nat $9000 room 20\n" + track);
        var engine = new YoNoid.Core.Audio.SoundEngine(new YoNoid.Core.Content.SoundData(new int[12], [song]));
        engine.Request(0x20);
        Assert.Equal(0x20, engine.SoundOn(0));
        engine.Update();
        Assert.Equal(0, engine.SoundOn(0));
    }

    [Fact]
    public void A_rom_that_does_not_convert_leaves_the_earlier_pack_alone()
    {
        byte[] file = [(byte)'N', (byte)'E', (byte)'S', 0x1A, 8, 16, 0x10, 8, .. new byte[8 + 0x40000]];   // the right shape, nothing in it
        var before = Directory.GetFiles(Base, "*", SearchOption.AllDirectories).Order().ToArray();
        Assert.ThrowsAny<Exception>(() => YoNoid.Converter.BasePackConverter.Run(YoNoid.RomTools.NesRom.Parse(file), new YoNoid.RomTools.NesPalette(), Base));
        Assert.Equal(before, Directory.GetFiles(Base, "*", SearchOption.AllDirectories).Order());
    }

    [Theory]
    [InlineData("manifest.json")]
    [InlineData("palettes.json")]
    [InlineData("frames.json")]
    public void A_pack_file_holding_only_null_is_refused(string file)
    {
        File.WriteAllText(Path.Combine(Base, file), "null");
        Assert.Throws<FormatException>(() => AssetPack.Load(Base));
    }

    [Theory]
    [InlineData("""{"width":1,"height":1,"tilesets":[{"firstgid":1}],"layers":[{"type":"tilelayer","data":[2147483649]}]}""", "flipped")]
    [InlineData("""{"width":1,"height":1,"tilesets":[{"firstgid":1}],"layers":[{"type":"tilelayer","encoding":"base64","data":"AAAA"}]}""", "CSV")]
    [InlineData("""{"width":1,"height":1,"tilesets":[],"layers":[{"type":"tilelayer","data":[1]}]}""", "form")]
    [InlineData("""{"height":1,"layers":[]}""", "form")]
    [InlineData("[]", "form")]
    public void Tiled_maps_saved_with_other_settings_give_a_message(string json, string expected) =>
        Assert.Contains(expected, Assert.Throws<FormatException>(() => TiledMap.Read(json)).Message, StringComparison.Ordinal);
}

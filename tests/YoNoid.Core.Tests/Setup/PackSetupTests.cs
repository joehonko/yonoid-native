using YoNoid.Assets.Pack;
using YoNoid.Converter;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Setup;

/// <summary>N15: the first-run pack set-up: the ROM check by SHA-1, the lookup order, outdated packs, the atomic build.</summary>
public sealed class PackSetupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "yonoid-setup-" + Guid.NewGuid().ToString("N"));

    public PackSetupTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private string Dir(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    /// <summary>A pack folder whose base manifest names <paramref name="generator"/> (no other files).</summary>
    private string FakePack(string name, string generator = BasePackConverter.Generator)
    {
        string dir = Dir(name);
        new PackBuilder(generator, null).Write(PackSetup.BaseOf(dir));
        return dir;
    }

    /// <summary>A well-formed .nes file that is not the game: the reference board's sizes, all zeros.</summary>
    private string FakeRom(string name)
    {
        var file = new byte[NesRom.HeaderSize + NesRom.ReferenceHeaderlessSize];
        "NES\x1A"u8.CopyTo(file);
        file[4] = 8; file[5] = 16; file[6] = 0x10; file[7] = 0x08;
        string path = Path.Combine(_root, name);
        File.WriteAllBytes(path, file);
        return path;
    }

    [SkippableFact]
    public void The_reference_ROM_is_accepted_with_and_without_its_header()
    {
        byte[] file = File.ReadAllBytes(Fixtures.Require(Fixtures.RomPath));
        var headered = NesRom.FromPlayerFile(file);
        Assert.True(headered.IsReference);
        Assert.Equal(NesRom.ReferenceSha1, headered.Sha1);

        string bare = Path.Combine(_root, "bare.nes");
        File.WriteAllBytes(bare, file[NesRom.HeaderSize..]);
        var rom = PackSetup.LoadReferenceRom(bare);
        Assert.True(rom.IsReference);
        Assert.Equal(file, rom.File.ToArray());   // the header it gets is the reference file's own
    }

    [Fact]
    public void Another_ROM_is_refused_naming_its_hash_and_the_accepted_ones()
    {
        var e = Assert.Throws<PackSetupException>(() => PackSetup.LoadReferenceRom(FakeRom("other.nes")));
        Assert.Contains(NesRom.ReferenceSha1, e.Message);
        Assert.Contains(NesRom.ReferenceHeaderlessSha1, e.Message);
        Assert.Contains("SHA-1 is ", e.Message);
    }

    [Fact]
    public void A_file_that_is_no_ROM_and_a_missing_file_give_plain_messages()
    {
        string junk = Path.Combine(_root, "notes.txt");
        File.WriteAllText(junk, "not a ROM");
        var e = Assert.Throws<PackSetupException>(() => PackSetup.LoadReferenceRom(junk));
        Assert.Contains(NesRom.ReferenceSha1, e.Message);
        Assert.Throws<PackSetupException>(() => PackSetup.LoadReferenceRom(Path.Combine(_root, "missing.nes")));
    }

    [Fact]
    public void Lookup_order_is_command_line_then_player_folder_then_repository()
    {
        string cli = FakePack("cli"), user = FakePack("user"), repo = FakePack("repo");
        string empty = Dir("empty");
        Assert.Equal(cli, PackSetup.Resolve(cli, user, repo));
        Assert.Equal(user, PackSetup.Resolve(null, user, repo));
        Assert.Equal(user, PackSetup.Resolve(empty, user, repo));   // a folder without a base manifest does not count
        Assert.Equal(repo, PackSetup.Resolve(null, empty, repo));
        Assert.Null(PackSetup.Resolve(null, empty, null));
    }

    [Fact]
    public void A_pack_from_another_converter_version_is_refused()
    {
        Assert.Null(PackSetup.OutdatedMessage(FakePack("current")));
        string old = FakePack("old", "YoNoid.Convert 0.1");
        string? message = PackSetup.OutdatedMessage(old);
        Assert.NotNull(message);
        Assert.Contains("YoNoid.Convert 0.1", message);
        Assert.Contains("again", message);
    }

    [Fact]
    public void A_refused_ROM_leaves_nothing_and_keeps_the_old_pack()
    {
        string target = FakePack("pack");
        var rom = NesRom.Parse(File.ReadAllBytes(FakeRom("other.nes")));
        Assert.Throws<PackSetupException>(() => PackSetup.Build(rom, target));
        Assert.True(PackSetup.IsPack(target));
        Assert.Empty(Directory.GetDirectories(_root, ".pack-*"));
    }

    [SkippableFact]
    public void The_build_makes_a_complete_current_pack_and_leaves_no_temporary_folder()
    {
        var rom = PackSetup.LoadReferenceRom(Fixtures.Require(Fixtures.RomPath));
        string target = Path.Combine(_root, "pack");
        var steps = new List<string>();
        PackSetup.Build(rom, target, steps.Add);
        Assert.True(PackSetup.IsPack(target));
        Assert.Null(PackSetup.OutdatedMessage(target));
        foreach (string layer in GeneratedLayers.HasSmooth
            ? new[] { "colours/natural", "colours/shaded", "smooth/original", "smooth/natural", "smooth/shaded" }
            : ["colours/natural", "colours/shaded"])
            Assert.True(File.Exists(Path.Combine(target, layer, AssetPack.ManifestFile)), layer);
        Assert.Empty(Directory.GetDirectories(_root, ".pack-*"));
        Assert.Contains(steps, s => s.StartsWith("Pack ready", StringComparison.Ordinal));
    }
}

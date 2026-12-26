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

    /// <summary>v1.2.1: the same game data behind another header (iNES 1.0, or a tool's name in the unused bytes) is the same ROM.</summary>
    [SkippableTheory]
    [InlineData("")]
    [InlineData("DiskDude!")]
    public void The_reference_ROM_is_accepted_with_an_older_header(string filler)
    {
        byte[] file = File.ReadAllBytes(Fixtures.Require(Fixtures.RomPath));
        byte[] older = [.. file];
        older.AsSpan(7, 9).Clear();
        System.Text.Encoding.ASCII.GetBytes(filler).CopyTo(older, 7);
        string path = Path.Combine(_root, "older.nes");
        File.WriteAllBytes(path, older);
        var rom = PackSetup.LoadReferenceRom(path);
        Assert.True(rom.IsReference);
        Assert.Equal(file, rom.File.ToArray());   // it gets the reference file's own header

        older[NesRom.HeaderSize + 0x1234] ^= 1;   // one changed bit of the game itself is still another version
        File.WriteAllBytes(path, older);
        Assert.Throws<PackSetupException>(() => PackSetup.LoadReferenceRom(path));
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

    /// <summary>A pack folder among the player's own files: an old pack with a smooth layer, a ROM and a folder of notes.</summary>
    private string OldPackAmongOtherFiles()
    {
        string target = FakePack("games", "YoNoid.Convert 0.1");
        foreach (var (file, text) in new[] { ("base/stale.txt", "old"), ("smooth/original/" + AssetPack.ManifestFile, "{}"), ("game.nes", "my ROM"), ("photos/notes.txt", "mine") })
        {
            string path = Path.Combine(target, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
        return target;
    }

    /// <summary>v1.2.1: a build into a folder that held other things (here a ROM and notes) deleted them all.</summary>
    [Fact]
    public void A_new_pack_replaces_only_the_old_one_and_keeps_every_other_file_in_the_folder()
    {
        string target = OldPackAmongOtherFiles();
        PackSetup.PutInPlace(FakePack("built"), target + Path.DirectorySeparatorChar);

        Assert.Equal("my ROM", File.ReadAllText(Path.Combine(target, "game.nes")));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(target, "photos", "notes.txt")));
        Assert.Null(PackSetup.OutdatedMessage(target));
        Assert.False(File.Exists(Path.Combine(target, "base", "stale.txt")));
        Assert.False(Directory.Exists(Path.Combine(target, "smooth")));   // no layer of the old pack stays over the new base
        Assert.Empty(Directory.GetDirectories(target, ".pack-*"));
    }

    [SkippableFact]
    public void A_swap_that_fails_puts_the_old_pack_back()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "an open file stops a move on Windows only");
        string target = OldPackAmongOtherFiles();
        using (File.Open(Path.Combine(target, "smooth", "original", AssetPack.ManifestFile), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<Exception>(() => PackSetup.PutInPlace(FakePack("built"), target));
        Assert.Contains("0.1", PackSetup.OutdatedMessage(target));   // still the old one, whole
        Assert.True(File.Exists(Path.Combine(target, "base", "stale.txt")));
        Assert.True(File.Exists(Path.Combine(target, "smooth", "original", AssetPack.ManifestFile)));
        Assert.Equal("my ROM", File.ReadAllText(Path.Combine(target, "game.nes")));
        Assert.Empty(Directory.GetDirectories(target, ".pack-*"));
    }

    /// <summary>v1.2.1: a read-only file in the old pack made a build that had worked end as failed.</summary>
    [SkippableFact]
    public void An_old_pack_that_cannot_be_deleted_is_only_reported()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "a read-only file stops a delete on Windows only");
        string target = OldPackAmongOtherFiles();
        File.SetAttributes(Path.Combine(target, "base", "stale.txt"), FileAttributes.ReadOnly);
        var log = new List<string>();
        PackSetup.PutInPlace(FakePack("built"), target, log.Add);
        Assert.Null(PackSetup.OutdatedMessage(target));
        string left = Assert.Single(Directory.GetDirectories(target, ".pack-old-*"));
        Assert.Contains(left, Assert.Single(log));
        foreach (string file in Directory.GetFiles(left, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);   // for the clean-up
    }

    /// <summary>v1.2.1: a folder of the player's that happens to have a pack part's name is never replaced.</summary>
    [Theory]
    [InlineData("base")]
    [InlineData("Colours")]
    [InlineData("smooth")]
    public void A_folder_of_the_players_own_with_a_pack_parts_name_is_refused(string name)
    {
        string target = Dir("stuff"), mine = Path.Combine(target, name, "mine.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(mine)!);
        File.WriteAllText(mine, "mine");
        if (!Directory.Exists(Path.Combine(target, name.ToLowerInvariant()))) return;   // letter case matters here: not the same folder
        var e = Assert.Throws<PackSetupException>(() => PackSetup.CheckTarget(target));
        Assert.Contains("not a game pack", e.Message);
        Assert.Equal("mine", File.ReadAllText(mine));
    }

    [Fact]
    public void Folders_a_pack_can_go_to_are_not_refused()
    {
        PackSetup.CheckTarget(Path.Combine(_root, "new"));
        PackSetup.CheckTarget(Dir("empty"));
        PackSetup.CheckTarget(FakePack("pack"));
        string damaged = FakePack("damaged");
        File.WriteAllText(Path.Combine(PackSetup.BaseOf(damaged), AssetPack.ManifestFile), "");   // a damaged pack is repaired by a build
        PackSetup.CheckTarget(damaged);
        string other = Dir("other");
        File.WriteAllText(Path.Combine(other, "mine.txt"), "mine");
        PackSetup.CheckTarget(other);
        Assert.Throws<PackSetupException>(() => PackSetup.CheckTarget(Path.GetPathRoot(_root)!));   // a whole drive
    }
}

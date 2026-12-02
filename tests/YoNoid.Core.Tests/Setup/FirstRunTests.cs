using YoNoid.Converter;
using YoNoid.Render;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Setup;

/// <summary>N15 step 5: the ROM search of the first run and the first-run screen's steps.</summary>
public sealed class FirstRunTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "yonoid-firstrun-" + Guid.NewGuid().ToString("N"));

    public FirstRunTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private string Dir(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    [Fact]
    public void Folders_are_the_program_folder_then_a_YoNoid_folder_then_the_user_folder()
    {
        string program = Dir("program"), docs = Dir("docs"), home = Dir("home"), user = Dir("user");
        var windows = RomSearch.Folders(program, null, home, docs, user, windows: true);
        Assert.Equal([program, Path.Combine(docs, "YoNoid"), user], windows);
        var linux = RomSearch.Folders(program, Path.Combine(Dir("apps"), "YoNoid-x86_64.AppImage"), home, docs, user, windows: false);
        Assert.Equal([Path.Combine(_root, "apps"), Path.Combine(home, "YoNoid"), user], linux);
        Assert.Single(RomSearch.Folders(user, null, "", "", user, windows: true));   // duplicates left out
    }

    [Fact]
    public void The_search_reports_files_that_are_not_the_game_and_finds_nothing()
    {
        string folder = Dir("roms");
        File.WriteAllText(Path.Combine(folder, "Other Game.NES"), "not this one");
        File.WriteAllText(Path.Combine(folder, "readme.txt"), "ignored");
        var result = RomSearch.Find([folder, Path.Combine(_root, "missing")]);
        Assert.Null(result.Found);
        Assert.Equal(["Other Game.NES"], result.Rejected.Select(Path.GetFileName));
    }

    [SkippableFact]
    public void The_search_finds_the_game_with_or_without_its_header()
    {
        byte[] file = File.ReadAllBytes(Fixtures.Require(Fixtures.RomPath));
        string a = Dir("a"), b = Dir("b");
        File.WriteAllText(Path.Combine(a, "aaa.nes"), "not this one");
        File.WriteAllBytes(Path.Combine(b, "yo noid.nes"), file[NesRom.HeaderSize..]);
        var result = RomSearch.Find([a, b]);
        Assert.Equal(Path.Combine(b, "yo noid.nes"), result.Found);
        Assert.Single(result.Rejected);
    }

    private static FirstRunSetup Setup(Func<SetupSearchResult> search, Action<string, Action<string>> build) =>
        new("", ["C:\\games"], _ => search(), build, run: action =>
        {
            try { action(); return Task.CompletedTask; }
            catch (Exception e) { return Task.FromException(e); }
        });

    [Fact]
    public void Without_a_ROM_it_waits_and_lists_the_folders()
    {
        var setup = Setup(() => new(null, ["x.nes"]), (_, _) => throw new InvalidOperationException("not called"));
        setup.CheckAgain(0);
        Assert.Equal(FirstRunSetup.Phase.NeedRom, setup.State);
        var rows = setup.Rows(0, pad: true);
        Assert.Contains(rows, r => r.Kind == SetupRowKind.Folder && r.Text.Contains("C:\\games"));
        Assert.Contains(rows, r => r.Text.Contains("x.nes"));
        Assert.Contains(rows, r => r.Text.Contains("A: CHECK AGAIN"));
    }

    [Fact]
    public void A_found_ROM_is_built_shown_and_then_the_game_starts()
    {
        var setup = Setup(() => new("C:\\games\\noid.nes", []), (_, log) => log("Pack ready"));
        setup.CheckAgain(0);
        setup.Poll(1);
        Assert.Equal(FirstRunSetup.Phase.Ready, setup.State);
        Assert.Contains(setup.Rows(1, pad: false), r => r.Text == "Pack ready");
        Assert.False(setup.Finished(1 + FirstRunSetup.ReadySeconds / 2));
        Assert.True(setup.Finished(1 + FirstRunSetup.ReadySeconds));
    }

    [Fact]
    public void A_failed_build_shows_why_and_can_be_tried_again()
    {
        int tries = 0;
        var setup = Setup(() => new("C:\\games\\noid.nes", []), (_, _) => { if (++tries == 1) throw new IOException("disk full"); });
        setup.CheckAgain(0);
        setup.Poll(1);
        Assert.Equal(FirstRunSetup.Phase.Failed, setup.State);
        Assert.Contains(setup.Rows(1, pad: false), r => r.Text.Contains("disk full"));
        setup.CheckAgain(2);
        setup.Poll(3);
        Assert.Equal(FirstRunSetup.Phase.Ready, setup.State);
    }

    [Fact]
    public void Long_lines_wrap_at_spaces_and_inside_long_paths()
    {
        var lines = FirstRunSetup.Wrap("  " + new string('a', 30) + " " + new string('b', 70), 40).ToList();
        Assert.All(lines, l => Assert.True(l.Length <= 40 && l.StartsWith("  ", StringComparison.Ordinal)));
        Assert.Equal(100, string.Concat(lines.Select(l => l.Trim())).Length);
    }
}

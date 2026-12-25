using YoNoid.Core.Content;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.State;
using YoNoid.Core.Tests.Content;

namespace YoNoid.Core.Tests.State;

/// <summary>Save files that are damaged or not what they say, on made-up content (no ROM needed).</summary>
public class SyntheticSaveTests
{
    private static readonly GameContent Content = SyntheticContent.Create();
    private static readonly ClassicData Classic = SyntheticContent.Classic();

    private static (GameRun Run, InputLog Log) Played(int level = 3, int frames = 400)
    {
        var run = new GameRun(Content, Classic, level);
        var log = new InputLog();
        for (int f = 0; f < frames; f++)
        {
            var held = run.Logic.Level.IsPlaying ? Buttons.Right : f % 30 < 3 ? Buttons.Start : Buttons.None;
            log.Add(held);
            run.Step(held);
        }
        return (run, log);
    }

    private static byte[] Saved(GameRun run, InputLog log)
    {
        var stream = new MemoryStream();
        SaveFile.Write(stream, run, log, "x");
        return stream.ToArray();
    }

    private static SaveLoad Load(byte[] bytes) => SaveFile.Load(new MemoryStream(bytes), Content, Classic, "x");

    [Fact]
    public void A_save_loads_and_plays_on_like_the_game_it_was_made_from()
    {
        var (run, log) = Played();
        var load = Load(Saved(run, log));
        Assert.Null(load.Refused);
        Assert.False(load.Replayed);
        for (int f = 0; f < 200; f++)
        {
            run.Step(Buttons.Right);
            load.Run!.Step(Buttons.Right);
            Assert.Equal(run.Ppu.Oam, load.Run.Ppu.Oam);
            Assert.Equal(run.Ppu.Nametables, load.Run.Ppu.Nametables);
        }
    }

    [Fact]
    public void A_save_with_any_byte_changed_or_missing_is_refused()
    {
        var (run, log) = Played();
        var good = Saved(run, log);
        for (int i = 0; i < good.Length; i += 97)
        {
            var bad = (byte[])good.Clone();
            bad[i] ^= 0x10;
            Assert.Null(Load(bad).Run);
            Assert.Null(Load(good[..i]).Run);
        }
        Assert.Null(Load(good[..^1]).Run);
    }

    /// <summary>Only the game's own methods and types belong in a state.</summary>
    [Fact]
    public void A_state_with_a_delegate_or_object_from_elsewhere_is_not_read()
    {
        var (run, log) = Played();
        Assert.False(Load(Saved(run, log)).Replayed);
        run.Logic.Objects!.QueueSpritePalette = Elsewhere;
        _calls = 0;
        var load = Load(Saved(run, log));
        Assert.True(load.Replayed);   // the state was refused, the input log is as good as ever
        load.Run!.Logic.Objects!.QueueSpritePalette!();
        Assert.Equal(0, _calls);
    }

    private static int _calls;
    private static void Elsewhere() => _calls++;

    /// <summary>A file from before the check at the end (version 4), its start level damaged: refused, although the replay of its input log breaks.</summary>
    [Fact]
    public void An_older_damaged_save_never_throws()
    {
        var (run, log) = Played();
        var bytes = Saved(run, log);
        var reader = new BinaryReader(new MemoryStream(bytes));
        reader.ReadString();
        int versionAt = (int)reader.BaseStream.Position;
        reader.ReadInt32();
        int fingerprintAt = (int)reader.BaseStream.Position;
        reader.ReadString();
        reader.ReadString();
        int levelAt = (int)reader.BaseStream.Position;
        bytes[versionAt] = 4;
        Assert.NotNull(Load(bytes).Run);
        bytes[fingerprintAt + 1] ^= 1;   // another build's: replayed
        Assert.True(Load(bytes).Replayed);
        bytes[levelAt] = 200;
        Assert.Equal("damaged", Load(bytes).Refused);
    }
}

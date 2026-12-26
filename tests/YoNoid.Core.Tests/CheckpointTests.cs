using System.Reflection;
using Xunit.Abstractions;
using YoNoid.Core.Content;
using YoNoid.Core.Game;
using YoNoid.Core.Objects;
using YoNoid.Core.Player;
using YoNoid.Core.State;
using YoNoid.Core.Tests.Content;
using YoNoid.Core.Tests.State;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>
/// N13 step 6 (decision 0012): the checkpoints rule, as snapshots (user's choice 2026-11-22, after rebuilding the level at
/// a point kept missing things). The first safe moment after the camera passes a restart point the run is copied; a
/// lost life with lives left goes back to that copy once the fade is over, with the lives and score of then, the level's
/// full time and a 2 s blink. Without the rule nothing changes (the replays pin that).
/// </summary>
[Trait("Category", "Rom")]
public class CheckpointTests(ITestOutputHelper output)
{
    private static NesRom Rom() => NesRom.Load(Fixtures.Require(Fixtures.RomPath));
    private static readonly GameRules WithCheckpoints = new(false, Checkpoints: true);

    /// <summary>The test content with its own restart points (a shallow copy; the shared content stays as it is).</summary>
    private static GameContent WithPoints(GameContent content, params CheckpointDef[] points)
    {
        var copy = (GameContent)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(content, null)!;
        typeof(GameContent).GetProperty(nameof(GameContent.Checkpoints))!.SetValue(copy, points.ToList());
        return copy;
    }

    /// <summary>Level 1 with a point at camera 256, walked (right, jumping) until the snapshot is taken.</summary>
    private static GameRun WalkedPastAPoint(NesRom rom, GameRules rules, out int frame)
    {
        var content = WithPoints(TestContent.For(rom), new CheckpointDef(1, 0, 256, 0));
        var run = new GameRun(content, TestContent.ClassicFor(rom), 1, rules: rules);
        int f = 0;
        for (; f < 4000 && run.Checkpoint == null && run.Frozen == null; f++)
            run.Step(run.Logic.Level.IsPlaying && run.Logic.Level.CameraX >= 300 ? Buttons.None : StateCopyTests.Walk(run, f));
        frame = f;
        return run;
    }

    /// <summary>Loses a life now (as off the bottom of the screen) and steps until the level plays again; returns the steps a return to the checkpoint spent fading in.</summary>
    private static int LoseLife(GameRun run)
    {
        int returns = run.CheckpointReturns, fading = 0;
        bool map = false;
        run.Logic.Level.Mode = GameMode.FellOff;
        run.Logic.Level.SubMode = 1;
        for (int f = 0; f < 2000 && !(run.Logic.Level.IsPlaying && f > 10); f++)
        {
            run.Step(f % 30 < 3 ? Buttons.Start : Buttons.None);
            if (run.Logic.Level.Mode == GameMode.Level && run.Logic.Level.SubMode == 1) map = true;   // the "get ready" map
            if (run.CheckpointReturns > returns && run.Logic.Level.Mode == GameMode.Level && run.Logic.Level.SubMode == 4) fading++;
        }
        Assert.True(run.Logic.Level.IsPlaying, "the level never played again");
        Assert.True(map, "no get-ready map after the lost life");
        return fading;
    }

    private static string Objects(GameRun run) => string.Join("; ", Enumerable.Range(1, ObjectTable.Slots - 1)
        .Select(s => run.Logic.Player.Objects[s]).Where(o => o.InUse).Select(o => $"{o.Entry:X2}/{o.Kind:X2} {o.LevelX},{o.LevelY}"));

    [SkippableFact]
    public void A_snapshot_is_taken_once_the_point_is_passed_safely()
    {
        var run = WalkedPastAPoint(Rom(), WithCheckpoints, out int frame);
        Assert.NotNull(run.Checkpoint);
        var snap = run.Checkpoint!.Run;
        output.WriteLine($"snapshot at step {frame}: camera {snap.Logic.Level.CameraX}, Noid {snap.Logic.Player.ScreenX},{snap.Logic.Player.ScreenY}");
        Assert.Equal(0, run.Checkpoint.Point);
        Assert.True(snap.Logic.Level.CameraX >= 256);
        Assert.False(snap.Logic.Player.IsInAir);
        Assert.Equal(0, snap.Logic.Player.BlinkTimer);
        Assert.Null(snap.Checkpoint);   // a snapshot never holds the one before it
        Assert.NotSame(run.Logic, snap.Logic);
    }

    /// <summary>N18 (decision 0014): infinite lives go back to the snapshot every time, and the counter stays.</summary>
    [SkippableFact]
    public void Infinite_lives_always_go_back_to_the_snapshot()
    {
        var run = WalkedPastAPoint(Rom(), WithCheckpoints with { Lives = LivesRule.Infinite }, out _);
        int lives = run.Logic.Objects!.World.Lives;
        for (int i = 1; i <= 5; i++)
        {
            LoseLife(run);
            Assert.Equal(i, run.CheckpointReturns);
            Assert.Equal(lives, run.Logic.Objects!.World.Lives);
        }
    }

    [SkippableFact]
    public void A_lost_life_goes_back_to_the_snapshot_with_the_lives_and_score_of_now_and_full_time()
    {
        var rom = Rom();
        var run = WalkedPastAPoint(rom, WithCheckpoints, out _);
        var snap = run.Checkpoint!.Run;
        // As it was at the snapshot (the run now is one step on): camera, Noid, objects, magic.
        int camera = snap.Logic.Level.CameraX;
        var (x, y) = (snap.Logic.Player.ScreenX, snap.Logic.Player.ScreenY);
        string objects = Objects(snap);
        var magic = snap.Logic.Objects!.World.Magic;
        int lives = run.Logic.Objects!.World.Lives;
        // Play on a little; the score now is what counts after the return.
        for (int f = 0; f < 120; f++) run.Step(StateCopyTests.Walk(run, f));
        int score = run.Logic.Objects.World.Score;

        int fading = LoseLife(run);
        Assert.InRange(fading, 20, 30);   // the level start's fade-in (4 steps of 6 frames), after the get-ready map
        var world = run.Logic.Objects!.World;
        Assert.Equal(1, run.CheckpointReturns);
        Assert.Equal(camera, run.Logic.Level.CameraX);
        Assert.Equal((x, y), (run.Logic.Player.ScreenX, run.Logic.Player.ScreenY));
        Assert.Equal(objects, Objects(run));
        Assert.Equal(magic, world.Magic);
        Assert.Equal(lives - 1, world.Lives);
        Assert.Equal(score, world.Score);
        byte time = run.Content.Game.Timers[0];
        Assert.Equal((time >> 4) * 100 + (time & 0x0F) * 10, world.Timer);
        Assert.Equal(GameFlow.RestartBlink, run.Logic.Player.BlinkTimer);
        Assert.Same(run.Checkpoint!.Run, snap);   // kept for the next life

        // The blink ends after 2 s (it counts down like a hit's), Noid keeps his colours, and the game plays on.
        for (int f = 0; f < 130; f++) run.Step(Buttons.None);
        Assert.Equal(0, run.Logic.Player.BlinkTimer);
        Assert.False(run.Logic.Level.Palette[0x12] == 0x27 && run.Logic.Level.Palette[0x13] == 0x06, "Noid shows the hurt colours");
        for (int f = 0; f < 600 && run.Frozen == null; f++) run.Step(StateCopyTests.Walk(run, f));
        Assert.Null(run.Frozen);

        // A second lost life goes back to the same snapshot.
        LoseLife(run);
        Assert.Equal(2, run.CheckpointReturns);
        Assert.Equal(camera, run.Logic.Level.CameraX);
        Assert.Equal(lives - 2, run.Logic.Objects!.World.Lives);
    }

    /// <summary>
    /// v1.2.1: a life lost after the point was passed but before a safe moment came: the level starts again from its
    /// beginning, and the point counts again only when it is passed again (its snapshot was taken at the level's start).
    /// </summary>
    [SkippableFact]
    public void A_life_lost_before_the_snapshot_leaves_the_point_to_be_passed_again()
    {
        var rom = Rom();
        var content = WithPoints(TestContent.For(rom), new CheckpointDef(1, 0, 256, 0));
        var run = new GameRun(content, TestContent.ClassicFor(rom), 1, rules: WithCheckpoints);
        for (int f = 0; f < 4000 && run.Flow.Flow.RestartPoint < 0; f++)
        {
            if (run.Logic.Level.IsPlaying) run.Logic.Player.BlinkTimer = 60;   // blinking: no moment is safe
            run.Step(StateCopyTests.Walk(run, f));
        }
        Assert.Equal(0, run.Flow.Flow.RestartPoint);
        Assert.Null(run.Checkpoint);

        LoseLife(run);
        Assert.Equal(0, run.CheckpointReturns);
        for (int f = 0; f < 120; f++) run.Step(Buttons.None);   // standing at the level's start, safe
        Assert.Equal(0, run.Logic.Level.CameraX);
        Assert.Null(run.Checkpoint);
        Assert.Equal(-1, run.Flow.Flow.RestartPoint);

        for (int f = 0; f < 4000 && run.Checkpoint == null && run.Frozen == null; f++)
            run.Step(run.Logic.Level.IsPlaying && run.Logic.Level.CameraX >= 300 ? Buttons.None : StateCopyTests.Walk(run, f));
        Assert.NotNull(run.Checkpoint);
        Assert.True(run.Checkpoint!.Run.Logic.Level.CameraX >= 256);
        LoseLife(run);
        Assert.Equal(1, run.CheckpointReturns);
        Assert.True(run.Logic.Level.CameraX >= 256);
    }

    [SkippableFact]
    public void The_last_life_lost_is_a_game_over_and_drops_the_snapshot()
    {
        var run = WalkedPastAPoint(Rom(), WithCheckpoints, out _);
        var s = run.Logic.Objects!.World.StatusTiles;
        (s[StatusBar.LivesOnes - 1], s[StatusBar.LivesOnes], s[StatusBar.LivesOnesBottom - 1], s[StatusBar.LivesOnesBottom]) = (0x30, 0x30, 0x40, 0x40);
        run.Logic.Level.Mode = GameMode.FellOff;
        run.Logic.Level.SubMode = 1;
        for (int f = 0; f < 600 && run.Logic.Level.Mode != GameMode.GameOver; f++) run.Step(Buttons.None);
        Assert.Equal(GameMode.GameOver, run.Logic.Level.Mode);
        Assert.Equal(0, run.CheckpointReturns);
        for (int f = 0; f < 30; f++) run.Step(Buttons.None);
        Assert.Null(run.Checkpoint);
    }

    [SkippableFact]
    public void Without_the_rule_there_is_no_snapshot_and_the_level_starts_again_from_its_beginning()
    {
        var run = WalkedPastAPoint(Rom(), GameRules.Original, out _);
        Assert.Null(run.Checkpoint);
        LoseLife(run);
        Assert.Equal(0, run.CheckpointReturns);
        Assert.Equal(-1, run.Flow.Flow.RestartPoint);
        Assert.Equal(0, run.Logic.Level.CameraX);
    }

    /// <summary>Rewind's copies share the snapshot (it never changes); a save file writes it and reads it back.</summary>
    [SkippableFact]
    public void Copies_share_the_snapshot_and_save_files_keep_it()
    {
        var run = WalkedPastAPoint(Rom(), WithCheckpoints, out _);
        var copy = new StateCopy(run.Content, run.Classic).Copy(run);
        Assert.Same(run.Checkpoint, copy.Checkpoint);

        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) StateSerializer.Write(run, w);
        stream.Position = 0;
        using var r = new BinaryReader(stream);
        var loaded = StateSerializer.Read(r, run.Content, run.Classic, null);
        Assert.NotNull(loaded.Checkpoint);
        Assert.Equal(run.Checkpoint!.Point, loaded.Checkpoint!.Point);
        Assert.Equal(run.Checkpoint.Run.Logic.Level.CameraX, loaded.Checkpoint.Run.Logic.Level.CameraX);
        Assert.Equal(Objects(run.Checkpoint.Run), Objects(loaded.Checkpoint.Run));
    }

    /// <summary>User play 2026-11-22: in level 13 the camera follows a fall back down; a point counts as soon as the camera reaches it.</summary>
    [SkippableFact]
    public void A_point_passed_in_level_13_is_kept_after_falling_back_below_it()
    {
        var rom = Rom();
        var points = TestContent.For(rom).Checkpoints;
        int first = points.ToList().FindIndex(p => p.Level == 13);
        var run = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), 13, rules: WithCheckpoints);
        for (int f = 0; f < 3000 && !(run.Logic.Level.IsPlaying && f > 200); f++) run.Step(StateCopyTests.Walk(run, f));
        var level = run.Logic.Level;
        Assert.Equal(-1, run.Flow.Flow.RestartPoint);
        int y = points[first].Camera - 20;
        (level.PageY, level.FineY) = ((byte)(y / 240), (byte)(y % 240));
        run.Step(Buttons.None);
        Assert.Equal(first, run.Flow.Flow.RestartPoint);
        y = points[first].Camera + 300;
        (level.PageY, level.FineY) = ((byte)(y / 240), (byte)(y % 240));
        run.Step(Buttons.None);
        Assert.Equal(first, run.Flow.Flow.RestartPoint);
    }
    /// <summary>
    /// N16 step 5 (user play 2026-12-01): a restart starts at rest, whatever Noid was doing when the snapshot was taken
    /// (here walking right), and he can then stand still for 4 s without losing a life.
    /// </summary>
    [SkippableFact]
    public void A_restart_starts_at_rest_and_can_stand_still()
    {
        var run = WalkedPastAPoint(Rom(), WithCheckpoints, out _);
        var snap = run.Checkpoint!.Run.Logic.Player;
        output.WriteLine($"snapshot: speed {snap.Speed}, step {snap.StepX}, vertical {snap.VerticalSpeed}, air {snap.AirCounter}");
        int lives = run.Logic.Objects!.World.Lives;
        LoseLife(run);
        var p = run.Logic.Player;
        Assert.Equal((0, 0, 0, 0), (p.Speed, p.StepX, p.Jumping, p.VerticalSpeed));
        Assert.False(p.IsInAir);
        for (int f = 0; f < 240; f++) run.Step(Buttons.None);
        Assert.True(run.Logic.Level.IsPlaying);
        Assert.Equal(lives - 1, run.Logic.Objects!.World.Lives);   // only the life lost on purpose
    }

    /// <summary>
    /// N16 step 5 (user play 2026-12-01: a restart in level 2 stood on a block that gave way): walking through level 2
    /// with restart points every 96 px and stops now and then, no snapshot is taken on a cracked or sinking block, on a
    /// platform or in a rising jump; and the last one can be stood on for 4 s.
    /// </summary>
    [SkippableFact]
    public void Level_2_snapshots_are_never_on_sinking_blocks_or_platforms()
    {
        var rom = Rom();
        var points = Enumerable.Range(0, 34).Select(i => new CheckpointDef(2, 0, 200 + 96 * i, 0)).ToArray();
        var run = new GameRun(WithPoints(TestContent.For(rom), points), TestContent.ClassicFor(rom), 2, rules: WithCheckpoints);
        var seen = new List<CheckpointSnapshot>();
        for (int f = 0; f < 9000 && run.Frozen == null && run.Logic.Level.Level <= 2; f++)
        {
            // Walk and jump on, with a stop of 30 steps every 150 (standing on what is underfoot).
            run.Step(run.Logic.Level.IsPlaying && f % 150 >= 120 ? Buttons.None : StateCopyTests.Walk(run, f));
            if (run.Checkpoint is not { } c || seen.Contains(c)) continue;
            seen.Add(c);
            var logic = c.Run.Logic;
            byte left = logic.Probes.Results[1], right = logic.Probes.Results[2];
            output.WriteLine($"snapshot {c.Point}: camera {logic.Level.CameraX}, feet {left:X2} {right:X2}, riding {logic.Player.RiddenSlot}");
            Assert.False(left is >= 0xAC and < 0xB4 || right is >= 0xAC and < 0xB4, $"snapshot {c.Point} on a cracked or sinking block");
            Assert.Equal(0, logic.Player.RiddenSlot);
            Assert.Equal(0, logic.Player.Jumping);
        }
        Assert.True(seen.Count >= 2, $"only {seen.Count} snapshots");

        // The check itself, on a moment of this walk where Noid stands safely: the same moment on a cracked or sinking
        // block, riding an object, or in a rising jump is refused; other tiles are fine.
        var last = seen[^1].Run.Logic;
        Assert.True(GameRun.SafeForCheckpoint(last));
        var feet = last.Probes.Results;
        byte keep = feet[1];
        foreach (byte tile in new byte[] { 0xAC, 0xAF, 0xB0, 0xB3 })
        {
            feet[1] = tile;
            Assert.False(GameRun.SafeForCheckpoint(last), $"tile {tile:X2}");
        }
        feet[1] = 0xB4;
        Assert.True(GameRun.SafeForCheckpoint(last));
        feet[1] = keep;
        last.Player.RiddenSlot = 5;
        Assert.False(GameRun.SafeForCheckpoint(last));
        last.Player.RiddenSlot = 0;
        last.Player.Jumping = 1;
        Assert.False(GameRun.SafeForCheckpoint(last));
        last.Player.Jumping = 0;
    }
}

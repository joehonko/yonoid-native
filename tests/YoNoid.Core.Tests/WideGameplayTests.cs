using Xunit.Abstractions;
using YoNoid.Core.Game;
using YoNoid.Core.Objects;
using YoNoid.Core.Tests.Content;
using YoNoid.Core.Tests.State;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

/// <summary>
/// N11 (decision 0010): wide gameplay. A walk of each level with the original's rules and the same walk with wide
/// gameplay: while the two walks still agree on the player and the camera, every object the original creates beside the
/// screen is created in the wide game too, at the same level position and no later. Waiting objects stay inside the
/// wide removal range, and the game never freezes.
/// </summary>
[Trait("Category", "Rom")]
public class WideGameplayTests(ITestOutputHelper output)
{
    private const int Frames = 2400;

    private sealed record Spawn(int Frame, int Index, int LevelX, int LevelY, int Slot, byte Kind = 0);

    private static List<Spawn> Record(GameRun run, Func<int> frame)
    {
        var spawns = new List<Spawn>();
        var o = run.Logic.Player.Objects;
        run.Logic.Objects!.Spawned += (slot, index) => spawns.Add(new Spawn(frame(), index, o[slot].LevelX, o[slot].LevelY, slot));
        return spawns;
    }

    /// <summary>
    /// The objects' origin is re-aligned with the camera at the end of a step, keeping the screen bytes (a level's set-up
    /// moves the camera without the origin): a spawn of this step has its level position only after that.
    /// </summary>
    private static void Align(List<Spawn> spawns, GameRun run, int frame)
    {
        var (dx, dy) = run.Logic.Player.Objects.LastAlignment;
        for (int i = spawns.Count - 1; i >= 0 && spawns[i].Frame == frame; i--)
            spawns[i] = spawns[i] with { LevelX = spawns[i].LevelX + dx, LevelY = spawns[i].LevelY + dy, Kind = run.Logic.Player.Objects[spawns[i].Slot].Kind };
    }

    [SkippableTheory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    [InlineData(8)] [InlineData(9)] [InlineData(10)] [InlineData(11)] [InlineData(12)] [InlineData(13)] [InlineData(14)]
    public void Wide_gameplay_finds_the_original_objects_earlier_at_the_same_place(int level)
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var original = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), level);
        var wide = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), level, rules: new GameRules(WideGameplay: true));
        int f = 0;
        var originalSpawns = Record(original, () => f);
        var wideSpawns = Record(wide, () => f);
        int agreeUntil = -1;
        var objects = wide.Logic.Player.Objects;
        var slots = new List<string>();   // the wide game's enemy slots (list entries) after each step, for messages
        int beyond = 0, facing = 0;
        for (; f < Frames; f++)
        {
            var held = StateCopyTests.Walk(wide, f);
            wide.Step(held);
            Align(wideSpawns, wide, f);
            if (agreeUntil < 0)
            {
                original.Step(StateCopyTests.Walk(original, f));
                Align(originalSpawns, original, f);
                if (original.Logic.Player.LevelX != wide.Logic.Player.LevelX || original.Logic.Level.CameraX != wide.Logic.Level.CameraX
                    || original.Logic.Level.Mode != wide.Logic.Level.Mode)
                    agreeUntil = f;
            }
            slots.Add(string.Join(" ", Enumerable.Range(ObjectSystem.FirstEnemySlot, 16 - ObjectSystem.FirstEnemySlot)
                .Select(s => objects[s].IsEmpty ? "--" : $"{objects[s].Entry:X2}")));
            // (an object can be created beyond the removal range, e.g. dropped by one near it, as in the original; it goes
            // at its next shift outward and probes nothing outside the ring meanwhile)
            // True-position facing: an object that faces the player (attribute bit 4) beside the screen looks inwards.
            if (wide.Logic.Level.IsPlaying)
                for (int s = ObjectSystem.FirstEnemySlot; s < 16; s++)
                    if ((objects[s].Attributes & 0x10) != 0 && objects[s].Script is not (0 or 0xFF) && (objects[s].WaitsRight || objects[s].WaitsLeft))
                    {
                        facing++;
                        Assert.True(((objects[s].Frame & 2) == 0) == objects[s].WaitsRight, $"frame {f}: slot {s} beside the screen faces outwards");
                    }
            for (int s = ObjectSystem.FirstEnemySlot; s < 16; s++)
                if ((objects[s].WaitsRight && objects[s].X >= ObjectSystem.WideWaitingRange) || (objects[s].WaitsLeft && objects[s].X < 0x100 - ObjectSystem.WideWaitingRange))
                    beyond++;
        }
        if (agreeUntil < 0) agreeUntil = Frames;
        Assert.Null(wide.Frozen);

        var missing = new List<string>();
        int earlier = 0;
        foreach (var s in originalSpawns.Where(s => s.Frame < agreeUntil))
        {
            var match = wideSpawns.FirstOrDefault(w => w.Index == s.Index && w.LevelX == s.LevelX && w.LevelY == s.LevelY && w.Frame <= s.Frame);
            if (match == null)
            {
                var near = wideSpawns.Where(w => w.Index == s.Index).Select(w => $"frame {w.Frame} at ({w.LevelX}, {w.LevelY})");
                missing.Add($"index {s.Index} at frame {s.Frame} ({s.LevelX}, {s.LevelY}); wide: {string.Join(", ", near.DefaultIfEmpty("none"))}; " +
                            $"wide slots then: {slots[s.Frame]}");
            }
            else if (match.Frame < s.Frame) earlier++;
        }
        output.WriteLine($"level {level}: walks agree for {agreeUntil} frames; original {originalSpawns.Count(s => s.Frame < agreeUntil)} spawns in that time, " +
                         $"{earlier} of them earlier in the wide game; wide {wideSpawns.Count} spawns in {Frames} frames, " +
                         $"{beyond} object-frames waiting past {ObjectSystem.WideWaitingRange} px, {facing} facing the player from beside the screen");
        foreach (var m in missing) output.WriteLine("  missing: " + m);
        Assert.Empty(missing);

        // N16 step 6: moving platforms (harmless kinds that can be stood on) keep the original's spawn edge, so they
        // appear at the original's step, not earlier (level 2's icicles: user play 2026-11-22).
        var kinds = wide.Content.Kinds;
        bool Platform(Spawn s) => kinds[s.Kind].Toughness == 0 && (kinds[s.Kind].Rules & YoNoid.Core.Content.KindRules.NotStandable) == 0;
        // The platform spawns of the two games, in the time they agree, are the same: same step, column and place.
        string Key(Spawn s) => $"{s.Frame}/{s.Index}/{s.LevelX},{s.LevelY}";
        var wideSet = wideSpawns.Where(w => w.Frame < agreeUntil && Platform(w)).Select(Key).ToHashSet();
        var originalSet = originalSpawns.Where(s => s.Frame < agreeUntil && Platform(s)).Select(Key).ToHashSet();
        var early = wideSpawns.Where(w => w.Frame < agreeUntil && Platform(w) && !originalSet.Contains(Key(w)))
            .Concat(originalSpawns.Where(s => s.Frame < agreeUntil && Platform(s) && !wideSet.Contains(Key(s))))
            .Select(w => $"index {w.Index} kind {w.Kind:X2} at frame {w.Frame} ({w.LevelX}, {w.LevelY}); original: " + string.Join(", ", originalSpawns.Where(s => s.Index == w.Index).Select(s => $"frame {s.Frame} ({s.LevelX}, {s.LevelY})").DefaultIfEmpty("none"))).ToList();
        output.WriteLine($"  platforms: {wideSpawns.Count(w => w.Frame < agreeUntil && Platform(w))} spawned, {early.Count} not at the original's step");
        foreach (var e in early) output.WriteLine("  platform not in step: " + e);
        Assert.Empty(early);
    }

    /// <summary>
    /// User play-through 2026-10-31: level 9's last part (after the vertical climb) had no objects with wide gameplay, not
    /// even the warp item: its edge counters start at column 64 while its pages start at 0, and a bound by page number
    /// refused every column. The capture is replayed to that area change; from there a copy with the original's rules and
    /// one with wide gameplay go on with the capture's buttons, and the wide one must create every object the original does.
    /// </summary>
    [SkippableFact]
    public void Level_9_last_part_spawns_with_wide_gameplay()
    {
        Skip.If(Replay.Capture.Find("Mesen/captures/level9.csv") == null, "capture is missing (git-ignored local file)");
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var content = TestContent.For(rom);
        GameFlow? original = null, wide = null;
        var buttons = new List<(Player.Buttons Held, Player.Buttons Pressed)>();
        bool wasVertical = false;
        Replay.FlowReplay.Run(output, "Mesen/captures/level9.csv", fromMapScreen: true, onFrame: r =>
        {
            var level = r.Flow.Logic.Level;
            bool vertical = (level.CameraMode & Player.CameraModes.Vertical) != 0;
            if (original == null && wasVertical && !vertical && level.Level == 9 && level.IsPlaying)
            {
                var copier = new Core.State.StateCopy(content, TestContent.ClassicFor(rom));
                original = copier.Copy(r.Flow);
                wide = copier.Copy(r.Flow);
                wide.Logic.Objects!.Rules = new GameRules(WideGameplay: true);
                wide.Logic.Objects.CatchUpWideEdges();   // (as the area change does under wide gameplay)
            }
            else if (original != null) buttons.Add(((Player.Buttons)r.After.Ram(0x67), (Player.Buttons)r.After.Ram(0x65)));
            wasVertical = vertical;
        });
        Assert.NotNull(original);

        int f = 0;
        var originalSpawns = new List<(int Frame, int Index, int X)>();
        var wideSpawns = new List<(int Frame, int Index, int X)>();
        original!.Logic.Objects!.Spawned += (s, i) => originalSpawns.Add((f, i, original.Logic.Level.CameraX + original.Logic.Player.Objects[s].ScreenX));
        wide!.Logic.Objects!.Spawned += (s, i) => wideSpawns.Add((f, i, wide.Logic.Level.CameraX + wide.Logic.Player.Objects[s].ScreenX));
        static void Step(GameFlow g, (Player.Buttons Held, Player.Buttons Pressed) b)
        {
            g.Logic.Video.Apply(g.Ppu);
            g.Logic.Probes.ReadBack(g.Ppu);
            g.Step(b.Held, b.Pressed);
        }
        for (; f < buttons.Count; f++)
        {
            Step(original, buttons[f]);
            Step(wide, buttons[f]);
            if (original.Logic.Player.LevelX != wide.Logic.Player.LevelX || original.Logic.Level.CameraX != wide.Logic.Level.CameraX
                || original.Flow.BusyFrames > 0 || !original.Logic.Level.IsPlaying) break;
        }
        output.WriteLine($"level 9 last part: {f} frames alike; original {originalSpawns.Count} spawns, wide {wideSpawns.Count} " +
                         $"(columns {string.Join(",", wideSpawns.Select(s => s.Index))})");
        Assert.True(originalSpawns.Count > 0, "the original created nothing in the last part");
        var missing = originalSpawns.Where(s => !wideSpawns.Any(w => w.Index == s.Index && w.Frame <= s.Frame))
            .Select(s => $"column {s.Index} at frame {s.Frame} (x {s.X}); wide: {string.Join(", ", wideSpawns.Where(w => w.Index == s.Index).Select(w => $"frame {w.Frame} x {w.X}").DefaultIfEmpty("none"))}").ToList();
        foreach (var m in missing) output.WriteLine("  missing: " + m);
        Assert.Empty(missing);
    }
}

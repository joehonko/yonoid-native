using YoNoid.Core.Tests.Content;
using Xunit.Abstractions;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;
using YoNoid.Core.Tests.Classic;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>One replayed frame, handed to a <see cref="FlowReplay"/> callback right after our step matched the original's.</summary>
public sealed record ReplayFrame(GameFlow Flow, CaptureFrame Before, CaptureFrame After)
{
    /// <summary>Our step started a screen set-up: the picture stays off until it is done.</summary>
    public bool Busy => Flow.Flow.BusyFrames > 0;
}

/// <summary>
/// Drives the whole game from the recorded buttons of a full-RAM capture and compares it with the original on every
/// frame (the machinery of <see cref="FlowReplayTests"/>). Other tests hook in with a callback per matched frame.
/// </summary>
public static class FlowReplay
{
    /// <summary>
    /// Replays every stretch of a capture: from its first start frame up to the first mode or code that is not ported
    /// (the title, the contest, ...), then again from the next start frame after that, and so on. A capture may hold
    /// several games in a row. Any difference from the original fails the test. <paramref name="onFrame"/> runs after
    /// every frame that matched; returns the number of such frames.
    /// </summary>
    public static int Run(ITestOutputHelper output, string file, bool fromMapScreen, int minFrames = 0, bool sound = false, Action<ReplayFrame>? onFrame = null)
    {
        var capture = Capture.Require(file);
        string romPath = Fixtures.Require(Fixtures.RomPath);
        var rom = NesRom.Load(romPath);
        // Full-state rows (script start, save-state loads) can start a stretch anywhere the original is not busy on the
        // next frame (a state saved while the game waits for the next frame still shows its busy flag $0064 set).
        bool Starts(int i)
        {
            var f = capture.Frames[i];
            if (f.FullVideo != null) return i + 1 < capture.Frames.Count && capture.Frames[i + 1].Ram(0x64) == 0;
            return fromMapScreen
                ? f.Ram(0x70) == 2 && f.Ram(0x71) == 0 && f.Ram(0x64) == 0
                : f.Ram(0x70) == 2 && f.Ram(0x71) == 7 && f.Ram(0x64) == 0;
        }
        int total = 0, stretches = 0, n = 0;
        while (true)
        {
            while (n < capture.Frames.Count && !Starts(n)) n++;
            if (n >= capture.Frames.Count) break;
            var (end, compared, failure) = ReplayStretch(output, capture, rom, n, fromMapScreen, sound, onFrame);
            Assert.True(failure == null, $"{file}: {failure}");
            total += compared;
            stretches++;
            n = Math.Max(end, n + 1);
        }
        output.WriteLine($"{file}: {total} frames compared in {stretches} stretches");
        Assert.True(total > (minFrames != 0 ? minFrames - 1 : fromMapScreen ? 300 : 1000));
        return total;
    }

    /// <summary>One stretch from <paramref name="start"/>: returns where it ended, the frames compared, and a difference if one was found.</summary>
    private static (int End, int Compared, string? Failure) ReplayStretch(ITestOutputHelper output, Capture capture, NesRom rom, int start, bool fromMapScreen, bool sound, Action<ReplayFrame>? onFrame)
    {
        var cells = ClassicState.ObjectColumns(0).Concat(PlayerReplayTests.Compared.Select(ClassicState.Get))
            .Where(c => !c.Name.StartsWith("Yoyo")).Distinct()
            .Concat(ClassicState.World).Concat(ClassicState.ScrollBuffers).Concat(ClassicState.Flow).Concat(ClassicState.Palette).ToList();
        var viewBuilder = new View.FrameViewBuilder();
        var first = capture.Frames[start];
        int originalStart = start;
        byte[]? video = first.FullVideo;
        var skippedWrites = new List<(int Address, int Value)>();
        while (video != null && start + 1 < capture.Frames.Count && capture.Frames[start + 1].Ram(0x6F) == first.Ram(0x6F))
        {
            // Some loads are followed by a frame that runs no game logic (the frame
            // counter stays). Start from that frame, with its video memory writes added to the saved state.
            // (one frame after a save-state load; several around a reset)
            start++;
            first = capture.Frames[start];
            skippedWrites.AddRange(first.VramWrites);
        }
        var logic = new PlayerLogic(TestContent.For(rom), classic: TestContent.ClassicFor(rom));
        ClassicState.LoadPlayer(first, ClassicTarget.Of(logic));
        ClassicState.LoadWorld(first, ClassicTarget.Of(logic));
        var ppu = new NesPpu(rom.Chr);
        if (video != null)
        {
            // The whole video memory as it was, and the video updates still queued for the next vblank ($0500).
            Array.Copy(video, ppu.Nametables, 0x800);
            Array.Copy(video, 0x800, ppu.Palette, 0, 0x20);
            foreach (var (address, value) in skippedWrites) ppu.Write(address, (byte)value);
            for (int i = 0; i < first.Ram(0x6C); i++) logic.Video.Add(first.Ram(0x500 + i));
            // (what follows the counted bytes up to the first terminator is sent too: the text box writes there without counting)
            var rest = new byte[0x100 - first.Ram(0x6C)];
            for (int i = 0; i < rest.Length; i++) rest[i] = (byte)first.Ram(0x500 + first.Ram(0x6C) + i);
            logic.Video.WriteAt(first.Ram(0x6C), rest);
        }
        else if (!fromMapScreen)
        {
            var level1 = LevelLoader.LoadLevel1(rom);
            new World.ColumnStreamer(ppu, level1.TileColumns, level1.GetTile, level1.GetBlockColor).Reset(logic.Level.CameraX);
        }
        var flow = new GameFlow(logic, TestContent.ClassicFor(rom), ppu);
        var target = ClassicTarget.Of(flow);
        ClassicState.LoadFlow(first, target);
        // A stretch that starts in play (a saved state) did not see the level's set-up: its screen is the level's own.
        if (logic.Level.IsPlaying) flow.Screen = flow.LevelScreen(logic.Level.Level);
        if (first.HasFullRam)
        {
            ClassicState.LoadScenes(first, target);
            flow.HandOver();   // (a stretch may start inside a scene)
            cells.AddRange(ClassicState.Scenes);
        }

        // M9: the sound engine, fed with the requests our game logic makes, must keep the same memory as the original's
        // ($0100-$0172). While the original is busy setting a screen up, its memory is copied (the set-up time is a liberty).
        const int SoundBytes = 0x73;
        Audio.SoundEngine? engine = sound && first.HasFullRam ? flow.Audio : null;
        if (engine != null) for (int i = 0; i < SoundBytes; i++) engine.Ram[i] = (byte)first.Ram(0x100 + i);
        int compared = 0, skipped = 0, videoChecks = 0;
        bool capturedReads = true;
        var modesSeen = new SortedSet<string>();
        // The original's video memory, rebuilt from the writes in the capture (only cells written since the start count).
        var theirs = new NesPpu(rom.Chr);
        var written = new bool[0x800 + 0x20];
        if (video != null)
        {
            Array.Copy(video, theirs.Nametables, 0x800);
            Array.Copy(video, 0x800, theirs.Palette, 0, 0x20);
            foreach (var (address, value) in skippedWrites) theirs.Write(address, (byte)value);
            Array.Fill(written, true);
        }
        int n = start + 1;
        string? failure = null, stop = "end of capture";
        for (; n < capture.Frames.Count; n++)
        {
            var before = capture.Frames[n - 1];
            var f = capture.Frames[n];
            if (f.Number != before.Number + 1) { stop = $"gap at {f.Number}"; break; }
            // The frame counter stood still while the original was not busy: no game logic ran (a reset or a load in progress).
            if (f.Ram(0x6F) == before.Ram(0x6F) && f.Ram(0x64) == 0 && before.Ram(0x64) == 0) { stop = $"no game logic on frame {f.Number}"; break; }
            // A reset (the console's reset button) drops the game into mode 0 from anywhere; the game itself only gets there from the game over (7) and the ending (13).
            bool maybeReset = f.Ram(0x70) == 0 && before.Ram(0x70) is not (0 or 7 or 0x0B or 0x0D);
            if (maybeReset && (logic.Level.CameraMode & CameraModes.Demo) == 0) { stop = $"the original was reset at frame {f.Number}"; break; }
            foreach (var (address, value) in f.VramWrites)
            {
                theirs.Write(address, (byte)value);
                int a = address & 0x3FFF;
                if (a >= 0x3F00) written[0x800 + (a & 0x1F)] = true;
                else if (a >= 0x2000) written[(a & 0x400) | (a & 0x3FF)] = true;
            }
            if (f.Ram(0x64) != 0)   // the original is still busy (set-up)
            {
                skipped++;
                if (engine != null) for (int i = 0; i < SoundBytes; i++) engine.Ram[i] = (byte)f.Ram(0x100 + i);
                continue;
            }
            if (flow.Stopped) { stop = $"mode {logic.Level.Mode} not ported at frame {f.Number}"; break; }

            logic.Video.Apply(ppu);
            var screen = Enumerable.Range(0, 0x800).Where(i => written[i] && ppu.Nametables[i] != theirs.Nametables[i])
                .Select(i => $"NT${0x2000 + (i & 0x400) + (i & 0x3FF):X4} {ppu.Nametables[i]:X2}/{theirs.Nametables[i]:X2}")
                .Concat(Enumerable.Range(0, 0x20).Where(i => written[0x800 + i] && ppu.Palette[i] != theirs.Palette[i])
                    .Select(i => $"PAL{i:X2} {ppu.Palette[i]:X2}/{theirs.Palette[i]:X2}"))
                .ToList();
            // Right after a set-up the direct writes are still to come from our step: check on the next frame.
            if (before.Ram(0x64) != 0) screen.Clear();
            else if (screen.Count == 0) videoChecks++;
            if (screen.Count > 0)
            {
                failure = $"video memory differs at frame {f.Number} (mode {f.Ram(0x70)}.{f.Ram(0x71)}) after {compared} frames: ours/original " + string.Join(", ", screen.Take(16)) + $" ({screen.Count} cells)";
                break;
            }
            if (capturedReads) ClassicState.LoadProbeResults(before, f, logic.Probes);
            else logic.Probes.ReadBack(ppu);
            capturedReads = false;
            var requests = new List<byte>();
            if (engine != null)
            {
                // Did the original run the sound step on this frame? Its slots show it: some running slot's timer, stream position or envelope moved.
                // (Lag frames and the first frame after a loaded state sometimes skip it; with nothing running it does not matter.)
                bool stepRan = Enumerable.Range(0, 5).Any(s => before.Ram(0x100 + s * 0x13) != 0
                    && Enumerable.Range(2, 3).Append(0x0C).Any(o => f.Ram(0x100 + s * 0x13 + o) != before.Ram(0x100 + s * 0x13 + o)));
                if (!Enumerable.Range(0, 5).Any(s => before.Ram(0x100 + s * 0x13) != 0)) stepRan = true;
                if (stepRan) flow.AudioFrame();
                engine.Writes.Clear();
            }
            try
            {
                // In the demo the game's held/pressed bytes come from the demo list; nobody touches the pad.
                bool demo = (logic.Level.CameraMode & CameraModes.Demo) != 0;
                flow.Step(demo ? Buttons.None : (Buttons)f.Ram(0x67), demo ? Buttons.None : (Buttons)f.Ram(0x65));
            }
            // log-player.lua pokes the level to begin on at the end of the frame in which the title hands over (START_LEVEL); replays do the same.
            catch (NotSupportedException e)
            {
                // Later levels: the first code that is not ported yet ends the stretch (shown in the output).
                stop = $"frame {f.Number} (level {logic.Level.Level}, mode {logic.Level.Mode}.{logic.Level.SubMode}): not ported: {e.Message}";
                break;
            }
            if (maybeReset && logic.Level.Mode != GameMode.Title) { stop = $"the original was reset at frame {f.Number}"; break; }
            if (engine != null)
            {
                requests.AddRange(logic.Objects!.World.Sounds);
                logic.Objects.World.Sounds.Clear();
                engine.Writes.Clear();
                // Bytes that mean nothing right now (a call return address outside a call, a loop address outside a loop) can hold
                // leftovers that differ because our set-up requests a song at another time than the original (set-up time liberty).
                bool Dead(int i) => i < 0x5F && ((i % 0x13 is 0x11 or 0x12 && (engine.Ram[i - i % 0x13 + 1] & 0x20) == 0) || (i % 0x13 is 0x0F or 0x10 && (engine.Ram[i - i % 0x13 + 1] & 0x10) == 0));
                // (the first frame after a start point only re-synchronises: how far the original's sound step had got is not known)
                if (n == start + 1) for (int i = 0; i < SoundBytes; i++) engine.Ram[i] = (byte)f.Ram(0x100 + i);
                var bad = Enumerable.Range(0, SoundBytes).Where(i => !Dead(i) && engine.Ram[i] != f.Ram(0x100 + i)).ToList();
                if (bad.Count > 0)
                {
                    failure = $"sound memory differs at frame {f.Number} (pause {before.Ram(0x6A)}>{f.Ram(0x6A)}, mode {f.Ram(0x70)}.{f.Ram(0x71)}) after {compared} frames, requests this frame [{string.Join(",", requests.Select(r => $"{r:X2}"))}]: ours/original "
                        + string.Join(", ", bad.Take(12).Select(i => $"${0x100 + i:X3} {engine.Ram[i]:X2}/{f.Ram(0x100 + i):X2}"));
                    break;
                }
            }
            modesSeen.Add($"{logic.Level.Mode}.{logic.Level.SubMode}");
            if (logic.Level.Mode == GameMode.NewGame && f.Ram(0x70) == 1) flow.Flow.StartLevel = (byte)f.Ram(0x329);

            // (and the minigame of item $F0: mode 3 below $F0, mode 4)
            bool scene = logic.Level.Mode is GameMode.Contest or GameMode.Ending or GameMode.Minigame
                || (logic.Level.Mode == GameMode.LevelClear && logic.Level.SubMode < 0xF0);
            if (f.HasFullRam && before.HasFullRam && scene)
            {
                // The sprite list the original built after the contest's logic.
                var oam = new byte[256];
                for (int i = 0; i < 256; i++) oam[i] = before.Ram(0x200 + i);
                var state = new Sprites.SpriteState { FirstSlot = logic.Level.SpriteOrderHint, SecondSlot = logic.Objects!.World.SecondSpriteSlot, Rotation = before.Ram(0x6D), LevelSetOverride = flow.Flow.SpriteSet };
                var spriteBuilder = new Sprites.SpriteListBuilder(TestContent.ClassicFor(rom).SpriteLayouts);
                // The frame view path, seeded the same way, must give the same list.
                var view = new View.FrameView();
                viewBuilder.BuildEntities(view, logic.Player.Objects, state.FirstSlot, state.SecondSlot, state.Rotation, state.LevelSetOverride);
                view.Level.Level = logic.Level.Level;
                var viewOam = (byte[])oam.Clone();
                byte viewRotation = spriteBuilder.Build(view, viewOam);
                spriteBuilder.Build(logic.Player.Objects, state, logic.Level.Level, oam);
                if (!viewOam.AsSpan().SequenceEqual(oam) || viewRotation != state.Rotation)
                {
                    failure = $"frame view sprite list differs from the object table path at frame {f.Number} (mode {f.Ram(0x70)}.{f.Ram(0x71)})";
                    break;
                }
                var bad = Enumerable.Range(0, 256).Where(i => oam[i] != f.Ram(0x200 + i)).ToList();
                if (bad.Count > 0)
                {
                    failure = $"sprite list differs at frame {f.Number} (mode {f.Ram(0x70)}.{f.Ram(0x71)}): " + string.Join(" ", bad.Take(8).Select(i => $"[{i:X2}] {oam[i]:X2}/{f.Ram(0x200 + i):X2}"));
                    break;
                }
            }
            var diffs = ClassicState.Differences(cells, target, f).Concat(f.HasFullRam ? ClassicState.RunningSceneDifferences(target, f) : [])
                .ToList();
            if (diffs.Count > 0)
            {
                failure = $"diverged at frame {f.Number} (mode {f.Ram(0x70)}.{f.Ram(0x71)}, ours {logic.Level.Mode}.{logic.Level.SubMode}) after {compared} frames: ours/original "
                    + string.Join(", ", diffs.Take(16));
                break;
            }
            compared++;
            onFrame?.Invoke(new ReplayFrame(flow, before, f));
        }
        output.WriteLine($"  stretch from frame {first.Number}: {compared} frames compared (video memory on {videoChecks}), {skipped} busy skipped; stopped: {failure ?? stop}; modes: {string.Join(" ", modesSeen)}");
        return (n, compared, failure);
    }
}

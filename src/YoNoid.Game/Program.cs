using YoNoid.Assets.Pack;
using YoNoid.Game;
using YoNoid.Render;
using YoNoid.RomTools;

// Debug viewer for the ROM reader (Milestone 1).
//   dotnet run -c Release --project src/YoNoid.Game -- [--rom path] [--chr-bank N]
//     Opens the level 1 viewer window.
//   ... --dump-banks out.png            Saves a contact sheet of all 32 CHR banks (greyscale), no window.
//   ... --dump-level out.png [--chr-bank N]   Saves the whole level 1 image, no window.
//   ... --snapshot [file.txt]           Milestone 2: shows a Mesen frame snapshot through the PPU model (arrows scroll, 1-4 scale, V vsync, F11 fullscreen).
//   ... --dump-snapshot out.png         Saves that frame as a PNG, no window.
//   ... --world [snapshot.txt]              Milestone 3: level 1 streamed column by column (arrows scroll; Up/Down vertical). Bottom bands come from the snapshot.
//   ... --dump-world out.png [--world-x N]   Saves that view at camera X N as a PNG, no window.
//   ... --play [--level N]                  Play from level 1, or level N for testing (arrows, X = jump, Z = yo-yo, Enter = Start/pause).
//   ... --play --level N --contest         Testing aid: start straight in the pizza contest of level N.
//   ... --view-check                        With --play / --dump-play: after every step rebuild the sprite list from the frame view and compare it with the PPU list (prints a summary on exit).
//   ... --classic-picture                   Draw the classic picture (hardware model) instead of the native one (frame view + base pack). F6 switches while playing.
//   ... --native-check                      With --play / --dump-play: after every step draw both pictures and compare them (prints a summary on exit).
//   ... --classic                           Ignore the saved enhancement options for this run (F2 no flicker, F3 overscan, F4 pause on focus loss, F5 cut sprites).
//   ... --dump-play out.png [--frames N] [--hold keys] [--scale N]   Runs N frames holding keys (letters R L U D A B S; P taps A, T taps Start) and saves the picture (native: N times 256x240), no window.
//   ... --hit-boxes / --whole-frames         Start with the hit-box overlay (F9) / whole-frame sprites (F7) on.
//   ... --sprite-colours original|natural|shaded   The sprite colours (N8 step 7; needs packs/generated/colours, made by the converter).
//   ... --smooth-art                        Smoothed art on (N10, decision 0009; needs packs/generated/smooth, made by the converter).
//   ... --sound original|clean              The sound (N10c, decision 0011): the console's, or clean in stereo.
//   ... --widescreen N                      With --dump-play: N game pixels more on each side (0-64, decision 0003).
//   ... --space-above                       32 px more picture above the level (N18, decision 0014).
//   ... --wide-gameplay                     Wide gameplay on (N11, decision 0010: enemies act in the side areas; changes the original's game).
//   ... --checkpoints                       Checkpoints on (N13, decision 0012: extra restart points; changes the original's game).
//   ... --timer original|slow|off            The level timer (N13, decision 0012): slow = twice the time, off = no time limit.
//   ... --lives original|5|9|infinite        How many tries a game has (N18, decision 0014; changes the original's game).
//   ... --no-rewind                         With --dump-play: no rewind history (to measure what recording it costs).
//   ... --pack <folder> [--pack <folder>]   Layer packs on top of the base pack (remembered; --no-packs forgets them). F10 reloads packs while playing.
// Keys while playing: F2 no flicker, F3 overscan, F4 pause on focus loss, F5 cut sprites, F6 native/classic picture, F7 whole-frame sprites, F8 picture scale, F9 hit boxes, F10 reload packs, F11 fullscreen, F1 widescreen, F12 TV pixels 8:7, left Shift+F8 fill window, L display lock, Ctrl+S/Ctrl+L/Ctrl+1-3 save states, hold Backspace rewind. Game buttons (arrows, X, Z, Enter, right Shift) and the pad from %APPDATA%\YoNoid\controls.txt.
string? romPath = null, dumpBanks = null, dumpLevel = null, snapshot = null, dumpSnapshot = null, world = null, dumpWorld = null;
string? play = null, dumpPlay = null, hold = "", menuPreview = null;
bool contest = false, classic = false, viewCheck = false, classicPicture = false, nativeCheck = false, hitBoxes = false, wholeFrames = false, noPacks = false, timing = false, noRewind = false;
var layerPacks = new List<string>();
SpriteColours? spriteColours = null;
bool smoothArt = false, spaceAbove = false, wideGameplay = false, checkpoints = false;
YoNoid.Core.Game.TimerRule? timer = null;
YoNoid.Core.Game.LivesRule? lives = null;
SoundStyle? sound = null;
int dumpWorldX = 0, playFrames = 60, startLevel = 1, pictureScale = 1, wideMargin = 0;
int chrBank = ViewerOptions.Level1BackgroundBank;
// N15: started with no arguments (a double-click, a desktop icon, the Steam Deck) it plays.
if (args.Length == 0) args = ["--play"];

for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--rom": romPath = args[++i]; break;
        case "--no-audio": NesHost.AudioEnabled = false; break;
        case "--classic": classic = true; break;
        case "--view-check": viewCheck = true; break;
        case "--classic-picture": classicPicture = true; break;
        case "--native-check": nativeCheck = true; break;
        case "--dump-banks": dumpBanks = args[++i]; break;
        case "--dump-level": dumpLevel = args[++i]; break;
        case "--chr-bank": chrBank = int.Parse(args[++i]); break;
        case "--snapshot": snapshot = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : ""; break;
        case "--dump-snapshot": dumpSnapshot = args[++i]; break;
        case "--world": world = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : ""; break;
        case "--dump-world": dumpWorld = args[++i]; break;
        case "--world-x": dumpWorldX = int.Parse(args[++i]); break;
        case "--play": play = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : ""; break;
        case "--dump-play": dumpPlay = args[++i]; break;
        case "--menu": menuPreview = args[++i]; break;
        case "--frames": playFrames = int.Parse(args[++i]); break;
        case "--scale": pictureScale = int.Parse(args[++i]); break;
        case "--widescreen": wideMargin = int.Parse(args[++i]); break;
        case "--hit-boxes": hitBoxes = true; break;
        case "--pack": layerPacks.Add(args[++i]); break;
        case "--pack-dir": ViewerOptions.PackDir = args[++i]; break;
        case "--no-packs": noPacks = true; break;
        case "--timing": timing = true; break;
        case "--no-rewind": noRewind = true; break;
        case "--whole-frames": wholeFrames = true; break;
        case "--sprite-colours": spriteColours = Enum.Parse<SpriteColours>(args[++i], ignoreCase: true); break;
        case "--smooth-art": smoothArt = true; break;
        case "--space-above": spaceAbove = true; break;
        case "--wide-gameplay": wideGameplay = true; break;
        case "--checkpoints": checkpoints = true; break;
        case "--timer": timer = Enum.Parse<YoNoid.Core.Game.TimerRule>(args[++i], ignoreCase: true); break;
        case "--lives": lives = YoNoid.Core.Game.LivesRules.Parse(args[++i]) ?? throw new ArgumentException("--lives original|5|9|infinite"); break;
        case "--sound": sound = Enum.Parse<SoundStyle>(args[++i], ignoreCase: true); break;
        case "--hold": hold = args[++i]; break;
        case "--level": startLevel = int.Parse(args[++i]); break;
        case "--contest": contest = true; break;
        default:
            Console.Error.WriteLine($"Unknown argument: {args[i]}");
            return 1;
    }
}

NesHost.Options = GameOptions.Load(classic);   // enhancement options, all off unless switched on (--classic ignores the file)
NesHost.Controls = Controls.Load();   // N8 step 5: keyboard and pad bindings (defaults when the file is missing)
if (spriteColours is { } look) NesHost.Options.SpriteColours = look;
if (smoothArt) NesHost.Options.SmoothArt = true;
if (spaceAbove) NesHost.Options.SpaceAbove = true;
if (wideGameplay) NesHost.Options.WideGameplay = true;
if (checkpoints) NesHost.Options.Checkpoints = true;
if (timer is { } clock) NesHost.Options.Timer = clock;
if (lives is { } tries) NesHost.Options.Lives = tries;
if (sound is { } style) NesHost.Options.Sound = style;

if (play != null || dumpPlay != null)
{
    // N3: the native picture is drawn from the base pack; without one the classic picture is the only one.
    // N4: layer packs on top (--pack, remembered in the options until another --pack or --no-packs).
    if (layerPacks.Count > 0 || noPacks)
    {
        NesHost.Options.Packs = layerPacks.Select(Path.GetFullPath).ToList();
        NesHost.Options.Save();
    }
    string? packProblem = null;
    PackGraphics? LoadPacks()
    {
        var messages = new List<string>();
        var loaded = PackLoader.Load(NesHost.Options.Packs, messages, NesHost.Options.SpriteColours, NesHost.Options.SmoothArt);
        foreach (string m in messages) RunLog.Write(m);
        // N7: the game itself comes from the packs too (content and classic data), so the base pack is needed.
        if (loaded != null && (!ContentFiles.Has(loaded.Stack) || !ClassicFiles.Has(loaded.Stack)))
        {
            messages.Add("The game pack is from an older version (no game content). Build it again from your ROM.");
            RunLog.Write(messages[^1]);
            loaded = null;
        }
        packProblem = loaded == null ? messages.LastOrDefault() : null;
        return loaded;
    }
    if (noRewind && dumpPlay != null) NesHost.Options.Rewind = false;   // measuring without the rewind history (never saved: --dump-play saves no options)
    if (wholeFrames) NesHost.Options.WholeFrameSprites = true;
    var packs = LoadPacks();
    var firstScene = packs == null ? null : TryMakePlayScene(packs);
    if (packs == null || firstScene == null)
    {
        if (dumpPlay != null) return 1;
        // N15 step 5: no usable pack, so the window opens on the first-run screen: it finds the player's ROM (or is given
        // --rom), builds the pack into the player's folder (or --pack-dir) and then starts the game.
        string target = ViewerOptions.PackDir ?? YoNoid.Converter.PackSetup.DefaultUserPackDir;
        var setup = new FirstRunSetup(
            packProblem != null && !packProblem.StartsWith("No game pack", StringComparison.Ordinal) ? Short(packProblem) : "",
            YoNoid.Converter.RomSearch.DefaultFolders(),
            folders => YoNoid.Converter.RomSearch.Find(folders) is var r ? new SetupSearchResult(r.Found, r.Rejected) : null!,
            (rom, log) =>
            {
                RunLog.Write($"Building the pack from {rom} into {target}");
                YoNoid.Converter.PackSetup.Build(YoNoid.Converter.PackSetup.LoadReferenceRom(rom), target, line => { log(line); RunLog.Write(line); });
            });
        if (romPath != null) setup.StartBuild(romPath, 0);
        else setup.CheckAgain(0);
        using var setupHost = new NesHost(new FirstRunScene(setup, () =>
        {
            ViewerOptions.PackDir ??= target;
            var built = LoadPacks();
            return built == null ? null : TryMakePlayScene(built);
        }));
        setupHost.Run();
        return 0;
    }
    // The screen builds the pack itself, so the source-code command the log gives ("Run: dotnet run ...") is left off it (N22).
    static string Short(string message)
    {
        int run = message.IndexOf(" Run: dotnet ", StringComparison.Ordinal);
        if (run >= 0) message = message[..run];
        return message.Length <= 200 ? message : message[..200] + "...";
    }
    // The base pack's own files are not checked on every start: one that got damaged shows here, and the first-run screen builds the pack again.
    PlayScene? TryMakePlayScene(PackGraphics loaded)
    {
        try { return MakePlayScene(loaded); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            packProblem = $"The game pack is damaged ({e.Message}). Build it again from your ROM.";
            RunLog.Write(packProblem);
            return null;
        }
    }
    PlayScene MakePlayScene(PackGraphics loaded)
    {
        var scene = new PlayScene(loaded, startLevel, contest, nativePicture: !classicPicture) { CheckView = viewCheck, CheckNative = nativeCheck, ShowHitBoxes = hitBoxes, LoadPacks = classicPicture ? null : LoadPacks };
        scene.ApplyOptions(NesHost.Options);
        return scene;
    }
    PackGraphics? pack = classicPicture ? null : packs;
    var playScene = firstScene;
    // From the first step, so the view lists the cells beside the screen; wide gameplay always shows the whole side areas.
    if (dumpPlay != null) playScene.RequestMargin(wideGameplay ? NativeRenderer.MaxMargin : Math.Clamp(wideMargin, 0, NativeRenderer.MaxMargin));
    if (dumpPlay != null) playScene.RequestTop(spaceAbove ? NativeRenderer.SpaceAbove : 0);
    string Checks() => (viewCheck ? $"View check: {playScene.ViewChecked} frames, {playScene.ViewMismatches} mismatches. " : "")
        + (nativeCheck ? $"Native check: {playScene.NativeChecked} frames, {playScene.NativeMismatches} mismatches." : "");
    int Result() => (viewCheck && playScene.ViewMismatches > 0) || (nativeCheck && (pack == null || playScene.NativeMismatches > 0)) ? 1 : 0;
    if (dumpPlay != null)
    {
        var keys = new HostInput(hold.Contains('L'), hold.Contains('R'), hold.Contains('U'), hold.Contains('D'), hold.Contains('A'), hold.Contains('B'), hold.Contains('S'));
        // --timing: draw every step at the chosen scale too, and report the slow ones (looking for freezes).
        var timed = timing ? new List<(int Frame, double Step, double Draw, string Status)>() : null;
        int[]? timingFrame = null;
        if (timing)
        {
            playScene.RequestPictureScale(pictureScale);
            timingFrame = new int[(256 + 2 * playScene.PictureMargin) * playScene.PictureScale * (240 + playScene.PictureTop) * playScene.PictureScale];
        }
        for (int f = 0; f < playFrames; f++)
        {
            // P: A is pressed and released every 12 frames (for screens that wait for a new press).
            var k = hold.Contains('P') ? new HostInput(false, false, false, false, f % 12 < 6, false, false) : keys;
            // T: the held keys, plus Start tapped every 30 frames (gets past the title and story screens into play).
            if (hold.Contains('T')) k = k with { Start = f % 30 < 3 };
            // J: the held keys, plus A (jump) and B (yo-yo) tapped now and then (moves through a level).
            if (hold.Contains('J')) k = k with { A = f % 40 < 20, B = f % 25 < 3 };
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            playScene.Step(k);
            if (timed == null) continue;
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            playScene.Draw(timingFrame);
            long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
            double ms = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            timed.Add((f, (t1 - t0) * ms, (t2 - t1) * ms, (t1 - t0) * ms + (t2 - t1) * ms > 20 ? playScene.Status : ""));
        }
        if (timed != null)
        {
            var steps = timed.Select(t => t.Step).Order().ToArray();
            var draws = timed.Select(t => t.Draw).Order().ToArray();
            Console.WriteLine($"Timing over {timed.Count} frames: step median {steps[steps.Length / 2]:F2} ms, 99% {steps[steps.Length * 99 / 100]:F2} ms, max {steps[^1]:F1} ms; "
                + $"picture median {draws[draws.Length / 2]:F2} ms, 99% {draws[draws.Length * 99 / 100]:F2} ms, max {draws[^1]:F1} ms");
            Console.WriteLine($"  garbage collections {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)} (gen 0/1/2), "
                + $"{GC.GetTotalAllocatedBytes() / 1024 / 1024} MB allocated, {GC.GetTotalPauseDuration().TotalMilliseconds:F0} ms paused in total");
            Console.WriteLine($"  frames over 16.7 ms (step and picture): {timed.Count(t => t.Step + t.Draw > 1000 / 60.0)}, over 33 ms: {timed.Count(t => t.Step + t.Draw > 1000 / 30.0)}");
            foreach (var t in timed.OrderByDescending(t => t.Step + t.Draw).Take(10))
                Console.WriteLine($"  frame {t.Frame}: step {t.Step:F1} ms, picture {t.Draw:F1} ms {t.Status}");
        }
        playScene.RequestPictureScale(pictureScale);
        int s = playScene.PictureScale;
        int across = 256 + 2 * playScene.PictureMargin;
        int down = 240 + playScene.PictureTop;
        var frame = new int[across * s * down * s];
        playScene.Draw(frame);
        if (menuPreview != null) new MenuPreview(playScene).Draw(frame, across * s, playScene.PictureMargin, s, down - 5, menuPreview);   // N8 step 6: the options menu over the picture
        PngWriter.Save(dumpPlay, frame, across * s, down * s);
        Console.WriteLine($"Wrote {dumpPlay} ({(playScene.UseNative ? "native" : "classic")} picture; {playScene.Status})");
        if (viewCheck || nativeCheck) Console.WriteLine(Checks());
        return Result();
    }
    using var playHost = new NesHost(playScene);
    playHost.Run();
    if (viewCheck || nativeCheck) Console.WriteLine(Checks());
    return Result();
}

// The modes below are research viewers that read the ROM itself; playing (above) needs only the packs.
romPath ??= ViewerOptions.FindRom();
if (romPath == null)
{
    Console.Error.WriteLine("ROM not found. Pass --rom <path> or put it at Mesen/Yo! Noid (USA).nes.");
    return 1;
}

NesRom rom = NesRom.Load(romPath);
if (!rom.IsReferenceVersion)
    Console.Error.WriteLine($"Warning: this is not the reference ROM (CRC32 {rom.FileCrc32:X8}); offsets may be wrong.");

var palette = new NesPalette();

if (dumpBanks != null)
{
    ViewerOptions.DumpBankSheet(rom, dumpBanks);
    Console.WriteLine($"Wrote {dumpBanks}");
    return 0;
}

if (snapshot != null || dumpSnapshot != null)
{
    if (string.IsNullOrEmpty(snapshot)) snapshot = Path.Combine(Path.GetDirectoryName(romPath)!, "snapshots", "frame1.txt");
    var scene = new SnapshotScene(rom, snapshot, palette);
    if (dumpSnapshot != null)
    {
        var frame = new int[256 * 240];
        scene.Draw(frame);
        PngWriter.Save(dumpSnapshot, frame, 256, 240);
        Console.WriteLine($"Wrote {dumpSnapshot}");
        return 0;
    }
    using var host = new NesHost(scene);
    host.Run();
    return 0;
}

LevelData level = LevelLoader.LoadLevel1(rom);

if (world != null || dumpWorld != null)
{
    if (string.IsNullOrEmpty(world)) world = Path.Combine(Path.GetDirectoryName(romPath)!, "snapshots", "frame1.txt");
    var worldScene = new WorldScene(rom, level, world, palette);
    if (dumpWorld != null)
    {
        worldScene.JumpTo(dumpWorldX);
        var frame = new int[256 * 240];
        worldScene.Draw(frame);
        PngWriter.Save(dumpWorld, frame, 256, 240);
        Console.WriteLine($"Wrote {dumpWorld}");
        return 0;
    }
    using var worldHost = new NesHost(worldScene);
    worldHost.Run();
    return 0;
}
if (dumpLevel != null)
{
    var bank = rom.File.Span.Slice(Mmc1Banks.ChrFileOffset(rom.PrgSize, chrBank), Mmc1Banks.ChrBankSize);
    PngWriter.Save(dumpLevel, LevelImage.Render(level, bank, palette), level.WidthPixels, level.HeightPixels);
    Console.WriteLine($"Wrote {dumpLevel} (CHR bank {chrBank})");
    return 0;
}

using var viewer = new ViewerGame(rom, level, palette, chrBank);
viewer.Run();
return 0;

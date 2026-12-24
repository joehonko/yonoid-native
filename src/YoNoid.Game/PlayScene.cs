using YoNoid.Assets.Pack;
using YoNoid.Core.Content;
using YoNoid.Core.Audio;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;
using YoNoid.Core.Sprites;
using YoNoid.Core.State;
using YoNoid.Core.View;
using YoNoid.Render;

namespace YoNoid.Game;

/// <summary>
/// The whole game run by the ported code, from power-on: title, story screens, map, levels, pizza contest, ending and
/// game over, all driven by the game's own logic and video updates and the packs (content and classic data, N7). Keys: arrows, X = A (jump),
/// Z = B (yo-yo), Enter = Start. A level or contest picked for testing replaces the title's hand-over. Code that is
/// not ported yet (the demo ending, the title's continue menu) freezes the game on that frame with a message.
/// </summary>
public sealed class PlayScene : IScene
{
    private readonly ClassicData _classic;
    private GameContent _content;
    private string _contentSignature;
    /// <summary>The restart points' file (N13): part of a save's signature when the game uses checkpoints.</summary>
    private string _checkpointSignature;
    private string SaveSignature => ContentFiles.SaveSignature(_contentSignature, _checkpointSignature, _run.Rules.Checkpoints);
    private readonly int[] _systemPalette = new int[64];
    /// <summary>The level new games start on: <c>--level</c>, or the menu's START AT LEVEL (N13 step 7).</summary>
    private int _startLevel;
    private readonly bool _startInContest;
    /// <summary>The running game (N8): logic, flow, PPU, APU and the step loop's state.</summary>
    private GameRun _run = null!;
    /// <summary>The buttons of every step of <see cref="_run"/> since power-on: a save's input log (N8 step 3).</summary>
    private InputLog _log = new();
    private PlayerLogic _logic => _run.Logic;
    private GameFlow _flow => _run.Flow;
    private NesPpu _ppu => _run.Ppu;
    private IBackgroundBase? _backgroundBase;
    private int _backgroundMargin;
    private bool _spriteLimitAll, _drawCutSprites;

    /// <summary>Set when the game reached code that is not ported yet: the game stays frozen on that frame.</summary>
    public string? Frozen => _run.Frozen;

    /// <summary>What is on screen after the last step, in game terms; the native renderer draws from it (N3).</summary>
    public FrameView View => _run.View;
    private readonly byte[] _viewOam = new byte[NesPpu.SpriteCount * 4];

    /// <summary>--view-check: after every step, rebuild the sprite list from the frame view and compare it with the one the PPU draws.</summary>
    public bool CheckView { get => _checkView; set { _checkView = value; _run.OamBefore = value ? _viewOam : null; } }
    private bool _checkView;
    public int ViewChecked { get; private set; }
    public int ViewMismatches { get; private set; }

    /// <summary>The native renderer (frame view + base pack), or null when no pack was found: then only the classic picture exists.</summary>
    private NativeRenderer? _native;
    /// <summary>Draw the native picture (the default when a pack is there); false = the classic picture from the hardware model.</summary>
    public bool UseNative { get; set; }

    /// <summary>--native-check: after every step, draw both pictures and compare them.</summary>
    public bool CheckNative { get; set; }
    public int NativeChecked { get; private set; }
    public int NativeMismatches { get; private set; }
    private readonly byte[] _classicPicture = new byte[NesPpu.Width * NesPpu.Height];
    private readonly byte[] _nativePicture = new byte[NesPpu.Width * NesPpu.Height];
    private NativeRenderer? _checkRenderer;

    /// <summary>
    /// The game from the packs only (N7): the game content and the classic data come from <paramref name="packs"/>; the
    /// native picture is drawn from them unless <paramref name="nativePicture"/> is false (then only the classic picture).
    /// </summary>
    public PlayScene(PackGraphics packs, int startLevel = 1, bool startInContest = false, bool nativePicture = true)
    {
        _startLevel = startLevel;
        _startInContest = startInContest;
        _content = ContentFiles.Load(packs.Stack);
        _contentSignature = ContentFiles.Signature(packs.Stack);
        _checkpointSignature = ContentFiles.CheckpointSignature(packs.Stack);
        var pack = nativePicture ? packs : null;
        if (pack != null)
        {
            _native = new NativeRenderer(pack) { PictureNames = p => _content.PictureName(p), AutoShift = true, DrawAhead = true };
            _backgroundBase = pack;
            UseNative = true;
        }
        _classic = ClassicFiles.Load(packs.Stack);
        Array.Copy(packs.SystemColors, _systemPalette, 64);
        NewGame();
    }

    /// <summary>The rules new games start with: the options' (wide gameplay, decision 0010; checkpoints and timer, 0012).</summary>
    private GameRules _rules;

    /// <summary>The menu changed the rules: a new game with the options' rules (a run never mixes them).</summary>
    string? IScene.NewGame(int startLevel)
    {
        if (_loading != null) return "STILL LOADING";
        _startLevel = startLevel;
        NewGame();
        string level = startLevel != 1 ? $" - LEVEL {startLevel}" : "";
        return $"NEW GAME - {_rules.ToString().ToUpperInvariant()}{level}";
    }

    /// <summary>N13: the snapshot and the return count last seen, for the notices.</summary>
    private CheckpointSnapshot? _seenCheckpoint;
    private int _seenReturns;

    string? IScene.TakeNotice()
    {
        string? notice = null;
        if (_run.CheckpointReturns > _seenReturns) notice = "BACK TO CHECKPOINT";
        else if (_run.Checkpoint != null && !ReferenceEquals(_run.Checkpoint, _seenCheckpoint)) notice = "CHECKPOINT";
        _seenCheckpoint = _run.Checkpoint;
        _seenReturns = _run.CheckpointReturns;
        return notice;
    }

    /// <summary>After a load or a rewind: the checkpoint the run came with is no news (its notice would replace the window's own, and a return restart the sound).</summary>
    private void SeeCheckpoint() => (_seenCheckpoint, _seenReturns) = (_run.Checkpoint, _run.CheckpointReturns);

    /// <summary>N13 step 7: a level of the game (1-14) is being played, not the demo.</summary>
    int? IScene.PlayingLevel => _logic.Level.IsPlaying && (_logic.Level.CameraMode & CameraModes.Demo) == 0 && _logic.Level.Level is >= 1 and <= 14
        ? _logic.Level.Level : null;

    /// <summary>A new game from power-on with the current content and rules; the picture options carry over.</summary>
    private void NewGame()
    {
        _run = new GameRun(_content, _classic, _startLevel, _startInContest, AudioOutput.SampleRate, _rules)
        {
            OamBefore = CheckView ? _viewOam : null,
        };
        _log = new InputLog();
        _run.ViewBuilder.BackgroundBase = _backgroundBase;
        _run.ViewBuilder.BackgroundMargin = _backgroundMargin;
        ApplyPpuOptions();
        StartHistory();
    }

    /// <summary>A run that replaces the running one (a load, a rewound step) gets the window's settings for the picture.</summary>
    private void Adopt(GameRun run)
    {
        _run = run;
        _run.OamBefore = CheckView ? _viewOam : null;
        _run.ViewBuilder.BackgroundBase = _backgroundBase;
        _run.ViewBuilder.BackgroundMargin = _backgroundMargin;
        ApplyPpuOptions();
        _checkRenderer = null;
    }

    /// <summary>Rewind's history (N8 step 4), or null when the option is off.</summary>
    private Rewind? _rewind;
    private bool _rewinding;

    /// <summary>The rewind history starts again from the running game (a new game, a load).</summary>
    private void StartHistory()
    {
        _rewind?.Clear();
        _rewind?.Record(_run);
    }

    /// <summary>
    /// Backspace held: the game one step further back (the input log is cut back with it). False when there is nothing
    /// to go back to (the history's start, rewind off, a load running).
    /// </summary>
    public bool StepBack()
    {
        if (_loading != null || _rewind?.StepBack(_run, _log, sound: false) is not { } back) return false;
        Adopt(back);
        _rewinding = true;
        return true;
    }

    /// <summary>Backspace released: true when the game was rewound (the host restarts the sound quietly); pack animations restart their timers.</summary>
    public bool EndRewind()
    {
        if (!_rewinding) return false;
        _rewinding = false;
        if (_rewind != null) Adopt(_rewind.Settle(_run, _log));   // the frames shown while rewinding drew no sound: rebuilt with it
        SeeCheckpoint();
        _native?.ResetAnimationTimers();
        return true;
    }

    private void ApplyPpuOptions()
    {
        _ppu.SpriteLimit = _spriteLimitAll ? NesPpu.SpriteCount : NesPpu.MaxSpritesPerLine;
        _ppu.TopCut = _drawCutSprites ? (_ppu.TopCut ?? new SpriteOverride[NesPpu.SpriteCount]) : null;
    }

    public string Status
    {
        get
        {
            var p = _logic.Player;
            var l = _logic.Level;
            var t = _logic.Objects!.World.TimerTiles;
            string mode = l.IsPlaying ? (_flow.Flow.Paused != 0 ? "paused" : "play") : $"mode {l.Mode}.{l.SubMode}";
            return $"level {l.Level} | {mode} | camera {l.CameraX},{l.FineY} | player {p.ScreenX},{p.ScreenY} picture {PlayerPicture()} | timer {(char)t[1]}{(char)t[2]}{(char)t[3]}"
                + (Frozen != null ? $" | FROZEN: {Frozen}" : "");
        }
    }

    /// <summary>The player's current picture as a layout id (fx.17, or ls10.90 from the level's own set): the name art files use.</summary>
    private string PlayerPicture()
    {
        int picture = _logic.Player.Objects[0].Frame;
        if (picture < 0x80) return $"fx.{picture:x2}";
        int set = _flow.Flow.SpriteSet != 0 ? _flow.Flow.SpriteSet : _native?.Graphics.LevelSpriteSet(_logic.Level.Level) ?? 0;
        return $"ls{set:x2}.{picture:x2}";
    }

    public bool HasAudio => true;

    public void ApplyOptions(GameOptions options)
    {
        _spriteLimitAll = options.NoFlicker;
        _drawCutSprites = options.DrawCutSprites;
        _rules = options.Rules;
        if (_run.Steps == 0 && _run.Rules != _rules) NewGame();   // start-up: the game begins with the options' rules
        ApplyPpuOptions();
        long rewindBytes = options.RewindMemoryMb * 1024L * 1024;
        if (!options.Rewind) _rewind = null;
        else if (_rewind == null || _rewind.MaxCopies != Rewind.CopiesFor(rewindBytes))
        {
            _rewind = new Rewind(maxBytes: rewindBytes) { SamplesPerStep = AudioOutput.SampleRate / 60 };
            _rewind.Record(_run);
        }
        if (_native != null)
        {
            _native.SpriteLimit = _ppu.SpriteLimit;
            _native.DrawCutSprites = options.DrawCutSprites;
            _native.WholeFrameSprites = options.DrawWholeFrames;
            _native.SideShade = options.WideGameplay ? 0 : NativeRenderer.DefaultSideShade;   // play space is not shaded (decision 0010)
        }
    }

    public int PictureScale => UseNative && _native != null ? _native.Scale : 1;

    public void RequestPictureScale(int scale)
    {
        if (_native != null) _native.Scale = scale;
    }

    public int PictureMargin => UseNative && _native != null ? _native.Margin : 0;

    public void RequestMargin(int margin)
    {
        if (_native == null) return;
        _native.Margin = margin;
        // The shifted picture (decision 0016) can look further out than the margin.
        _backgroundMargin = margin > 0 ? BackgroundAdapter.RingReach : 0;
        _run.ViewBuilder.BackgroundMargin = _backgroundMargin;   // the cells beside the screen from the next step on
    }

    public int PictureTop => UseNative && _native != null ? _native.TopMargin : 0;

    public void RequestTop(int lines)
    {
        if (_native != null) _native.TopMargin = lines;
    }

    public int ArtScale => _native?.Graphics.ArtScale ?? 1;

    /// <summary>Loads the packs again (base and layers, as the options say); null when packs cannot be reloaded.</summary>
    public Func<PackGraphics?>? LoadPacks { get; set; }

    /// <summary>Layers the pack loader left out when the game started, and the rules when they are not the original's (the window shows it).</summary>
    public string? StartNotice
    {
        get => !_rules.IsOriginal ? _rules.ToString().ToUpperInvariant() + (_startNotice is { } n ? $" - {n}" : "") : _startNotice;
        init => _startNotice = value;
    }
    private readonly string? _startNotice = PackLoader.LeftOutNotice;

    /// <summary>
    /// F10: reload the packs (after editing art or levels) and keep playing with the same options. When the game content
    /// changed (a level edited in Tiled, a kind or script), the game starts again with it (on the test level, if one).
    /// </summary>
    public string? ReloadPacks()
    {
        if (_loading != null) return "STILL LOADING";
        if (LoadPacks?.Invoke() is not { } pack) return LoadPacks == null ? null : "PACKS NOT RELOADED";
        string leftOut = PackLoader.LeftOutNotice is { } n ? $" - {n}" : "";
        var old = _native;
        _native = new NativeRenderer(pack)
        {
            PictureNames = p => _content.PictureName(p),
            SpriteLimit = _ppu.SpriteLimit,
            DrawCutSprites = old?.DrawCutSprites ?? false,
            WholeFrameSprites = old?.WholeFrameSprites ?? false,
            SideShade = old?.SideShade ?? NativeRenderer.DefaultSideShade,
            Scale = old?.Scale ?? 1,
            Margin = old?.Margin ?? 0,
            AutoShift = true,
            DrawAhead = true,
            TopMargin = old?.TopMargin ?? 0,
        };
        _backgroundBase = pack;
        _run.ViewBuilder.BackgroundBase = pack;
        _checkRenderer = null;
        if (old == null) UseNative = true;
        string signature = ContentFiles.Signature(pack.Stack), checkpoints = ContentFiles.CheckpointSignature(pack.Stack);
        if (signature != _contentSignature || checkpoints != _checkpointSignature)
        {
            try
            {
                _content = ContentFiles.Load(pack.Stack);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or FormatException)
            {
                Console.Error.WriteLine($"Content not reloaded: {e.Message}");
                return "CONTENT HAS ERRORS (SEE CONSOLE)";
            }
            _contentSignature = signature;
            _checkpointSignature = checkpoints;
            NewGame();
            return $"CONTENT RELOADED: NEW GAME ({pack.Stack.Layers.Count} LAYERS){leftOut}";
        }
        return $"PACKS RELOADED {pack.Stack.Layers.Count} LAYERS{leftOut}";
    }

    private Task<SaveLoad>? _loading;
    private int _loadingSlot;
    private long _replayed, _replayTotal;
    private bool _justLoaded;

    /// <summary>Ctrl+S: the running game, its input log and the content signature to a slot on disk (decision 0008).</summary>
    public string? SaveState(int slot)
    {
        if (_loading != null) return "STILL LOADING";
        try
        {
            SaveSlots.Write(slot, s => SaveFile.Write(s, _run, _log, SaveSignature));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Save to slot {slot} failed: {e.Message}");
            return $"SLOT {slot} NOT SAVED - SEE CONSOLE";
        }
        return $"SAVED SLOT {slot} - {DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)} - LEVEL {_logic.Level.Level}";
    }

    /// <summary>
    /// Ctrl+L: the slot's game replaces the running one. Saved by this code: read at once. Saved by an older build: its
    /// input log is replayed in the background while the game stands still (<see cref="UpdateLoading"/>). Other content: refused.
    /// </summary>
    public string? LoadState(int slot)
    {
        if (_loading != null) return "STILL LOADING";
        byte[]? bytes;
        try
        {
            bytes = SaveSlots.Read(slot);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Slot {slot} cannot be read: {e.Message}");
            return $"SLOT {slot} CANNOT BE READ";
        }
        if (bytes == null) return $"SLOT {slot} IS EMPTY";
        var info = SaveFile.ReadInfo(new MemoryStream(bytes));
        if (info == null) return $"SLOT {slot} IS NOT A SAVE FILE";
        if (info.Rules != _run.Rules) return $"SLOT {slot} WAS SAVED WITH {info.Rules.ToString().ToUpperInvariant()} - NOT LOADED";
        if (info.ContentSignature != SaveSignature) return $"SLOT {slot} WAS SAVED WITH OTHER CONTENT - NOT LOADED";
        _loadingSlot = slot;
        var (content, signature, background, rules) = (_content, SaveSignature, _backgroundBase, _run.Rules);
        if (info.Fingerprint == StateSerializer.Fingerprint)
            return Finish(SaveFile.Load(new MemoryStream(bytes), content, _classic, signature, background, AudioOutput.SampleRate, rules: rules));
        Console.Error.WriteLine($"Slot {slot} was saved by another build of the game: replaying its {info.Steps} steps.");
        _replayed = 0;
        _replayTotal = Math.Max(1, info.Steps);
        _loading = Task.Run(() => SaveFile.Load(new MemoryStream(bytes), content, _classic, signature, background, AudioOutput.SampleRate,
            (done, _) => Interlocked.Exchange(ref _replayed, done), rules));
        return LoadingText;
    }

    /// <summary>A save's input log is being replayed: the host does not step the game meanwhile.</summary>
    public bool IsLoading => _loading != null;

    /// <summary>The loading toast while a replay runs, the result once it is done, null when nothing is loading.</summary>
    public string? UpdateLoading()
    {
        if (_loading == null) return null;
        if (!_loading.IsCompleted) return LoadingText;
        var task = _loading;
        _loading = null;
        if (task.IsFaulted)
        {
            Console.Error.WriteLine($"Slot {_loadingSlot} not loaded: {task.Exception?.GetBaseException()}");
            return $"SLOT {_loadingSlot} NOT LOADED - SEE CONSOLE";
        }
        return Finish(task.Result);
    }

    private string LoadingText => $"LOADING SLOT {_loadingSlot} - REPLAYING {Interlocked.Read(ref _replayed) * 100 / _replayTotal}%";

    private string Finish(SaveLoad load)
    {
        if (load.Run is not { } run)
        {
            Console.Error.WriteLine($"Slot {_loadingSlot} not loaded: {load.Refused}");
            return $"SLOT {_loadingSlot} NOT LOADED - {load.Refused!.Split('(')[0].Trim().ToUpperInvariant()}";
        }
        Adopt(run);
        _log = load.Log!;
        StartHistory();
        SeeCheckpoint();
        _rewinding = false;
        _native?.ResetAnimationTimers();
        _justLoaded = true;
        return $"LOADED SLOT {_loadingSlot}{(load.Replayed ? " BY REPLAY" : "")} - {SaveSlots.When(load.Info!)} - {SaveSlots.Place(load.Info!)}";
    }

    /// <summary>True once after a load (the host restarts the sound quietly).</summary>
    public bool TakeJustLoaded()
    {
        bool loaded = _justLoaded;
        _justLoaded = false;
        return loaded;
    }

    /// <summary>Draw the contact boxes of the last step over the picture (F9, <c>--hit-boxes</c>).</summary>
    public bool ShowHitBoxes { get; set; }

    public string? ToggleHitBoxes()
    {
        ShowHitBoxes = !ShowHitBoxes;
        return ShowHitBoxes ? "HIT BOXES ON" : "HIT BOXES OFF";
    }

    /// <summary>F6: switch between the native and the classic picture; returns the new picture's name for the toast, null if there is no native one.</summary>
    public string? TogglePicture()
    {
        if (_native == null) return null;
        UseNative = !UseNative;
        return UseNative ? "NATIVE PICTURE" : "CLASSIC PICTURE";
    }

    public bool? NativePicture => _native == null ? null : UseNative;

    // The clean sound (N10c, decision 0011): the window's, not the running game's, so save states and rewind never copy it.
    private readonly CleanMixer _cleanMixer = new();
    private readonly VoiceTrace _voiceTrace = new();
    private float[] _mono = new float[1024];

    /// <summary>
    /// The hardware model renders the samples (the engine's register writes reached it at the end of each step): mixed
    /// by the console's mix and filters on both sides, or its voices drawn by the clean mixer in stereo. The music and
    /// effects volumes (N21, decision 0015) scale the voices; at 100% both the original sound is rendered as ever.
    /// </summary>
    public void RenderAudio(Span<float> stereo, GameOptions options)
    {
        int n = stereo.Length / 2;
        bool full = options.MusicVolume == 100 && options.EffectsVolume == 100;
        Span<float> gains = stackalloc float[VoiceTrace.Voices];
        VoiceVolumes.Gains(_run.Flow.Audio, options.MusicVolume / 100f, options.EffectsVolume / 100f, gains);
        if (options.Sound == SoundStyle.Clean)
        {
            gains.CopyTo(_cleanMixer.Gain);
            _run.Apu.RenderVoices(n, _voiceTrace);
            _cleanMixer.Mix(_voiceTrace, stereo);
            return;
        }
        if (_mono.Length < n) _mono = new float[n];
        if (full) _run.Apu.Render(_mono.AsSpan(0, n));
        else _run.Apu.Render(_mono.AsSpan(0, n), gains);
        for (int i = 0; i < n; i++) stereo[2 * i] = stereo[2 * i + 1] = _mono[i];
    }

    public void Step(HostInput input)
    {
        if (Frozen != null || _loading != null) return;
        var held = Buttons.None;
        if (input.Right) held |= Buttons.Right;
        if (input.Left) held |= Buttons.Left;
        if (input.Up) held |= Buttons.Up;
        if (input.Down) held |= Buttons.Down;
        if (input.A) held |= Buttons.A;
        if (input.B) held |= Buttons.B;
        if (input.Start) held |= Buttons.Start;
        if (input.Select) held |= Buttons.Select;
        _log.Add(held);
        bool built = _run.Step(held);
        if (Frozen != null) Console.Error.WriteLine($"Not ported yet ({_run.Where}): {Frozen}");
        _rewind?.Record(_run);
        if (!built) return;
        _native?.Observe(View);   // animation timers advance every step, also when no picture is drawn
        if (CheckView) CheckViewAgainstPpu();
        if (CheckNative && _native != null) CheckNativeAgainstClassic();
    }

    private void CheckNativeAgainstClassic()
    {
        ClassicPicture.RenderIndexed(_flow, busy: false, _classicPicture);
        // A renderer of its own at 1x, drawn every step (the shown picture may be at another scale and skip steps).
        _checkRenderer ??= new NativeRenderer(_native!.Graphics) { PictureNames = p => _content.PictureName(p) };
        _checkRenderer.SpriteLimit = _native!.SpriteLimit;
        _checkRenderer.DrawCutSprites = _native.DrawCutSprites;
        _checkRenderer.Render(View, _nativePicture);
        NativeChecked++;
        if (_classicPicture.AsSpan().SequenceEqual(_nativePicture)) return;
        if (NativeMismatches++ < 10)
            Console.Error.WriteLine($"native check: {_classicPicture.Where((v, i) => v != _nativePicture[i]).Count()} pixels differ from the classic picture ({Status})");
    }

    private void CheckViewAgainstPpu()
    {
        byte newRotation = _run.BuildSpriteList(_viewOam);
        ViewChecked++;
        if (_viewOam.AsSpan().SequenceEqual(_ppu.Oam) && newRotation == _run.Sprites.Rotation) return;
        if (ViewMismatches++ < 10) Console.Error.WriteLine($"view check: frame view sprite list differs from the PPU list ({Status})");
    }

    public void Draw(Span<int> rgb)
    {
        if (UseNative && _native != null)
        {
            if (_run.Busy > 0 || !_run.ViewBuilt) rgb[..(_native.PictureWidth * _native.PictureHeight)].Fill(_native.Graphics.SystemColors[ClassicPicture.Black]);
            else
            {
                _native.Render(View, rgb);
                if (ShowHitBoxes) HitBoxOverlay.Draw(View, rgb, _native.Scale, _native.Margin, _native.TopMargin, _native.DrawnShift(View));
            }
            return;
        }
        if (_run.Busy > 0 || ClassicPicture.RenderingOff(_flow))
        {
            rgb[..(NesPpu.Width * NesPpu.Height)].Fill(_systemPalette[ClassicPicture.Black]);   // picture off
            return;
        }
        ClassicPicture.SetUp(_flow);
        _ppu.Render(rgb, _systemPalette);
        if (ShowHitBoxes && _run.ViewBuilt) HitBoxOverlay.Draw(View, rgb, 1);
    }
}

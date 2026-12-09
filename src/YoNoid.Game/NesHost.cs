using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using YoNoid.Render;

namespace YoNoid.Game;

/// <summary>Keys the host passes to the game each logic step.</summary>
public readonly record struct HostInput(bool Left, bool Right, bool Up, bool Down, bool A = false, bool B = false, bool Start = false, bool Select = false);

/// <summary>What the host runs: one logic step per NES frame, and a picture on request. Knows nothing about MonoGame.</summary>
public interface IScene
{
    /// <summary>One NES frame of logic. Must not depend on real time.</summary>
    void Step(HostInput input);

    /// <summary>Fills a buffer of (256 + 2 x <see cref="PictureMargin"/>) x (240 + <see cref="PictureTop"/>) game pixels times <see cref="PictureScale"/> (each way) with 0xRRGGBB values.</summary>
    void Draw(Span<int> rgb);

    /// <summary>Picture pixels per game pixel of what <see cref="Draw"/> fills.</summary>
    int PictureScale => 1;

    /// <summary>The host asks for a picture scale (1-8); a scene that only draws at 1x ignores it.</summary>
    void RequestPictureScale(int scale) { }

    /// <summary>Game pixels the picture adds on each side of the original 256 (widescreen, decision 0003).</summary>
    int PictureMargin => 0;

    /// <summary>The host asks for widescreen margins (0-64); a scene that only draws 256 wide ignores it.</summary>
    void RequestMargin(int margin) { }

    /// <summary>Game lines the picture adds above the original 240 (space above, decision 0014).</summary>
    int PictureTop => 0;

    /// <summary>The host asks for space above (0 or 32 lines); a scene without it ignores it.</summary>
    void RequestTop(int lines) { }

    /// <summary>The largest scale the loaded art is drawn at (automatic scale goes at least this high).</summary>
    int ArtScale => 1;

    /// <summary>F9: the hit-box overlay on or off; returns the toast text, or null if the scene has no hit boxes.</summary>
    string? ToggleHitBoxes() => null;

    /// <summary>F10: load the asset packs again (after editing art); returns the toast text, or null if the scene uses no packs.</summary>
    string? ReloadPacks() => null;

    /// <summary>A notice to show when the window opens (a layer left out), or null.</summary>
    string? StartNotice => null;

    /// <summary>Short text for the window title (position, mode...).</summary>
    string Status { get; }

    /// <summary>True if the scene makes sound (see <see cref="RenderAudio"/>).</summary>
    bool HasAudio => false;

    /// <summary>Fills the samples for the logic step just taken (interleaved stereo, -1 to 1), in the original sound or the clean one (N10c), with the options' music and effects volumes (N21).</summary>
    void RenderAudio(Span<float> stereo, GameOptions options) { }

    /// <summary>Called at start-up and whenever an option changes.</summary>
    void ApplyOptions(GameOptions options) { }

    /// <summary>F6: switch between the native and the classic picture; returns a name for the toast, or null if the scene has only one.</summary>
    string? TogglePicture() => null;

    /// <summary>True while the native picture is shown, false for the classic one; null when the scene has only one (the menu).</summary>
    bool? NativePicture => null;

    /// <summary>Ctrl+S: save the running game to a slot (1-3); returns the toast text, or null if the scene cannot be saved.</summary>
    string? SaveState(int slot) => null;

    /// <summary>Ctrl+L: load a slot; returns the toast text, or null if the scene cannot load.</summary>
    string? LoadState(int slot) => null;

    /// <summary>A load is still running (a replay): the host shows <see cref="UpdateLoading"/> and does not step.</summary>
    bool IsLoading => false;

    /// <summary>The loading toast, or the load's result once it finished; null when nothing is loading.</summary>
    string? UpdateLoading() => null;

    /// <summary>True once after a load finished (the host restarts the sound quietly).</summary>
    bool TakeJustLoaded() => false;

    /// <summary>Backspace held (rewind): one step back instead of a step; false when there is nothing to go back to.</summary>
    bool StepBack() => false;

    /// <summary>Backspace released: true when the scene was rewound (the host restarts the sound quietly).</summary>
    bool EndRewind() => false;

    /// <summary>Starts a new game with the options' rules (wide gameplay switched, decision 0010) on <paramref name="startLevel"/> (N13 step 7); returns the toast text, or null if the scene has no game.</summary>
    string? NewGame(int startLevel) => null;

    /// <summary>N13 step 7: the level being played for real now (not the demo), or null; the host keeps the furthest (<see cref="GameProgress"/>).</summary>
    int? PlayingLevel => null;

    /// <summary>N13: a short notice from the last step (a checkpoint reached or returned to), once; null when none.</summary>
    string? TakeNotice() => null;

    /// <summary>N15: the scene the window switches to now (the first-run screen hands over to the game), once; null to stay.</summary>
    IScene? TakeNext() => null;
}

/// <summary>
/// Window, fixed-step loop and presentation. Lessons from the framework spike (decision 0002): our own step timing
/// (<see cref="FramePacer"/>: 60.0988 Hz from the clock, or one step per refresh on a 60/120 Hz screen, decision 0005)
/// with <c>IsFixedTimeStep = false</c>, drawing at the monitor's rate, no sleeping while unfocused, long stalls clamped;
/// the layout from <see cref="PictureFit"/> (decisions 0003, 0004).
/// </summary>
public sealed class NesHost : Microsoft.Xna.Framework.Game, IMenuHost
{
    private const int ScreenWidth = NativeRenderer.Width, ScreenHeight = NativeRenderer.Height;

    /// <summary>
    /// Lines shown. The last 5 lines (235-239) are the top of the level wrapping round (hardware behaviour a TV hides);
    /// cropping them is a deliberate liberty of this port (decided 2026-10-03); the option "show overscan" shows all 240.
    /// </summary>
    private const int CroppedHeight = 235;
    private int LevelLines => Options.ShowOverscan ? ScreenHeight : CroppedHeight;
    /// <summary>Lines shown with the space above when the option is on (the native picture only).</summary>
    private int ShownHeight => LevelLines + (Options.SpaceAbove && _scene.NativePicture == true ? NativeRenderer.SpaceAbove : 0);

    /// <summary>The enhancement options (all off unless the user switched them on).</summary>
    public static GameOptions Options { get; set; } = new();
    /// <summary>The keyboard and pad bindings (N8 step 5).</summary>
    public static Controls Controls { get; set; } = new();
    private string _toast = "";
    private double _toastUntil;
    private readonly FramePacer _pacer = new();

    private IScene _scene;
    private readonly GraphicsDeviceManager _graphics;
    private SpriteBatch _spriteBatch = null!;
    /// <summary>The scene's picture: 256 x 240 times the picture scale; re-made when the scale changes.</summary>
    private Texture2D? _frame;
    private int[] _rgb = [];
    private uint[] _texels = [];

    /// <summary>Automatic picture scale: the largest whole multiple that fits the window, up to this (or the art's own scale if higher).</summary>
    private const int AutoScaleCap = 4, MaxPictureScale = 8;
    private double _drawSeconds;
    private int _drawCalls;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastTime, _statsStart;
    private int _stepsThisWindow, _drawsThisWindow;
    private bool _vsync = true;
    private KeyboardState _previousKeys;

    /// <summary>Set to false (<c>--no-audio</c>) to run silent.</summary>
    public static bool AudioEnabled { get; set; } = true;

    private readonly AudioOutput? _audio;

    public NesHost(IScene scene, int initialScale = 3)
    {
        _scene = scene;
        if (AudioEnabled && scene.HasAudio)
        {
            // N22: with no usable sound device (no sound server on Linux, a WSL session whose sound dropped out) MonoGame
            // throws; the game then runs silent instead of stopping.
            try { _audio = new AudioOutput(); }
            catch (Microsoft.Xna.Framework.Audio.NoAudioHardwareException e) { RunLog.Write($"No sound: {e.Message} The game runs silent."); }
        }
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = WindowWidth(initialScale),
            PreferredBackBufferHeight = ShownHeight * initialScale,
            SynchronizeWithVerticalRetrace = true,
            HardwareModeSwitch = false,
        };
        IsFixedTimeStep = false;
        InactiveSleepTime = TimeSpan.Zero;
        IsMouseVisible = true;
        Window.AllowUserResizing = true;
        Window.Title = "Yo! Noid port (unofficial)";
        Window.ClientSizeChanged += OnClientSizeChanged;
        _scene.ApplyOptions(Options);
        _menu = new OptionsMenu(this);
    }

    private void Toast(string text, double seconds = 1.5)
    {
        _toast = text;
        _toastUntil = _clock.Elapsed.TotalSeconds + seconds;
    }

    private bool _startNoticeShown;

    /// <summary>The options menu (N8 step 6): Esc or the pad's Y; the game and its sound stand still while it is open.</summary>
    private readonly OptionsMenu _menu;
    /// <summary>After the menu closes the game's buttons count only once all are let go (the Enter or A that closed it is no Start or jump).</summary>
    private bool _waitForRelease;
    private PadState _previousPad = PadState.None;

    /// <summary>
    /// Changes an option (the menu and the F-keys): <paramref name="change"/> sets it; then the window keeps its whole
    /// scale for options that change the picture's shape, and the options are saved and applied.
    /// </summary>
    public void ChangeOption(MenuSetting setting, Action change)
    {
        int scale = WindowScale();
        change();
        if (setting is MenuSetting.Widescreen or MenuSetting.TvPixels or MenuSetting.Overscan or MenuSetting.SpaceAbove or MenuSetting.WideGameplay or MenuSetting.Style or MenuSetting.Rules) ResizeWindow(scale);
        Options.Save();
        // The sprite colours and the smoothed art are layers: the packs load again with the new look (the game goes on; its content is the same).
        string? reloaded = setting is MenuSetting.SpriteColours or MenuSetting.SmoothArt or MenuSetting.Style ? _scene.ReloadPacks() : null;
        if (setting is MenuSetting.Sound or MenuSetting.Style) _audio?.Restart();   // the new sound fades in (no click from the switch)
        _scene.ApplyOptions(Options);
        Present();
        if (setting == MenuSetting.PictureScale)
            Toast(Options.PictureScale == 0 ? $"PICTURE SCALE AUTO {_scene.PictureScale}X" : $"PICTURE SCALE {_scene.PictureScale}X");
        else if (setting == MenuSetting.SpriteColours)
            Toast(Options.SpriteColours != SpriteColours.Original && (reloaded == null || PackLoader.ColoursMissing)
                ? "SPRITE COLOURS: NO COLOUR LAYER - SEE LOG.TXT" : $"SPRITE COLOURS {Options.SpriteColours.ToString().ToUpperInvariant()}");
        else if (setting == MenuSetting.Sound)
            Toast(Options.Sound == SoundStyle.Clean ? "SOUND CLEAN STEREO" : "SOUND ORIGINAL");
        else if (setting == MenuSetting.SmoothArt)
            Toast(Options.SmoothArt && (reloaded == null || PackLoader.SmoothMissing)
                ? "SMOOTH ART: NO SMOOTH LAYER - SEE LOG.TXT" : $"SMOOTH ART {(Options.SmoothArt ? "ON" : "OFF")}");
        else if (setting == MenuSetting.Style)
            Toast(Options.IsModern ? "MODERN" : "RESET TO CLASSIC");   // N16 step 3: the Main page's presets
        else if (OptionToast(setting) is { } toast) Toast(toast);
    }

    private static string? OptionToast(MenuSetting setting)
    {
        (string name, bool on) = setting switch
        {
            MenuSetting.Widescreen => ("WIDESCREEN", Options.Widescreen),
            MenuSetting.SpaceAbove => ("SPACE ABOVE", Options.SpaceAbove),
            MenuSetting.TvPixels => ("TV PIXELS 8:7", Options.TvPixels),
            MenuSetting.FillWindow => ("FILL WINDOW", Options.FillWindow),
            MenuSetting.WholeFrameSprites => ("WHOLE FRAME SPRITES", Options.DrawWholeFrames),
            MenuSetting.NoFlicker => ("NO FLICKER", Options.NoFlicker),
            MenuSetting.Overscan => ("OVERSCAN", Options.ShowOverscan),
            MenuSetting.CutSprites => ("CUT SPRITES", Options.DrawCutSprites),
            MenuSetting.Rewind => ("REWIND", Options.Rewind),
            MenuSetting.DisplayLock => ("DISPLAY LOCK", Options.DisplayLock),
            MenuSetting.PauseOnFocusLoss => ("PAUSE ON FOCUS LOSS", Options.PauseOnFocusLoss),
            MenuSetting.WideGameplay => ("WIDE GAMEPLAY", Options.WideGameplay),
            _ => ("", false),
        };
        return name.Length == 0 ? null : $"{name} {(on ? "ON" : "OFF")}";
    }

    GameOptions IMenuHost.Options => Options;
    ControlTable IMenuHost.Controls => Controls.Table;
    public bool? NativePicture => _scene.NativePicture;
    public int ShownPictureScale => _scene.PictureScale;
    public bool HasSound => _audio != null;
    public float Volume => _audio?.Volume ?? 0;
    public bool Muted => _audio?.Muted ?? false;
    public int Slot { get => _slot; set => _slot = Math.Clamp(value, 1, SaveSlots.Count); }
    public string DescribeSlot(int slot) => SaveSlots.Describe(slot);

    public void TogglePicture()
    {
        if (_scene.TogglePicture() is not { } picture) return;
        Toast(picture);
        Present();
    }

    public void ChangeVolume(int steps)
    {
        if (_audio == null) return;
        _audio.ChangeVolume(0.1f * steps);
        Toast($"VOLUME {_audio.Volume * 100:F0}%");
    }

    public void ToggleMute()
    {
        if (_audio == null) return;
        _audio.ToggleMute();
        Toast(_audio.Muted ? "SOUND OFF" : $"SOUND ON {_audio.Volume * 100:F0}%");
    }

    public string? SaveState()
    {
        if (_scene.SaveState(_slot) is not { } saved) return null;
        Toast(saved, 2.5);
        Present();
        return saved;
    }

    public string? LoadState()
    {
        if (_scene.LoadState(_slot) is not { } loaded) return null;
        Toast(loaded, 3);
        return loaded;
    }

    public bool ControlsChanged() => Controls.Table.Save(Controls.PathToFile);

    void IMenuHost.NewGame(int startLevel)
    {
        if (_scene.NewGame(startLevel) is not { } started) return;
        _audio?.Restart();
        Toast(started, 3);
        Present();
    }

    public void Quit() => Exit();

    /// <summary>N13 step 7: the furthest level played on this PC (not read or written with <c>--classic</c>).</summary>
    private readonly GameProgress _progress = Options.Classic ? new GameProgress() : GameProgress.Load(GameProgress.PathToFile);

    public int FurthestLevel => _progress.Furthest;

    private void OpenMenu()
    {
        if (_rewinding)
        {
            _rewinding = false;
            _scene.EndRewind();
        }
        _menu.Model.Open();
        _audio?.Restart();   // the queued sound stops; it fades in again when the menu closes
        Present();
    }

    private void MenuClosed()
    {
        _audio?.Restart();
        _pacer.Reset();
        _waitForRelease = true;
        Present();
    }

    private void OnClientSizeChanged(object? sender, EventArgs e)
    {
        // In full screen (and while switching) the window's size is the screen's: it must not become the window size,
        // or F11 back would give a window as large as the screen (which looked like full screen staying on).
        if (_graphics.IsFullScreen || _switchingScreen) return;
        var bounds = Window.ClientBounds;
        if (bounds.Width > 0 && bounds.Height > 0 &&
            (bounds.Width != _graphics.PreferredBackBufferWidth || bounds.Height != _graphics.PreferredBackBufferHeight))
        {
            _graphics.PreferredBackBufferWidth = bounds.Width;
            _graphics.PreferredBackBufferHeight = bounds.Height;
            _graphics.ApplyChanges();
        }
    }

    protected override void LoadContent()
    {
        _spriteBatch = new SpriteBatch(GraphicsDevice);
        Present();
        _lastTime = _statsStart = _clock.Elapsed.TotalSeconds;
    }

    protected override void Update(GameTime gameTime)
    {
        var keys = Keyboard.GetState();
        // The game's buttons from the binding table, keyboard and pad together (N8 step 5).
        var held = Controls.Read(keys, out var padNotice);
        var pad = Controls.Pad;
        if (padNotice != null) Toast(padNotice, 2.5);
        double clock = _clock.Elapsed.TotalSeconds;
        if (_menu.IsOpen)
        {
            // The menu (N8 step 6); the window keys keep working, except while a key is being bound.
            if (!_menu.IsCapturing) HandleWindowKeys(keys);
            if (_menu.IsOpen) _menu.Update(keys, _previousKeys, pad, _previousPad, clock);
            if (!_menu.IsOpen) MenuClosed();
        }
        else
        {
            if ((keys.IsKeyDown(Keys.Escape) && _previousKeys.IsKeyUp(Keys.Escape))
                || (pad.IsDown(ControlTable.MenuButton) && !_previousPad.IsDown(ControlTable.MenuButton))) OpenMenu();
            HandleWindowKeys(keys);
        }
        if (_waitForRelease)
        {
            if (held == default) _waitForRelease = false;
            else held = default;
        }
        if (!_startNoticeShown)
        {
            _startNoticeShown = true;
            if (_scene.StartNotice is { } notice) Toast(notice, 8);
        }

        double now = _clock.Elapsed.TotalSeconds;
        double gap = now - _lastTime;
        if (gap > StallSeconds && _lastTime > 0) ReportStall("between frames (drawing to the window, waiting for the screen, or the system)", gap);
        _lastTime = now;
        if (_scene.IsLoading)
        {
            if (_scene.UpdateLoading() is { } loading) Toast(loading, 3);
            if (_scene.IsLoading)
            {
                // A save's input log is being replayed: the game stands still, the toast shows the progress.
                _pacer.Reset();
                Present();
                _previousKeys = keys;
                _previousPad = pad;
                base.Update(gameTime);
                return;
            }
        }
        if (_scene.TakeJustLoaded())
        {
            _audio?.Restart();
            _pacer.Reset();
            Present();
        }

        if (_menu.IsOpen)
        {
            _pacer.Reset();
            Present();   // the game stands still under the menu; the menu is drawn over its last picture
            _previousKeys = keys;
            _previousPad = pad;
            base.Update(gameTime);
            return;
        }

        if (Options.PauseOnFocusLoss && !IsActive)
        {
            _pacer.Reset();
            _previousKeys = keys;
            _previousPad = pad;
            base.Update(gameTime);
            return;   // the game and its sound stand still until the window is back in front
        }
        // Steps due now (decision 0005): one per refresh when locked to a 60/120 Hz screen, else the NES rate from the
        // clock; long stalls (window drags) are clamped instead of caught up.
        _pacer.Enabled = Options.DisplayLock;
        int due = _pacer.Advance(now, _vsync);

        var input = new HostInput(held.Left, held.Right, held.Up, held.Down, A: held.A, B: held.B, Start: held.Start, Select: held.Select);
        bool stepped = false;
        double stepStart = _clock.Elapsed.TotalSeconds;
        _stepsLast = 0;
        // Rewind (N8 step 4): while Backspace (pad: left trigger) is held each due step goes one step back, in silence.
        bool rewind = Options.Rewind && held.Rewind;
        if (rewind && !_rewinding)
        {
            _rewinding = true;
            _audio?.Restart();
        }
        else if (!rewind && _rewinding)
        {
            _rewinding = false;
            if (_scene.EndRewind())
            {
                _audio?.Restart();
                Toast("PLAY ON", 0.8);
            }
        }
        for (int i = 0; i < due && rewind; i++)
        {
            _stepsLast++;
            Toast(_scene.StepBack() ? "<< REWIND" : "<< REWIND - NO FURTHER BACK", 0.3);
            stepped = true;
        }
        for (int i = 0; i < due && !rewind; i++)
        {
            _stepsLast++;
            _scene.Step(input);
            if (_audio != null)
            {
                var batch = new float[2 * _audio.NextBatchSize(_pacer.StepRate)];
                _scene.RenderAudio(batch, Options);   // always rendered, so the hardware model stays in step even when a batch is dropped
                _audio.Submit(batch);
            }
            _stepsThisWindow++;
            stepped = true;
            if (_scene.PlayingLevel is int level && _progress.Reach(level) && !Options.Classic) _progress.Save(GameProgress.PathToFile);
            if (_scene.TakeNotice() is { } notice)
            {
                Toast(notice, 1.5);
                if (notice.StartsWith("BACK", StringComparison.Ordinal)) _audio?.Restart();   // the sound jumped to the snapshot's, as after a load
            }
            if (_scene.TakeNext() is { } next)
            {
                // N15: the first-run screen hands the window over to the game.
                _scene = next;
                _scene.ApplyOptions(Options);
                _startNoticeShown = false;
                _audio?.Restart();
                break;
            }
        }
        _logicLast = _clock.Elapsed.TotalSeconds - stepStart;
        _pictureLast = _uploadLast = 0;
        if (stepped) Present();
        double busy = _clock.Elapsed.TotalSeconds - now;
        if (busy > StallSeconds) ReportStall("inside one update", busy);

        _previousKeys = keys;
        _previousPad = pad;
        base.Update(gameTime);
    }

    /// <summary>Backspace was held on the last update (rewinding).</summary>
    private bool _rewinding;

    /// <summary>The save slot Ctrl+S and Ctrl+L use (Ctrl+1/2/3 pick it).</summary>
    private int _slot = 1;

    /// <summary>Save states (decision 0008): Ctrl+1/2/3 pick the slot, Ctrl+S saves, Ctrl+L loads.</summary>
    private void HandleSaveKeys(KeyboardState keys)
    {
        bool Pressed(Keys key) => keys.IsKeyDown(key) && _previousKeys.IsKeyUp(key);
        for (int s = 1; s <= SaveSlots.Count; s++)
            if (Pressed(Keys.D0 + s))
            {
                _slot = s;
                Toast($"SLOT {s} - {SaveSlots.Describe(s)}", 2.5);
                Present();
            }
        if (Pressed(Keys.S)) SaveState();
        if (Pressed(Keys.L) && LoadState() != null && _menu.IsOpen)
        {
            _menu.Model.Close();   // the loaded game (or the replay's progress) shows at once
            MenuClosed();
        }
    }

    /// <summary>The window's own keys (they work with the menu open too); options go through <see cref="ChangeOption"/> like the menu's.</summary>
    private void HandleWindowKeys(KeyboardState keys)
    {
        bool Pressed(Keys key) => keys.IsKeyDown(key) && _previousKeys.IsKeyUp(key);
        void Flip(Keys key, MenuSetting setting, Func<bool> get, Action<bool> set)
        {
            if (Pressed(key)) ChangeOption(setting, () => set(!get()));
        }
        bool ctrl = keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);
        if (ctrl) HandleSaveKeys(keys);
        for (int s = 1; s <= 4; s++)
        {
            if (!ctrl && Pressed(Keys.D0 + s))
            {
                _graphics.PreferredBackBufferWidth = WindowWidth(s);
                _graphics.PreferredBackBufferHeight = ShownHeight * s;
                _graphics.ApplyChanges();
            }
        }
        if (Pressed(Keys.M)) ToggleMute();
        if (Pressed(Keys.OemMinus)) ChangeVolume(-1);
        if (Pressed(Keys.OemPlus)) ChangeVolume(1);
        var o = Options;
        Flip(Keys.F1, MenuSetting.Widescreen, () => o.Widescreen, v => o.Widescreen = v);
        Flip(Keys.F2, MenuSetting.NoFlicker, () => o.NoFlicker, v => o.NoFlicker = v);
        Flip(Keys.F3, MenuSetting.Overscan, () => o.ShowOverscan, v => o.ShowOverscan = v);
        Flip(Keys.F4, MenuSetting.PauseOnFocusLoss, () => o.PauseOnFocusLoss, v => o.PauseOnFocusLoss = v);
        Flip(Keys.F5, MenuSetting.CutSprites, () => o.DrawCutSprites, v => o.DrawCutSprites = v);
        if (Pressed(Keys.F6)) TogglePicture();
        Flip(Keys.F7, MenuSetting.WholeFrameSprites, () => o.WholeFrameSprites, v => o.WholeFrameSprites = v);
        if (Pressed(Keys.F8) && keys.IsKeyDown(Keys.LeftShift)) ChangeOption(MenuSetting.FillWindow, () => o.FillWindow = !o.FillWindow);
        else if (Pressed(Keys.F8))
        {
            int next = (Array.IndexOf(MenuModel.PictureScales, o.PictureScale) + 1) % MenuModel.PictureScales.Length;
            ChangeOption(MenuSetting.PictureScale, () => o.PictureScale = MenuModel.PictureScales[next]);
        }
        if (Pressed(Keys.F9) && _scene.ToggleHitBoxes() is { } hitBoxes)
        {
            Toast(hitBoxes);
            Present();
        }
        if (Pressed(Keys.F10) && _scene.ReloadPacks() is { } reloaded)
        {
            Toast(reloaded);
            Present();
        }
        if (Pressed(Keys.F11)) ToggleFullScreen();
        Flip(Keys.F12, MenuSetting.TvPixels, () => o.TvPixels, v => o.TvPixels = v);
        if (!ctrl && Pressed(Keys.L)) ChangeOption(MenuSetting.DisplayLock, () => o.DisplayLock = !o.DisplayLock);
        if (Pressed(Keys.V))
        {
            _vsync = !_vsync;
            _graphics.SynchronizeWithVerticalRetrace = _vsync;
            _graphics.ApplyChanges();
        }
    }

    private double PixelShape => Options.TvPixels ? PictureFit.TvPixelShape : 1;
    private ScaleMode Mode => Options.FillWindow ? ScaleMode.Fill : ScaleMode.Whole;
    private const int MaxMargin = NativeRenderer.MaxMargin;

    /// <summary>The window's layout for the current options, at most <paramref name="maxMargin"/> per side, with the picture scale given (0 = the options' choice).</summary>
    private PictureLayout Layout(int maxMargin, int pictureScale = 0, int lines = 0)
    {
        var viewport = GraphicsDevice.Viewport;
        // Wide gameplay (decision 0010): the side areas are play space, always shown whole whatever the window's shape.
        return PictureFit.Fit(viewport.Width, viewport.Height, lines > 0 ? lines : ShownHeight, PixelShape, Mode, maxMargin,
            pictureScale != 0 ? pictureScale : Options.PictureScale, AutoScaleCap, _scene.ArtScale, fullMargin: Options.WideGameplay);
    }

    /// <summary>Window width for a whole scale: the picture (with full widescreen margins when on) and the pixel shape.</summary>
    private int WindowWidth(int scale) =>
        (int)Math.Round((ScreenWidth + (Options.ShowSides ? 2 * MaxMargin : 0)) * scale * PixelShape);

    /// <summary>The whole scale the window is at now (from its height).</summary>
    private int WindowScale() => Math.Max(1, _graphics.PreferredBackBufferHeight / ShownHeight);

    /// <summary>Gives a window (not full screen) the size of <paramref name="scale"/> for the current options.</summary>
    private void ResizeWindow(int scale)
    {
        if (_graphics.IsFullScreen) return;
        _graphics.PreferredBackBufferWidth = WindowWidth(scale);
        _graphics.PreferredBackBufferHeight = ShownHeight * scale;
        _graphics.ApplyChanges();
    }

    private bool _switchingScreen;
    private int _windowedWidth, _windowedHeight;

    /// <summary>F11: full screen (borderless, the screen's size) and back to the window size it had before.</summary>
    private void ToggleFullScreen()
    {
        _switchingScreen = true;
        try
        {
            if (!_graphics.IsFullScreen)
            {
                (_windowedWidth, _windowedHeight) = (_graphics.PreferredBackBufferWidth, _graphics.PreferredBackBufferHeight);
                var screen = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
                _graphics.PreferredBackBufferWidth = screen.Width;
                _graphics.PreferredBackBufferHeight = screen.Height;
                _graphics.IsFullScreen = true;
            }
            else
            {
                _graphics.IsFullScreen = false;
                _graphics.PreferredBackBufferWidth = _windowedWidth > 0 ? _windowedWidth : WindowWidth(3);
                _graphics.PreferredBackBufferHeight = _windowedHeight > 0 ? _windowedHeight : ShownHeight * 3;
            }
            _graphics.ApplyChanges();
        }
        finally { _switchingScreen = false; }
        Present();
    }

    /// <summary>The margin, scale and game lines of the texture last uploaded (what <see cref="Draw"/> shows).</summary>
    private int _frameMargin, _frameScale = 1, _frameLines = CroppedHeight;

    private void Present()
    {
        // Ask the scene for what the window wants, then lay out what it actually draws (a scene may draw only 256 wide or at 1x).
        var wanted = Layout(Options.ShowSides ? MaxMargin : 0);
        _scene.RequestMargin(wanted.Margin);
        _scene.RequestPictureScale(wanted.PictureScale);
        _scene.RequestTop(Options.SpaceAbove ? NativeRenderer.SpaceAbove : 0);
        int scale = _scene.PictureScale, margin = _scene.PictureMargin;
        int width = (ScreenWidth + 2 * margin) * scale, height = (ScreenHeight + _scene.PictureTop) * scale;
        (_frameMargin, _frameScale, _frameLines) = (margin, scale, LevelLines + _scene.PictureTop);
        if (_frame == null || _frame.Width != width || _frame.Height != height)
        {
            _frame?.Dispose();
            _frame = new Texture2D(GraphicsDevice, width, height, false, SurfaceFormat.Color);
            _rgb = new int[width * height];
            _texels = new uint[width * height];
        }
        double start = _clock.Elapsed.TotalSeconds;
        _scene.Draw(_rgb);
        _pictureLast = _clock.Elapsed.TotalSeconds - start;
        _drawSeconds += _pictureLast;
        _drawCalls++;
        start = _clock.Elapsed.TotalSeconds;
        if (_menu.IsOpen) _menu.Draw(_rgb, width, margin * scale, scale, _frameLines);
        if (_clock.Elapsed.TotalSeconds < _toastUntil) TinyFont.Draw(_rgb, width, margin * scale + 4, 4, _toast, scale: scale);
        for (int i = 0; i < _rgb.Length; i++)
        {
            int c = _rgb[i];
            _texels[i] = 0xFF000000u | (uint)((c & 0xFF) << 16) | (uint)(c & 0xFF00) | (uint)((c >> 16) & 0xFF);   // MonoGame Color is R,G,B,A in memory
        }
        _frame.SetData(_texels);
        _uploadLast = _clock.Elapsed.TotalSeconds - start;
    }

    /// <summary>A frame longer than this is reported on the console with where the time went (finding freezes).</summary>
    private const double StallSeconds = 0.1;
    private double _logicLast, _pictureLast, _uploadLast;
    private int _stepsLast;
    private readonly int[] _gcSeen = new int[3];

    private void ReportStall(string where, double seconds)
    {
        var gc = new int[3];
        for (int g = 0; g < 3; g++)
        {
            gc[g] = GC.CollectionCount(g) - _gcSeen[g];
            _gcSeen[g] = GC.CollectionCount(g);
        }
        Console.Error.WriteLine($"[{_clock.Elapsed:mm\\:ss\\.f}] stall of {seconds * 1000:F0} ms {where}; last update: logic {_logicLast * 1000:F1} ms ({_stepsLast} steps), "
            + $"picture {_pictureLast * 1000:F1} ms, upload {_uploadLast * 1000:F1} ms; garbage collections since last report {gc[0]}/{gc[1]}/{gc[2]}; "
            + $"window {(IsActive ? "in front" : "in the background")}; {_scene.Status}");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _audio?.Dispose();
            _frame?.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>For the title: "locked to 60.00 Hz" (screen rate) or "free" with the measured screen rate.</summary>
    private string Pacing()
    {
        double refresh = _pacer.RefreshSeconds > 0 ? 1 / _pacer.RefreshSeconds : 0;
        if (_pacer.Locked) return $"(locked to {refresh:F2} Hz screen)";
        return refresh > 0 ? $"(free; screen {refresh:F1} Hz{(Options.DisplayLock ? "" : ", lock off")})" : "(free)";
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.Black);
        // The layout for the texture last uploaded; if the window got narrower since, its middle is shown.
        var layout = Layout(_frameMargin, _frameScale, _frameLines);
        int pictureScale = _frameScale, cut = (_frameMargin - layout.Margin) * pictureScale;
        var target = new Rectangle(layout.TargetX, layout.TargetY, layout.TargetWidth, layout.TargetHeight);
        var source = new Rectangle(cut, 0, layout.GameWidth * pictureScale, _frameLines * pictureScale);
        // Hard edges when the window shows whole picture pixels; otherwise smooth (sharp: the picture is drawn at least as large as shown where possible).
        _spriteBatch.Begin(samplerState: layout.PointSampling ? SamplerState.PointClamp : SamplerState.LinearClamp);
        _spriteBatch.Draw(_frame!, target, source, Color.White);
        _spriteBatch.End();
        double scale = layout.TargetHeight / (double)_frameLines;

        _drawsThisWindow++;
        double now = _clock.Elapsed.TotalSeconds, span = now - _statsStart;
        if (span >= 3.0)
        {
            double pictureMs = _drawCalls > 0 ? _drawSeconds / _drawCalls * 1000 : 0;
            Window.Title = $"Yo! Noid port | logic {_stepsThisWindow / span:F2} Hz {Pacing()} | draw {_drawsThisWindow / span:F0} fps | {scale:0.##}x{(_frameMargin > 0 ? $" wide {256 + 2 * _frameMargin}" : "")} | picture {pictureScale}x {pictureMs:F1} ms | {_scene.Status}";
            _stepsThisWindow = _drawsThisWindow = _drawCalls = 0;
            _drawSeconds = 0;
            _statsStart = now;
        }
        base.Draw(gameTime);
    }
}

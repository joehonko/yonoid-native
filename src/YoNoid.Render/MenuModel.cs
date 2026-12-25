using YoNoid.Core.Game;

namespace YoNoid.Render;

/// <summary>The menu's pages (N8 step 6; N13 step 2 split the game page into gameplay, saves and advanced).</summary>
public enum MenuPage { Main, Picture, Sound, Controls, Gameplay, Saves, Advanced }

/// <summary>What the menu is moved with: fixed keys and pad buttons (never the binding table, so bad bindings cannot lock it).</summary>
public enum MenuKey { Up, Down, Left, Right, Confirm, Back }

/// <summary>The settings the menu changes; most live in <see cref="GameOptions"/>, the rest in the window.</summary>
public enum MenuSetting
{
    Widescreen, TvPixels, FillWindow, PictureScale, WholeFrameSprites, SpriteColours, SmoothArt, NoFlicker, Overscan,
    CutSprites, Rewind, DisplayLock, PauseOnFocusLoss, Sound, SoundVolumes, WideGameplay, SpaceAbove,
    /// <summary>N16 step 3: a preset (MODERN, or the picture and sound part of RESET TO CLASSIC), several settings at once.</summary>
    Style,
    /// <summary>N13 step 4: the Gameplay page applied its rules (wide gameplay, checkpoints, timer) before a new game.</summary>
    Rules,
}

/// <summary>Which column of the controls page is chosen: the keyboard's or the pad's.</summary>
public enum ControlColumn { Keyboard, Pad }

/// <summary>
/// What the menu needs from the window. <see cref="ChangeOption"/> runs the change itself, so the window can note what
/// it needs before (the window size) and save, apply and resize after; the F-keys go through the same path.
/// </summary>
public interface IMenuHost
{
    GameOptions Options { get; }
    ControlTable Controls { get; }
    void ChangeOption(MenuSetting setting, Action change);
    /// <summary>True for the native picture, false for the classic one; null when there is only one (F6).</summary>
    bool? NativePicture { get; }
    /// <summary>The picture scale drawn now (for "AUTO 3X").</summary>
    int ShownPictureScale { get; }
    bool HasSound { get; }
    float Volume { get; }
    bool Muted { get; }
    void TogglePicture();
    /// <summary>Volume up (+1) or down (-1) by 10%.</summary>
    void ChangeVolume(int steps);
    void ToggleMute();
    int Slot { get; set; }
    string DescribeSlot(int slot);
    /// <summary>Saves to / loads from <see cref="Slot"/>; the result text, or null when the game cannot be saved/loaded.</summary>
    string? SaveState();
    string? LoadState();
    /// <summary>The binding table changed: write <c>controls.txt</c>; false if it could not be written.</summary>
    bool ControlsChanged();
    /// <summary>Starts a new game with the options' rules (after the wide gameplay option changed: a run never mixes rules), on <paramref name="startLevel"/> (N13 step 7).</summary>
    void NewGame(int startLevel);
    /// <summary>N13 step 7: the furthest level played on this PC (<see cref="GameProgress"/>); START AT LEVEL offers 1 to it.</summary>
    int FurthestLevel { get; }
    void Quit();
}

/// <summary>One line of a page as the window draws it. Controls rows fill <see cref="Keys"/> and <see cref="Pad"/> instead of <see cref="Value"/>.</summary>
public sealed record MenuRow(string Label, string Value = "", bool Enabled = true, string? Keys = null, string? Pad = null, bool Beta = false);

/// <summary>
/// The options menu's model (N8 step 6), framework-free so the tests reach it: pages, the chosen entry, changing values
/// (through <see cref="IMenuHost"/>) and rebinding the controls ("press a key or button"). The window reads keys and
/// the pad, feeds them in and draws <see cref="Rows"/>.
/// </summary>
public sealed class MenuModel
{
    private sealed record Entry(string Label, Func<string>? Value = null, Action<int>? Change = null, Action? Confirm = null,
        Func<bool>? Enabled = null, ControlAction? Action = null, bool Beta = false);

    private readonly IMenuHost _host;
    private readonly Dictionary<MenuPage, Entry[]> _pages;

    /// <summary>Picture scales the menu and F8 step through (0 = automatic).</summary>
    public static readonly int[] PictureScales = [0, 1, 2, 3, 4, 6, 8];

    public MenuModel(IMenuHost host)
    {
        _host = host;
        var o = host.Options;
        Entry Toggle(string label, MenuSetting setting, Func<bool> get, Action<bool> set, Func<bool>? enabled = null) =>
            new(label, () => get() ? "ON" : "OFF", _ => host.ChangeOption(setting, () => set(!get())), null, enabled);
        Entry Mix(string label, Func<int> get, Action<int> set) =>
            new(label, () => $"{get()}%", d => host.ChangeOption(MenuSetting.SoundVolumes, () => set(Math.Clamp(get() + 10 * d, 0, 100))), Enabled: () => host.HasSound);
        Entry Back() => new("BACK", Confirm: GoBack);
        _pages = new()
        {
            [MenuPage.Main] =
            [
                new("RESUME", Confirm: Close),
                // N16 step 3: the two presets (they replace N13's STYLE): everything as the release, or the proven extras.
                new(ModernLabel, () => o.IsModern ? "ON" : "", Confirm: () => { host.ChangeOption(MenuSetting.Style, o.SetModern); Message = "MODERN: WIDESCREEN, NO FLICKER, CLEAN STEREO, NATURAL COLOURS"; }),
                new(ClassicLabel, () => o.IsClassic ? "ON" : "", Confirm: ResetClassic),
                new("PICTURE", Confirm: () => Enter(MenuPage.Picture)),
                new("SOUND", Confirm: () => Enter(MenuPage.Sound)),
                new("CONTROLS", Confirm: () => Enter(MenuPage.Controls)),
                new("GAMEPLAY", Confirm: () => Enter(MenuPage.Gameplay)),
                new("SAVES", Confirm: () => Enter(MenuPage.Saves)),
                new("ADVANCED", Confirm: () => Enter(MenuPage.Advanced)),
                new("QUIT", Confirm: host.Quit),
            ],
            [MenuPage.Picture] =
            [
                Toggle("WIDESCREEN", MenuSetting.Widescreen, () => o.Widescreen, v => o.Widescreen = v),
                Toggle("SPACE ABOVE", MenuSetting.SpaceAbove, () => o.SpaceAbove, v => o.SpaceAbove = v),   // N18, decision 0014
                Toggle("TV PIXELS 8:7", MenuSetting.TvPixels, () => o.TvPixels, v => o.TvPixels = v),
                Toggle("FILL WINDOW", MenuSetting.FillWindow, () => o.FillWindow, v => o.FillWindow = v),
                new("PICTURE SCALE", () => o.PictureScale == 0 ? $"AUTO {host.ShownPictureScale}X" : $"{o.PictureScale}X", ChangeScale),
                new("SPRITE COLOURS", () => o.SpriteColours.ToString().ToUpperInvariant(),
                    d => host.ChangeOption(MenuSetting.SpriteColours, () => o.SpriteColours = (SpriteColours)(((int)o.SpriteColours + d + 3) % 3))),   // N16 step 4 marked it BETA; out of beta 2026-12-10 (user)
                .. (Labs.Enabled ? new[] { Toggle("SMOOTH ART", MenuSetting.SmoothArt, () => o.SmoothArt, v => o.SmoothArt = v) } : []),   // N16: labs only
                Toggle("NO FLICKER", MenuSetting.NoFlicker, () => o.NoFlicker, v => o.NoFlicker = v),
                Back(),
            ],
            // N13 step 2: the technical entries, out of the way of the everyday ones.
            [MenuPage.Advanced] =
            [
                new("PICTURE", () => host.NativePicture == false ? "CLASSIC" : "NATIVE",
                    _ => host.TogglePicture(), Enabled: () => host.NativePicture != null),
                // The sprite colours and the smoothed art need whole-frame sprites: on (and fixed) while they are.
                Toggle("WHOLE-FRAME SPRITES", MenuSetting.WholeFrameSprites, () => o.DrawWholeFrames, v => o.WholeFrameSprites = v,
                    () => o.SpriteColours == SpriteColours.Original && !o.SmoothArt),
                Toggle("OVERSCAN", MenuSetting.Overscan, () => o.ShowOverscan, v => o.ShowOverscan = v),
                Toggle("CUT SPRITES", MenuSetting.CutSprites, () => o.DrawCutSprites, v => o.DrawCutSprites = v),
                Toggle("DISPLAY LOCK", MenuSetting.DisplayLock, () => o.DisplayLock, v => o.DisplayLock = v),
                Back(),
            ],
            [MenuPage.Sound] =
            [
                new("VOLUME", () => $"{host.Volume * 100:F0}%", host.ChangeVolume,
                    Enabled: () => host.HasSound),
                new("SOUND", () => host.Muted ? "OFF" : "ON", _ => host.ToggleMute(), Enabled: () => host.HasSound),
                Mix("MUSIC", () => o.MusicVolume, v => o.MusicVolume = v),
                Mix("EFFECTS", () => o.EffectsVolume, v => o.EffectsVolume = v),
                new("SYNTH", () => o.Sound == SoundStyle.Clean ? "CLEAN STEREO" : "ORIGINAL",
                    _ => host.ChangeOption(MenuSetting.Sound, () => o.Sound = o.Sound == SoundStyle.Clean ? SoundStyle.Original : SoundStyle.Clean),
                    Enabled: () => host.HasSound),
                Back(),
            ],
            [MenuPage.Controls] =
            [
                .. ControlTable.Actions.Select(a => new Entry(ActionName(a), Confirm: () => StartCapture(a), Action: a)),
                new("RESET TO DEFAULTS", Confirm: ResetControls),
                Back(),
            ],
            // Everything that changes the original's game (N13 steps 2 and 4): the entries change waiting values (marked
            // with *), APPLY starts a new game with them, leaving the page puts them back.
            [MenuPage.Gameplay] =
            [
                new(WideLabel, () => Pending(_pending.WideGameplay ? "ON" : "OFF", _pending.WideGameplay != o.WideGameplay),
                    _ => _pending = _pending with { WideGameplay = !_pending.WideGameplay }) { Beta = true },
                new(TimerLabel, () => Pending(_pending.Timer.ToString().ToUpperInvariant(), _pending.Timer != o.Timer),
                    d => _pending = _pending with { Timer = (Core.Game.TimerRule)(((int)_pending.Timer + d + 3) % 3) }),
                // N18 (decision 0014): how many tries a game has.
                new(LivesLabel, () => Pending(LivesText(_pending.Lives), _pending.Lives != o.Lives),
                    d => _pending = _pending with { Lives = (LivesRule)(((int)_pending.Lives + d + 4) % 4) }),
                new(CheckpointsLabel, () => Pending(_pending.Checkpoints ? "ON" : "OFF", _pending.Checkpoints != o.Checkpoints),
                    _ => _pending = _pending with { Checkpoints = !_pending.Checkpoints }) { Beta = true },
                // N13 step 7: where the new game starts, among the levels reached on this PC (1 = the original's start).
                new(StartLabel, () => Pending(_startAt.ToString(System.Globalization.CultureInfo.InvariantCulture) + (host.FurthestLevel > 1 ? $" OF {host.FurthestLevel}" : ""), _startAt != 1),
                    d => _startAt = (_startAt - 1 + d + Math.Max(1, host.FurthestLevel)) % Math.Max(1, host.FurthestLevel) + 1),
                new(ApplyLabel, Confirm: ApplyRules, Enabled: () => Waiting),
                Back(),
            ],
            [MenuPage.Saves] =
            [
                new("SLOT", () => host.Slot.ToString(System.Globalization.CultureInfo.InvariantCulture), d => host.Slot = (host.Slot - 1 + d + 3) % 3 + 1),
                new("SAVE", Confirm: () => Message = host.SaveState() ?? "THIS GAME CANNOT BE SAVED"),
                new("LOAD", Confirm: Load),
                Toggle("REWIND", MenuSetting.Rewind, () => o.Rewind, v => o.Rewind = v),
                Toggle("PAUSE ON FOCUS LOSS", MenuSetting.PauseOnFocusLoss, () => o.PauseOnFocusLoss, v => o.PauseOnFocusLoss = v),
                Back(),
            ],
        };
    }

    /// <summary>
    /// One plain line per entry saying what it does (N13 step 2), shown under the page; by page and label, since a
    /// label can stand on two pages (PICTURE, SOUND). The controls page's actions share <see cref="RebindExplanation"/>.
    /// At most <see cref="ExplanationLength"/> characters the menu font has (A-Z, 0-9, space and % : - . / &lt; &gt; + ( ) ? ! ,).
    /// </summary>
    public static readonly IReadOnlyDictionary<(MenuPage Page, string Label), string> Explanations = new Dictionary<(MenuPage, string), string>
    {
        [(MenuPage.Main, "RESUME")] = "BACK TO THE GAME",
        [(MenuPage.Main, ModernLabel)] = "WIDESCREEN, NO FLICKER, STEREO, NATURAL COLOURS - NO BETA",
        [(MenuPage.Main, ClassicLabel)] = "ALL AS THE NES GAME - KEEPS CONTROLS, VOLUME AND WINDOW",
        [(MenuPage.Main, "PICTURE")] = Labs.Enabled ? "SCREEN SHAPE, SIZE, COLOURS AND SMOOTHER ART" : "SCREEN SHAPE, SIZE AND COLOURS",
        [(MenuPage.Main, "SOUND")] = "VOLUME AND HOW THE MUSIC SOUNDS",
        [(MenuPage.Main, "CONTROLS")] = "CHANGE THE KEYS AND PAD BUTTONS",
        [(MenuPage.Main, "GAMEPLAY")] = "CHANGES TO THE GAME ITSELF - EACH STARTS A NEW GAME",
        [(MenuPage.Main, "SAVES")] = "SAVE AND LOAD THE GAME, REWIND",
        [(MenuPage.Main, "ADVANCED")] = "TECHNICAL PICTURE AND TIMING SETTINGS",
        [(MenuPage.Main, "QUIT")] = "CLOSE THE GAME",
        [(MenuPage.Picture, "WIDESCREEN")] = "SHOW MORE OF THE LEVEL AT THE SIDES (PICTURE ONLY)",
        [(MenuPage.Picture, "SPACE ABOVE")] = "MORE PICTURE OVER THE LEVEL, TO SEE NOID UP THERE",
        [(MenuPage.Picture, "TV PIXELS 8:7")] = "WIDER PIXELS, AS AN OLD TV SHOWED THE GAME",
        [(MenuPage.Picture, "FILL WINDOW")] = "STRETCH THE PICTURE TO FILL THE WHOLE WINDOW",
        [(MenuPage.Picture, "PICTURE SCALE")] = "HOW BIG A GAME PIXEL IS - AUTO FITS THE WINDOW",
        [(MenuPage.Picture, "SPRITE COLOURS")] = "NATURAL OR SHADED COLOURS FOR NOID AND THE ENEMIES",
#if YONOID_LABS
        [(MenuPage.Picture, "SMOOTH ART")] = "SOFTER, ROUNDED EDGES ON EVERY PICTURE",
#endif
        [(MenuPage.Picture, "NO FLICKER")] = "SHOW EVERY SPRITE AT ONCE, WITHOUT THE NES FLICKER",
        [(MenuPage.Sound, "VOLUME")] = "LOUDER OR QUIETER (ALSO THE - AND + KEYS)",
        [(MenuPage.Sound, "SOUND")] = "SOUND ON OR OFF (ALSO THE M KEY)",
        [(MenuPage.Sound, "MUSIC")] = "HOW LOUD THE SONGS ARE",
        [(MenuPage.Sound, "EFFECTS")] = "HOW LOUD JUMPS, HITS AND OTHER SOUNDS ARE",
        [(MenuPage.Sound, "SYNTH")] = "THE NES SOUND, OR A CLEANER SOUND IN STEREO",
        [(MenuPage.Controls, "RESET TO DEFAULTS")] = "EVERY KEY AND BUTTON BACK AS IT WAS AT FIRST",
        [(MenuPage.Gameplay, WideLabel)] = "BETA: ENEMIES APPEAR AND ACT BEYOND THE SIDES OF THE SCREEN",
        [(MenuPage.Gameplay, TimerLabel)] = "SLOW: TWICE THE TIME. OFF: TIME NEVER RUNS OUT",
        [(MenuPage.Gameplay, LivesLabel)] = "TRIES IN A GAME: 3 AS THE ORIGINAL, 5, 9 OR NO LIMIT",
        [(MenuPage.Gameplay, CheckpointsLabel)] = "BETA: A LOST LIFE RESTARTS AT THE LAST RESTART POINT PASSED",
        [(MenuPage.Gameplay, StartLabel)] = "A NEW GAME STARTS ON THIS LEVEL (ONES REACHED ON THIS PC)",
        [(MenuPage.Gameplay, ApplyLabel)] = "START A NEW GAME WITH THESE RULES AND THIS LEVEL",
        [(MenuPage.Saves, "SLOT")] = "WHICH OF THE 3 SAVE SLOTS TO USE (ALSO CTRL+1/2/3)",
        [(MenuPage.Saves, "SAVE")] = "SAVE THE GAME AS IT IS NOW (ALSO CTRL+S)",
        [(MenuPage.Saves, "LOAD")] = "GO BACK TO THE SAVED GAME (ALSO CTRL+L)",
        [(MenuPage.Saves, "REWIND")] = "HOLD BACKSPACE OR LT TO RUN BACK UP TO 10 SECONDS",
        [(MenuPage.Saves, "PAUSE ON FOCUS LOSS")] = "STOP THE GAME WHILE ANOTHER WINDOW IS IN FRONT",
        [(MenuPage.Advanced, "PICTURE")] = "NATIVE: THE NEW RENDERER. CLASSIC: THE NES CHIP MODEL",
        [(MenuPage.Advanced, "WHOLE-FRAME SPRITES")] = "DRAW EACH CHARACTER AS ONE PICTURE (NEEDED FOR NEW ART)",
        [(MenuPage.Advanced, "OVERSCAN")] = "SHOW THE EDGE LINES AN OLD TV HID",
        [(MenuPage.Advanced, "CUT SPRITES")] = "DRAW THE SPRITE PARTS THE NES HID AT THE TOP EDGE",
        [(MenuPage.Advanced, "DISPLAY LOCK")] = "ONE STEP PER SCREEN REFRESH - SMOOTHER, 0.16% SLOWER",
    };

    /// <summary>The explanation of every action row on the controls page.</summary>
    public const string RebindExplanation = "ENTER, THEN PRESS THE NEW KEY OR BUTTON FOR THIS ACTION";
    /// <summary>Why whole-frame sprites cannot be switched off while the sprite colours or the smoothed art are on.</summary>
    public const string WholeFramesFixed = Labs.Enabled ? "ALWAYS ON WHILE SPRITE COLOURS OR SMOOTH ART ARE ON" : "ALWAYS ON WHILE SPRITE COLOURS ARE ON";
    /// <summary>The longest explanation the menu shows in one line.</summary>
    public const int ExplanationLength = 62;

    /// <summary>What the chosen entry does, in one plain line (N13 step 2); empty for BACK.</summary>
    public string Explain
    {
        get
        {
            var entry = _pages[Page][Selected];
            if (entry.Action != null) return RebindExplanation;
            if (entry.Label == "BACK") return Page == MenuPage.Main ? "" : "BACK TO THE OPTIONS";
            if (entry.Label == "WHOLE-FRAME SPRITES" && entry.Enabled?.Invoke() == false) return WholeFramesFixed;
            return Explanations.TryGetValue((Page, entry.Label), out var text) ? text : "";
        }
    }

    /// <summary>Every page's labels (for the tests: each entry has an explanation).</summary>
    public IEnumerable<(MenuPage Page, string Label, bool IsAction)> AllEntries =>
        _pages.SelectMany(p => p.Value.Select(e => (p.Key, e.Label, e.Action != null)));

    private const string WideLabel = "WIDE GAMEPLAY", TimerLabel = "TIMER", LivesLabel = "LIVES", CheckpointsLabel = "CHECKPOINTS", StartLabel = "START AT LEVEL",
        ApplyLabel = "APPLY: NEW GAME";

    private static string LivesText(LivesRule rule) => rule.Text().ToUpperInvariant();

    /// <summary>N16 step 3: the Main page's presets.</summary>
    public const string ModernLabel = "MODERN", ClassicLabel = "RESET TO CLASSIC";

    /// <summary>The entry waiting for its second press (RESET TO CLASSIC), or null; any other key clears it.</summary>
    private string? _armed;

    /// <summary>
    /// N16 step 3: everything back to the released game (<see cref="GameOptions.ResetClassic"/>). The first press asks for
    /// a second; when rules were on, they go off with a new game (a run never mixes rules), as APPLY does.
    /// </summary>
    private void ResetClassic()
    {
        var o = _host.Options;
        if (o.IsClassic) { Message = "ALREADY AS THE NES GAME"; return; }
        bool rules = !o.Rules.IsOriginal;
        if (_armed != ClassicLabel)
        {
            _armed = ClassicLabel;
            Message = rules ? "PRESS AGAIN TO RESET - STARTS A NEW GAME" : "PRESS AGAIN TO RESET TO CLASSIC";
            return;
        }
        _armed = null;
        var kept = o.Rules;
        _host.ChangeOption(MenuSetting.Style, () =>
        {
            o.ResetClassic();
            (o.WideGameplay, o.Checkpoints, o.Timer, o.Lives) = (kept.WideGameplay, kept.Checkpoints, kept.Timer, kept.Lives);   // the rules go below, with their new game
        });
        if (!rules) { Message = "RESET TO CLASSIC"; return; }
        _host.ChangeOption(MenuSetting.Rules, () => (o.WideGameplay, o.Checkpoints, o.Timer, o.Lives) = (false, false, Core.Game.TimerRule.Original, LivesRule.Original));
        _host.NewGame(1);
        Message = null;
        Close();
    }

    /// <summary>The rules chosen on the Gameplay page, not applied yet (set from the options on entering the page).</summary>
    private Core.Game.GameRules _pending;

    /// <summary>N13 step 7: the level the next new game starts on, chosen on the Gameplay page (1 on entering it).</summary>
    private int _startAt = 1;

    /// <summary>The Gameplay page holds rules changes not applied yet.</summary>
    public bool RulesWaiting => _pending != _host.Options.Rules;

    /// <summary>The Gameplay page holds something to apply: rules changes or a start level other than 1.</summary>
    public bool Waiting => RulesWaiting || _startAt != 1;

    private static string Pending(string value, bool changed) => changed ? value + " *" : value;

    /// <summary>
    /// The rules change the original's game (decisions 0010, 0012) and a run never mixes them: applying writes the
    /// waiting values to the options, starts a new game and closes the menu.
    /// </summary>
    private void ApplyRules()
    {
        if (!Waiting) return;
        var rules = _pending;
        if (RulesWaiting)
            _host.ChangeOption(MenuSetting.Rules, () =>
            {
                _host.Options.WideGameplay = rules.WideGameplay;
                _host.Options.Checkpoints = rules.Checkpoints;
                _host.Options.Timer = rules.Timer;
                _host.Options.Lives = rules.Lives;
            });
        _host.NewGame(_startAt);
        _startAt = 1;
        Message = null;
        Close();
    }

    public bool IsOpen { get; private set; }
    public MenuPage Page { get; private set; }
    public int Selected { get; private set; }
    public ControlColumn Column { get; private set; }
    /// <summary>The action waiting for a key or button ("press a key or button"), or null.</summary>
    public ControlAction? Capturing { get; private set; }
    /// <summary>A line of feedback under the page (saved, refused key...), or null.</summary>
    public string? Message { get; private set; }

    public string Title => Page == MenuPage.Main ? "OPTIONS" : Page.ToString().ToUpperInvariant();

    public IReadOnlyList<MenuRow> Rows => _pages[Page].Select(RowOf).ToList();

    /// <summary>The help line for the page now.</summary>
    public string Help => Capturing is { } a
        ? $"PRESS A {(Column == ControlColumn.Keyboard ? "KEY" : "PAD BUTTON")} FOR {ActionName(a)} - ESC OR Y CANCELS"
        : Page == MenuPage.Controls ? "LEFT/RIGHT KEYBOARD OR PAD  ENTER/A CHANGE  BKSP/B BACK"
        : Page == MenuPage.Saves && _pages[Page][Selected].Label is "SLOT" or "SAVE" or "LOAD" ? $"SLOT {_host.Slot}: {_host.DescribeSlot(_host.Slot)}"
        : Page == MenuPage.Gameplay ? (Waiting ? "* WAITS FOR APPLY - BKSP/B BACK PUTS IT BACK" : "LEFT/RIGHT CHANGE  THEN APPLY: NEW GAME  BKSP/B BACK")
        : "ENTER/A CHOOSE  LEFT/RIGHT CHANGE  BKSP/B BACK  ESC/Y CLOSE";

    private MenuRow RowOf(Entry e)
    {
        bool enabled = e.Enabled?.Invoke() ?? true;
        if (e.Action is { } a)
            return new MenuRow(e.Label, Enabled: enabled, Keys: KeysText(_host.Controls.Keys(a)), Pad: PadText(_host.Controls.Pad(a)));
        return new MenuRow(e.Label, e.Value?.Invoke() ?? "", enabled, Beta: e.Beta);
    }

    public void Open()
    {
        IsOpen = true;
        Page = MenuPage.Main;
        Selected = 0;
        Capturing = null;
        Message = null;
        (_pending, _startAt) = (_host.Options.Rules, 1);
    }

    public void Close()
    {
        IsOpen = false;
        Capturing = null;
    }

    private void Enter(MenuPage page)
    {
        Page = page;
        Selected = 0;
        Column = ControlColumn.Keyboard;
        Message = null;
        if (page == MenuPage.Gameplay) (_pending, _startAt) = (_host.Options.Rules, 1);
    }

    /// <summary>Back one page; on the main page the menu closes. Leaving the Gameplay page drops the changes not applied.</summary>
    public void GoBack()
    {
        if (Page == MenuPage.Main) { Close(); return; }
        var from = Page;
        bool dropped = from == MenuPage.Gameplay && Waiting;
        Enter(MenuPage.Main);
        Selected = Array.FindIndex(_pages[MenuPage.Main], e => e.Label == from.ToString().ToUpperInvariant());
        if (dropped) Message = "GAMEPLAY NOT CHANGED";
        (_pending, _startAt) = (_host.Options.Rules, 1);
    }

    public void Press(MenuKey key)
    {
        if (!IsOpen || Capturing != null) return;
        var entries = _pages[Page];
        var entry = entries[Selected];
        bool enabled = entry.Enabled?.Invoke() ?? true;
        if (key != MenuKey.Confirm && _armed != null) { _armed = null; Message = null; }   // N16: a second press must come next
        switch (key)
        {
            case MenuKey.Up: Selected = (Selected - 1 + entries.Length) % entries.Length; break;
            case MenuKey.Down: Selected = (Selected + 1) % entries.Length; break;
            case MenuKey.Left or MenuKey.Right:
                int d = key == MenuKey.Left ? -1 : 1;
                if (entry.Action != null) Column = Column == ControlColumn.Keyboard ? ControlColumn.Pad : ControlColumn.Keyboard;
                else if (enabled) entry.Change?.Invoke(d);
                break;
            case MenuKey.Confirm:
                if (!enabled) break;
                if (entry.Confirm != null) entry.Confirm();
                else entry.Change?.Invoke(1);
                break;
            case MenuKey.Back: GoBack(); break;
        }
    }

    private void ChangeScale(int d)
    {
        int i = Array.IndexOf(PictureScales, _host.Options.PictureScale);
        if (i < 0) i = 0;
        i = (i + d + PictureScales.Length) % PictureScales.Length;
        _host.ChangeOption(MenuSetting.PictureScale, () => _host.Options.PictureScale = PictureScales[i]);
    }

    private void Load()
    {
        string? result = _host.LoadState();
        Message = result ?? "THIS GAME CANNOT BE LOADED";
        if (result != null) Close();   // the loaded game (or the replay's progress) shows at once
    }

    private void StartCapture(ControlAction action)
    {
        Capturing = action;
        Message = null;
    }

    /// <summary>Esc or the pad's Y while waiting: nothing changes.</summary>
    public void CancelCapture()
    {
        if (Capturing != null) Message = "NOT CHANGED";
        Capturing = null;
    }

    /// <summary>
    /// A key pressed while waiting (MonoGame <c>Keys</c> name). In the keyboard column it becomes the action's only key
    /// and is taken from any other action that had it; keys the window keeps (<see cref="ControlTable.IsReserved"/>)
    /// are refused and the menu keeps waiting. In the pad column a key does nothing (Esc cancels, done by the window).
    /// </summary>
    public void CaptureKey(string key)
    {
        if (Capturing is not { } action || Column != ControlColumn.Keyboard) return;
        if (ControlTable.IsReserved(key)) { Message = $"{KeyName(key)} IS KEPT FOR THE WINDOW - TRY ANOTHER"; return; }
        var table = _host.Controls;
        string? from = null;
        foreach (var other in ControlTable.Actions)
            if (other != action && table.Keys(other).Contains(key, StringComparer.OrdinalIgnoreCase))
            {
                table.SetKeys(other, table.Keys(other).Where(k => !k.Equals(key, StringComparison.OrdinalIgnoreCase)).ToList());
                from = ActionName(other);
            }
        table.SetKeys(action, [key]);
        Finish(action, KeyName(key), from);
    }

    /// <summary>A pad input pressed while waiting, like <see cref="CaptureKey"/> for the pad column (Y, the menu button, cancels).</summary>
    public void CapturePad(PadButton button)
    {
        if (Capturing is not { } action || Column != ControlColumn.Pad) return;
        if (ControlTable.IsReservedPad(button)) { CancelCapture(); return; }
        var table = _host.Controls;
        string? from = null;
        foreach (var other in ControlTable.Actions)
            if (other != action && table.Pad(other).Contains(button))
            {
                table.SetPad(other, table.Pad(other).Where(b => b != button).ToList());
                from = ActionName(other);
            }
        table.SetPad(action, [button]);
        Finish(action, PadName(button), from);
    }

    private void Finish(ControlAction action, string name, string? from)
    {
        Capturing = null;
        bool written = _host.ControlsChanged();
        Message = !written ? "CONTROLS.TXT COULD NOT BE WRITTEN"
            : from != null ? $"{ActionName(action)}: {name} (TAKEN FROM {from})" : $"{ActionName(action)}: {name}";
    }

    private void ResetControls()
    {
        var defaults = ControlTable.Defaults();
        foreach (var a in ControlTable.Actions)
        {
            _host.Controls.SetKeys(a, defaults.Keys(a));
            _host.Controls.SetPad(a, defaults.Pad(a));
        }
        Message = _host.ControlsChanged() ? "CONTROLS RESET TO DEFAULTS" : "CONTROLS.TXT COULD NOT BE WRITTEN";
    }

    public static string ActionName(ControlAction a) => a switch
    {
        ControlAction.A => "A JUMP",
        ControlAction.B => "B YO-YO",
        _ => a.ToString().ToUpperInvariant(),
    };

    private static string KeysText(IReadOnlyList<string> keys) => keys.Count == 0 ? "NONE" : string.Join('/', keys.Select(KeyName));
    /// <summary>The pad inputs of an action; the D-pad and left stick the same way show as one ("D/LS-LEFT").</summary>
    public static string PadText(IReadOnlyList<PadButton> pad)
    {
        if (pad.Count == 0) return "NONE";
        var names = new List<string>();
        foreach (var b in pad)
        {
            if (b is >= PadButton.LeftStickUp and <= PadButton.LeftStickRight && pad.Contains(b - PadButton.LeftStickUp + PadButton.DPadUp)) continue;
            if (b is >= PadButton.DPadUp and <= PadButton.DPadRight && pad.Contains(b - PadButton.DPadUp + PadButton.LeftStickUp))
                names.Add("D/LS" + PadName(b)[1..]);
            else names.Add(PadName(b));
        }
        return string.Join('/', names);
    }

    /// <summary>A short name for a key on the menu: "RSHIFT", "BKSP"; others upper case, numbers without the D.</summary>
    public static string KeyName(string key) => key switch
    {
        "RightShift" => "RSHIFT", "LeftShift" => "LSHIFT", "RightAlt" => "RALT", "LeftAlt" => "LALT",
        "Back" => "BKSP", "Escape" => "ESC", "LeftControl" => "LCTRL", "RightControl" => "RCTRL",
        _ when key.Length == 2 && key[0] == 'D' && char.IsAsciiDigit(key[1]) => key[1..],
        _ when key.StartsWith("NumPad", StringComparison.Ordinal) => "NUM" + key[6..],
        _ when key.StartsWith("Oem", StringComparison.Ordinal) => key[3..].ToUpperInvariant(),
        _ => key.ToUpperInvariant(),
    };

    /// <summary>A short name for a pad input on the menu: "D-UP", "LS-UP", "LT", "RB".</summary>
    public static string PadName(PadButton b) => b switch
    {
        PadButton.DPadUp => "D-UP", PadButton.DPadDown => "D-DOWN", PadButton.DPadLeft => "D-LEFT", PadButton.DPadRight => "D-RIGHT",
        PadButton.LeftShoulder => "LB", PadButton.RightShoulder => "RB", PadButton.LeftTrigger => "LT", PadButton.RightTrigger => "RT",
        PadButton.LeftStickPress => "LS-PRESS", PadButton.RightStickPress => "RS-PRESS",
        PadButton.LeftStickUp => "LS-UP", PadButton.LeftStickDown => "LS-DOWN", PadButton.LeftStickLeft => "LS-LEFT", PadButton.LeftStickRight => "LS-RIGHT",
        PadButton.RightStickUp => "RS-UP", PadButton.RightStickDown => "RS-DOWN", PadButton.RightStickLeft => "RS-LEFT", PadButton.RightStickRight => "RS-RIGHT",
        _ => b.ToString().ToUpperInvariant(),
    };
}

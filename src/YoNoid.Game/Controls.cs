using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using YoNoid.Render;

namespace YoNoid.Game;

/// <summary>
/// The controls in the window (N8 step 5): the binding table (<see cref="ControlTable"/>, kept in
/// <c>%APPDATA%\YoNoid\controls.txt</c>) read against the keyboard and the first connected pad, which can be plugged in
/// or out at any time. The options menu (step 6) rebinds it.
/// </summary>
public sealed class Controls
{
    public static string PathToFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "YoNoid", "controls.txt");

    private ControlTable _table = ControlTable.Defaults();
    /// <summary>Each bound key name resolved to MonoGame's key once (names it does not know are never held).</summary>
    private readonly Dictionary<string, Keys?> _resolved = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<string, bool> _keyDown;
    private KeyboardState _keys;
    private int _padIndex = -1;

    /// <summary>The pad as last read (PadState.None when none is connected); the options menu reads it directly.</summary>
    public PadState Pad { get; private set; } = PadState.None;

    public Controls() => _keyDown = KeyDown;

    public ControlTable Table
    {
        get => _table;
        set { _table = value; _resolved.Clear(); }
    }

    /// <summary>The table from the file (defaults if missing or unreadable; <c>--classic</c> keeps it: controls are not a departure from the original).</summary>
    public static Controls Load() => new() { Table = ControlTable.Load(PathToFile) };

    private bool KeyDown(string name)
    {
        if (!_resolved.TryGetValue(name, out var key))
            _resolved[name] = key = Enum.TryParse<Keys>(name, true, out var k) && Enum.IsDefined(k) ? k : null;
        return key is { } held && _keys.IsKeyDown(held);
    }

    /// <summary>
    /// What is held now. <paramref name="padNotice"/> is set when the pad in use changed (plugged in or out), for a toast.
    /// </summary>
    public ControlInput Read(KeyboardState keys, out string? padNotice)
    {
        _keys = keys;
        var pad = Pad = ReadPad(out padNotice);
        return _table.Read(_keyDown, pad);
    }

    private PadState ReadPad(out string? notice)
    {
        notice = null;
        int found = -1;
        GamePadState state = default;
        int count = Math.Min(GamePad.MaximumGamePadCount, 4);
        // The pad already in use first, so a second pad plugged in does not take over.
        if (_padIndex >= 0 && (state = GamePad.GetState(_padIndex, GamePadDeadZone.None, GamePadDeadZone.None)).IsConnected) found = _padIndex;
        for (int i = 0; i < count && found < 0; i++)
            if ((state = GamePad.GetState(i, GamePadDeadZone.None, GamePadDeadZone.None)).IsConnected) found = i;
        if (found != _padIndex)
        {
            notice = found >= 0 ? $"PAD CONNECTED - {PadName(found)}" : "PAD DISCONNECTED";
            _padIndex = found;
        }
        if (found < 0) return PadState.None;
        return new PadState(true, ButtonsOf(state), state.ThumbSticks.Left.X, state.ThumbSticks.Left.Y,
            state.ThumbSticks.Right.X, state.ThumbSticks.Right.Y, state.Triggers.Left, state.Triggers.Right);
    }

    private static string PadName(int index)
    {
        string name = GamePad.GetCapabilities(index).DisplayName ?? "";
        name = name.Trim().ToUpperInvariant();
        return name.Length == 0 ? $"PAD {index + 1}" : name.Length > 24 ? name[..24] : name;
    }

    private static PadButtons ButtonsOf(GamePadState s)
    {
        var b = PadButtons.None;
        if (s.DPad.Up == ButtonState.Pressed) b |= PadButtons.DPadUp;
        if (s.DPad.Down == ButtonState.Pressed) b |= PadButtons.DPadDown;
        if (s.DPad.Left == ButtonState.Pressed) b |= PadButtons.DPadLeft;
        if (s.DPad.Right == ButtonState.Pressed) b |= PadButtons.DPadRight;
        if (s.Buttons.A == ButtonState.Pressed) b |= PadButtons.A;
        if (s.Buttons.B == ButtonState.Pressed) b |= PadButtons.B;
        if (s.Buttons.X == ButtonState.Pressed) b |= PadButtons.X;
        if (s.Buttons.Y == ButtonState.Pressed) b |= PadButtons.Y;
        if (s.Buttons.Start == ButtonState.Pressed) b |= PadButtons.Start;
        if (s.Buttons.Back == ButtonState.Pressed) b |= PadButtons.Back;
        if (s.Buttons.LeftShoulder == ButtonState.Pressed) b |= PadButtons.LeftShoulder;
        if (s.Buttons.RightShoulder == ButtonState.Pressed) b |= PadButtons.RightShoulder;
        if (s.Buttons.LeftStick == ButtonState.Pressed) b |= PadButtons.LeftStickPress;
        if (s.Buttons.RightStick == ButtonState.Pressed) b |= PadButtons.RightStickPress;
        return b;
    }
}

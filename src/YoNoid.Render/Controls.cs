using System.Globalization;

namespace YoNoid.Render;

/// <summary>What a binding drives: the 8 NES buttons and the player tools (N8 step 5).</summary>
public enum ControlAction { Up, Down, Left, Right, A, B, Select, Start, Rewind }

/// <summary>
/// Pad inputs a binding can name: the buttons, and the sticks and triggers read as buttons (a stick direction past the
/// dead zone, a trigger past <see cref="PadState.TriggerThreshold"/>). Names as on an Xbox pad.
/// </summary>
public enum PadButton
{
    DPadUp, DPadDown, DPadLeft, DPadRight,
    A, B, X, Y, Start, Back, LeftShoulder, RightShoulder, LeftStickPress, RightStickPress,
    LeftStickUp, LeftStickDown, LeftStickLeft, LeftStickRight,
    RightStickUp, RightStickDown, RightStickLeft, RightStickRight,
    LeftTrigger, RightTrigger,
}

/// <summary>The pad's digital buttons as flags (what <see cref="PadState.Buttons"/> holds).</summary>
[Flags]
public enum PadButtons
{
    None = 0,
    DPadUp = 1 << 0, DPadDown = 1 << 1, DPadLeft = 1 << 2, DPadRight = 1 << 3,
    A = 1 << 4, B = 1 << 5, X = 1 << 6, Y = 1 << 7, Start = 1 << 8, Back = 1 << 9,
    LeftShoulder = 1 << 10, RightShoulder = 1 << 11, LeftStickPress = 1 << 12, RightStickPress = 1 << 13,
}

/// <summary>
/// One reading of a pad, framework-free (the window fills it from MonoGame's <c>GamePadState</c> read without a dead
/// zone). Sticks -1..1 with up positive, triggers 0..1.
/// </summary>
public readonly record struct PadState(bool Connected, PadButtons Buttons = PadButtons.None,
    float LeftX = 0, float LeftY = 0, float RightX = 0, float RightY = 0, float LeftTrigger = 0, float RightTrigger = 0)
{
    /// <summary>A stick nearer the middle than this (of full tilt) counts as centred.</summary>
    public const float StickDeadZone = 0.35f;
    /// <summary>A trigger counts as held from this far in.</summary>
    public const float TriggerThreshold = 0.5f;
    /// <summary>
    /// Past the dead zone a stick gives 8 directions: a direction counts when its part of the tilt is at least this
    /// share of the whole (sin 22.5 degrees), so diagonals take the 45 degrees around them.
    /// </summary>
    private const float DirectionShare = 0.3827f;

    public static readonly PadState None = new(false);

    public bool IsDown(PadButton button)
    {
        if (!Connected) return false;
        return button switch
        {
            PadButton.LeftStickUp => Stick(LeftX, LeftY, 0, 1),
            PadButton.LeftStickDown => Stick(LeftX, LeftY, 0, -1),
            PadButton.LeftStickLeft => Stick(LeftX, LeftY, -1, 0),
            PadButton.LeftStickRight => Stick(LeftX, LeftY, 1, 0),
            PadButton.RightStickUp => Stick(RightX, RightY, 0, 1),
            PadButton.RightStickDown => Stick(RightX, RightY, 0, -1),
            PadButton.RightStickLeft => Stick(RightX, RightY, -1, 0),
            PadButton.RightStickRight => Stick(RightX, RightY, 1, 0),
            PadButton.LeftTrigger => LeftTrigger >= TriggerThreshold,
            PadButton.RightTrigger => RightTrigger >= TriggerThreshold,
            _ => (Buttons & (PadButtons)(1 << (int)button)) != 0,   // DPadUp..RightStickPress share their order with the flags
        };
    }

    private static bool Stick(float x, float y, int dx, int dy)
    {
        float length = MathF.Sqrt(x * x + y * y);
        if (length < StickDeadZone) return false;
        float along = dx != 0 ? x * dx : y * dy;
        return along >= DirectionShare * length;
    }
}

/// <summary>What the bindings say is held this step (keyboard and pad together).</summary>
public readonly record struct ControlInput(bool Up, bool Down, bool Left, bool Right, bool A, bool B, bool Select, bool Start, bool Rewind);

/// <summary>
/// The binding table (N8 step 5): for each <see cref="ControlAction"/> the keys (by MonoGame <c>Keys</c> name, checked
/// by the window) and the pad inputs that drive it; several per action, keyboard and pad at the same time. Kept in
/// <c>%APPDATA%\YoNoid\controls.txt</c> as key=value lines (<c>key.a=X</c>, <c>pad.b=X|B</c>); a missing or unreadable
/// file gives the defaults, a missing line keeps that action's default, an empty value leaves it unbound. Keys the
/// window uses for itself (<see cref="IsReserved"/>) are never bound. Framework-free so the tests reach it.
/// </summary>
public sealed class ControlTable
{
    public static readonly ControlAction[] Actions = Enum.GetValues<ControlAction>();

    private readonly List<string>[] _keys = new List<string>[Actions.Length];
    private readonly List<PadButton>[] _pad = new List<PadButton>[Actions.Length];

    public ControlTable()
    {
        for (int i = 0; i < Actions.Length; i++) { _keys[i] = []; _pad[i] = []; }
    }

    public IReadOnlyList<string> Keys(ControlAction action) => _keys[(int)action];
    public IReadOnlyList<PadButton> Pad(ControlAction action) => _pad[(int)action];

    /// <summary>Replaces an action's keys; reserved and repeated names are left out. Returns false if any was left out.</summary>
    public bool SetKeys(ControlAction action, IEnumerable<string> keys)
    {
        var list = _keys[(int)action];
        list.Clear();
        bool all = true;
        foreach (var raw in keys)
        {
            var key = raw.Trim();
            if (key.Length == 0) continue;
            if (IsReserved(key) || list.Contains(key, StringComparer.OrdinalIgnoreCase)) { all = false; continue; }
            list.Add(key);
        }
        return all;
    }

    /// <summary>Replaces an action's pad inputs; the menu button (<see cref="IsReservedPad"/>) and repeats are left out. Returns false if any was left out.</summary>
    public bool SetPad(ControlAction action, IEnumerable<PadButton> buttons)
    {
        var list = _pad[(int)action];
        list.Clear();
        bool all = true;
        foreach (var b in buttons)
        {
            if (IsReservedPad(b) || list.Contains(b)) { all = false; continue; }
            list.Add(b);
        }
        return all;
    }

    /// <summary>The pad button that opens and closes the options menu (N8 step 6), never bound: Y.</summary>
    public const PadButton MenuButton = PadButton.Y;

    public static bool IsReservedPad(PadButton button) => button == MenuButton;

    /// <summary>
    /// Keys the window keeps for itself, never bound: Esc, F1-F24, both Ctrl keys (save states), 1-4 (window size),
    /// L (display lock), V (vsync), M, - and + (sound). Left Shift stays free (it only matters together with F8).
    /// </summary>
    public static bool IsReserved(string key)
    {
        string k = key.Trim();
        if (k.Length >= 2 && (k[0] == 'F' || k[0] == 'f') && int.TryParse(k.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int f) && f is >= 1 and <= 24)
            return true;
        return ReservedKeys.Contains(k);
    }

    private static readonly HashSet<string> ReservedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Escape", "LeftControl", "RightControl", "D1", "D2", "D3", "D4", "L", "V", "M", "OemMinus", "OemPlus",
    };

    /// <summary>The table as the game ships it: the keyboard as before N8, the pad as an Xbox pad is usually played.</summary>
    public static ControlTable Defaults()
    {
        var t = new ControlTable();
        t.SetKeys(ControlAction.Up, ["Up"]);
        t.SetKeys(ControlAction.Down, ["Down"]);
        t.SetKeys(ControlAction.Left, ["Left"]);
        t.SetKeys(ControlAction.Right, ["Right"]);
        t.SetKeys(ControlAction.A, ["X"]);
        t.SetKeys(ControlAction.B, ["Z"]);
        t.SetKeys(ControlAction.Select, ["RightShift"]);
        t.SetKeys(ControlAction.Start, ["Enter"]);
        t.SetKeys(ControlAction.Rewind, ["Back"]);
        t.SetPad(ControlAction.Up, [PadButton.DPadUp, PadButton.LeftStickUp]);
        t.SetPad(ControlAction.Down, [PadButton.DPadDown, PadButton.LeftStickDown]);
        t.SetPad(ControlAction.Left, [PadButton.DPadLeft, PadButton.LeftStickLeft]);
        t.SetPad(ControlAction.Right, [PadButton.DPadRight, PadButton.LeftStickRight]);
        t.SetPad(ControlAction.A, [PadButton.A]);
        t.SetPad(ControlAction.B, [PadButton.X, PadButton.B]);
        t.SetPad(ControlAction.Select, [PadButton.Back]);
        t.SetPad(ControlAction.Start, [PadButton.Start]);
        t.SetPad(ControlAction.Rewind, [PadButton.LeftTrigger]);
        return t;
    }

    private static string Name(ControlAction action) => action.ToString().ToLowerInvariant();

    /// <summary>Reads key=value lines over the defaults; lines it does not understand are skipped.</summary>
    public static ControlTable Parse(IEnumerable<string> lines)
    {
        var t = Defaults();
        foreach (var line in lines)
        {
            var parts = line.Split('=', 2);
            if (parts.Length != 2) continue;
            var name = parts[0].Trim().ToLowerInvariant().Split('.', 2);
            if (name.Length != 2) continue;
            var action = Actions.FirstOrDefault(a => Name(a) == name[1], (ControlAction)(-1));
            if (action < 0) continue;
            var values = parts[1].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (name[0] == "key") t.SetKeys(action, values);
            else if (name[0] == "pad")
                t.SetPad(action, values.Select(v => Enum.TryParse<PadButton>(v, true, out var b) && Enum.IsDefined(b) ? b : (PadButton?)null)
                    .Where(b => b != null).Select(b => b!.Value));
        }
        return t;
    }

    public IEnumerable<string> ToLines()
    {
        foreach (var a in Actions) yield return $"key.{Name(a)}={string.Join('|', Keys(a))}";
        foreach (var a in Actions) yield return $"pad.{Name(a)}={string.Join('|', Pad(a))}";
    }

    /// <summary>The table from a file; the defaults if it is missing or unreadable.</summary>
    public static ControlTable Load(string path)
    {
        try { return Parse(File.ReadAllLines(path)); }
        catch (Exception) { return Defaults(); }
    }

    /// <summary>Writes the table (a file next to it first, then moved over); false if it could not be written.</summary>
    public bool Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllLines(path + ".new", ToLines());
            File.Move(path + ".new", path, overwrite: true);
            return true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>What is held: an action is held when any of its keys (<paramref name="keyDown"/> by name) or pad inputs is.</summary>
    public ControlInput Read(Func<string, bool> keyDown, PadState pad)
    {
        bool Held(ControlAction a)
        {
            foreach (var k in _keys[(int)a]) if (keyDown(k)) return true;
            foreach (var b in _pad[(int)a]) if (pad.IsDown(b)) return true;
            return false;
        }
        return new ControlInput(Held(ControlAction.Up), Held(ControlAction.Down), Held(ControlAction.Left), Held(ControlAction.Right),
            Held(ControlAction.A), Held(ControlAction.B), Held(ControlAction.Select), Held(ControlAction.Start), Held(ControlAction.Rewind));
    }
}

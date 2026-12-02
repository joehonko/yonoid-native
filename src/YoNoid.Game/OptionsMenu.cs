using Microsoft.Xna.Framework.Input;
using YoNoid.Render;

namespace YoNoid.Game;

/// <summary>
/// The options menu in the window (N8 step 6): reads the keyboard and the pad into the framework-free
/// <see cref="MenuModel"/> and draws it over the picture with <see cref="TinyFont"/>. Moved with fixed keys (arrows,
/// Enter or Space, Backspace, Esc) and pad buttons (D-pad or left stick, A or Start, B, Y), never the binding table,
/// so bad bindings cannot lock the player out.
/// </summary>
public sealed class OptionsMenu
{
    public MenuModel Model { get; }

    public OptionsMenu(IMenuHost host) => Model = new MenuModel(host);

    public bool IsOpen => Model.IsOpen;
    public bool IsCapturing => Model.Capturing != null;

    /// <summary>Holding a direction repeats it after this long, then at this rate.</summary>
    private const double RepeatDelay = 0.4, RepeatEvery = 0.09;
    private readonly Dictionary<MenuKey, double> _nextRepeat = [];

    /// <summary>One window update while the menu is open (Esc and the pad's Y close it, or cancel a rebinding).</summary>
    public void Update(KeyboardState keys, KeyboardState previous, PadState pad, PadState previousPad, double now)
    {
        bool Pressed(Keys k) => keys.IsKeyDown(k) && previous.IsKeyUp(k);
        bool PadPressed(PadButton b) => pad.IsDown(b) && !previousPad.IsDown(b);
        if (Model.Capturing != null)
        {
            // Only presses that start now count, so the Enter or A that began the rebinding is not taken.
            if (Pressed(Keys.Escape)) { Model.CancelCapture(); return; }
            foreach (var k in keys.GetPressedKeys())
                if (k != Keys.None && previous.IsKeyUp(k)) Model.CaptureKey(k.ToString());
            foreach (var b in Enum.GetValues<PadButton>())
                if (Model.Capturing != null && PadPressed(b)) Model.CapturePad(b);
            _nextRepeat.Clear();
            return;
        }
        if (Pressed(Keys.Escape) || PadPressed(ControlTable.MenuButton)) { Model.Close(); return; }
        Repeat(MenuKey.Up, keys.IsKeyDown(Keys.Up) || pad.IsDown(PadButton.DPadUp) || pad.IsDown(PadButton.LeftStickUp), now);
        Repeat(MenuKey.Down, keys.IsKeyDown(Keys.Down) || pad.IsDown(PadButton.DPadDown) || pad.IsDown(PadButton.LeftStickDown), now);
        Repeat(MenuKey.Left, keys.IsKeyDown(Keys.Left) || pad.IsDown(PadButton.DPadLeft) || pad.IsDown(PadButton.LeftStickLeft), now);
        Repeat(MenuKey.Right, keys.IsKeyDown(Keys.Right) || pad.IsDown(PadButton.DPadRight) || pad.IsDown(PadButton.LeftStickRight), now);
        if (Pressed(Keys.Enter) || Pressed(Keys.Space) || PadPressed(PadButton.A) || PadPressed(PadButton.Start)) Model.Press(MenuKey.Confirm);
        else if (Pressed(Keys.Back) || PadPressed(PadButton.B)) Model.Press(MenuKey.Back);
    }

    private void Repeat(MenuKey key, bool held, double now)
    {
        if (!held) { _nextRepeat.Remove(key); return; }
        if (!_nextRepeat.TryGetValue(key, out double next))
        {
            _nextRepeat[key] = now + RepeatDelay;
            Model.Press(key);
        }
        else if (now >= next)
        {
            _nextRepeat[key] = Math.Max(next + RepeatEvery, now);
            Model.Press(key);
        }
    }

    private const int Normal = 0xFFFFFF, Chosen = 0xFFD040, Disabled = 0x707070, Note = 0x90E890, Faint = 0xB0B0B0, BetaTag = 0xFF9040;
    /// <summary>Game pixels per font pixel for titles and entries (the toast and help lines use 1).</summary>
    private const int Big = 2;
    private const int RowsTop = 32, RowHeight = 14;

    /// <summary>
    /// Draws the menu over a picture of <paramref name="stride"/> picture pixels a line: the picture dimmed, then the
    /// page in the middle 256 game pixels (from <paramref name="left"/> picture pixels), <paramref name="scale"/>
    /// picture pixels per game pixel, <paramref name="shownHeight"/> game lines visible.
    /// </summary>
    public void Draw(int[] rgb, int stride, int left, int scale, int shownHeight)
    {
        for (int i = 0; i < rgb.Length; i++) rgb[i] = (rgb[i] >> 2) & 0x3F3F3F;   // a quarter as bright
        void Text(int x, int y, string text, int colour, int size) =>
            TinyFont.DrawAt(rgb, stride, left + x * scale, y * scale, 0, 0, text, colour, size * scale);

        var m = Model;
        string title = m.Title;
        Text((256 - TinyFont.Width(title) * Big) / 2, 10, title, Normal, Big);
        var rows = m.Rows;
        bool controls = m.Page == MenuPage.Controls;
        if (controls)
        {
            Text(70, RowsTop - 8, "KEYBOARD", m.Column == ControlColumn.Keyboard ? Chosen : Faint, 1);
            Text(144, RowsTop - 8, "PAD", m.Column == ControlColumn.Pad ? Chosen : Faint, 1);
        }
        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            int y = RowsTop + r * RowHeight;
            bool selected = r == m.Selected;
            int colour = !row.Enabled ? Disabled : selected ? Chosen : Normal;
            if (selected) Text(4, y, ">", Chosen, Big);
            if (row.Keys != null)
            {
                bool waiting = selected && m.Capturing != null;
                string keys = waiting && m.Column == ControlColumn.Keyboard ? "PRESS" : Cut(row.Keys, 9);
                string pad = waiting && m.Column == ControlColumn.Pad ? "PRESS" : Cut(row.Pad ?? "", 14);
                Text(12, y, row.Label, selected ? Normal : colour, Big);
                Text(70, y, keys, selected && m.Column == ControlColumn.Keyboard ? Chosen : Normal, Big);
                Text(144, y, pad, selected && m.Column == ControlColumn.Pad ? Chosen : Normal, Big);
            }
            else
            {
                Text(14, y, row.Label, colour, Big);
                // N16 step 4: a small BETA tag after the label of an entry that may still change.
                if (row.Beta) Text(14 + row.Label.Length * 4 * Big + 3, y + 3, "BETA", BetaTag, 1);
                if (row.Value.Length > 0) Text(174, y, Cut(row.Value, 10), colour, Big);
            }
        }
        if (m.Message is { } message) Text(6, RowsTop + rows.Count * RowHeight + 4, Cut(message, 62), Note, 1);
        // What the chosen entry does (N13 step 2), over the line of keys.
        Text(6, shownHeight - 22, Cut(m.Explain, MenuModel.ExplanationLength), Normal, 1);
        Text(6, shownHeight - 12, Cut(m.Help, 62), Faint, 1);
    }

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..length];
}

/// <summary>
/// <c>--dump-play out.png --menu page[:row]</c>: the menu drawn over the last picture (checking its look without a
/// window). Reads the real options and bindings, changes nothing.
/// </summary>
public sealed class MenuPreview(PlayScene scene) : IMenuHost
{
    public GameOptions Options => NesHost.Options;
    public ControlTable Controls => NesHost.Controls.Table;
    public void ChangeOption(MenuSetting setting, Action change) { }
    public bool? NativePicture => scene.NativePicture;
    public int ShownPictureScale => scene.PictureScale;
    public bool HasSound => true;
    public float Volume => 0.7f;
    public bool Muted => false;
    public void TogglePicture() { }
    public void ChangeVolume(int steps) { }
    public void ToggleMute() { }
    public int Slot { get; set; } = 1;
    public string DescribeSlot(int slot) => SaveSlots.Describe(slot);
    public string? SaveState() => null;
    public string? LoadState() => null;
    public bool ControlsChanged() => false;
    public void NewGame(int startLevel) { }
    public int FurthestLevel => GameProgress.Load(GameProgress.PathToFile).Furthest;
    public void Quit() { }

    /// <summary>Opens the page ("main", "picture", "sound", "controls", "gameplay", "saves", "advanced"), moves down <c>row</c> entries and draws it; a row ending in "+" on the controls page shows the pad column waiting for a button.</summary>
    public void Draw(int[] frame, int stride, int margin, int scale, int shownHeight, string spec)
    {
        var menu = new OptionsMenu(this);
        menu.Model.Open();
        var parts = spec.Split(':');
        string page = parts[0].ToUpperInvariant();
        if (page != "MAIN")
        {
            while (menu.Model.Rows[menu.Model.Selected].Label != page) menu.Model.Press(MenuKey.Down);
            menu.Model.Press(MenuKey.Confirm);
        }
        if (parts.Length > 1)
        {
            bool capture = parts[1].EndsWith('+');
            for (int i = int.Parse(parts[1].TrimEnd('+'), System.Globalization.CultureInfo.InvariantCulture); i > 0; i--) menu.Model.Press(MenuKey.Down);
            if (capture) { menu.Model.Press(MenuKey.Right); menu.Model.Press(MenuKey.Confirm); }
        }
        menu.Draw(frame, stride, margin * scale, scale, shownHeight);
    }
}

using YoNoid.Render;

namespace YoNoid.Core.Tests;

/// <summary>N8 step 5: the binding table, its file and the mapping from keyboard and pad to the game's buttons.</summary>
public class ControlsTests
{
    private static Func<string, bool> Keys(params string[] held) =>
        name => held.Contains(name, StringComparer.OrdinalIgnoreCase);

    private static readonly Func<string, bool> NoKeys = _ => false;

    [Fact]
    public void Defaults_are_the_keyboard_as_before_and_the_xbox_pad()
    {
        var t = ControlTable.Defaults();
        Assert.Equal(["Up"], t.Keys(ControlAction.Up));
        Assert.Equal(["Left"], t.Keys(ControlAction.Left));
        Assert.Equal(["X"], t.Keys(ControlAction.A));
        Assert.Equal(["Z"], t.Keys(ControlAction.B));
        Assert.Equal(["Enter"], t.Keys(ControlAction.Start));
        Assert.Equal(["RightShift"], t.Keys(ControlAction.Select));
        Assert.Equal(["Back"], t.Keys(ControlAction.Rewind));
        Assert.Equal([PadButton.DPadLeft, PadButton.LeftStickLeft], t.Pad(ControlAction.Left));
        Assert.Equal([PadButton.A], t.Pad(ControlAction.A));
        Assert.Equal([PadButton.X, PadButton.B], t.Pad(ControlAction.B));
        Assert.Equal([PadButton.Start], t.Pad(ControlAction.Start));
        Assert.Equal([PadButton.Back], t.Pad(ControlAction.Select));
        Assert.Equal([PadButton.LeftTrigger], t.Pad(ControlAction.Rewind));
    }

    [Fact]
    public void Default_keyboard_gives_the_same_buttons_as_before()
    {
        var t = ControlTable.Defaults();
        Assert.Equal(new ControlInput(false, false, true, false, true, false, false, false, false),
            t.Read(Keys("Left", "X"), PadState.None));
        Assert.Equal(new ControlInput(true, true, false, true, false, true, true, true, true),
            t.Read(Keys("Up", "Down", "Right", "Z", "RightShift", "Enter", "Back"), PadState.None));
        Assert.Equal(default, t.Read(Keys("LeftShift", "C", "Space"), PadState.None));
    }

    [Fact]
    public void Save_and_load_round_trip()
    {
        var t = ControlTable.Defaults();
        t.SetKeys(ControlAction.A, ["Space", "K"]);
        t.SetKeys(ControlAction.Select, []);
        t.SetPad(ControlAction.B, [PadButton.RightShoulder, PadButton.RightTrigger]);
        t.SetPad(ControlAction.Up, [PadButton.RightStickUp]);
        string dir = Path.Combine(Path.GetTempPath(), "YoNoidControls_" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(dir, "controls.txt");
            Assert.True(t.Save(path));
            var back = ControlTable.Load(path);
            Assert.Equal(t.ToLines(), back.ToLines());
            Assert.Equal(["Space", "K"], back.Keys(ControlAction.A));
            Assert.Empty(back.Keys(ControlAction.Select));
            Assert.Equal([PadButton.RightShoulder, PadButton.RightTrigger], back.Pad(ControlAction.B));
            Assert.False(File.Exists(path + ".new"));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void Missing_or_broken_file_gives_the_defaults()
    {
        var defaults = ControlTable.Defaults().ToLines().ToList();
        string missing = Path.Combine(Path.GetTempPath(), "YoNoidControls_" + Guid.NewGuid().ToString("N"), "controls.txt");
        Assert.Equal(defaults, ControlTable.Load(missing).ToLines());
        Assert.Equal(defaults, ControlTable.Parse(["garbage", "=", "key=X", "key.jump=X", "pad.a=Nonsense|99", "\0\0\0"]).ToLines()
            .Select(l => l.StartsWith("pad.a=") ? "pad.a=A" : l));
        // An unknown pad name is dropped; the line still counts, so pad.a ends up unbound.
        Assert.Empty(ControlTable.Parse(["pad.a=Nonsense"]).Pad(ControlAction.A));
        // Lines left out keep their defaults; names are read regardless of case.
        var t = ControlTable.Parse(["KEY.A=Space", "pad.B = rightshoulder | lefttrigger"]);
        Assert.Equal(["Space"], t.Keys(ControlAction.A));
        Assert.Equal([PadButton.RightShoulder, PadButton.LeftTrigger], t.Pad(ControlAction.B));
        Assert.Equal(["Z"], t.Keys(ControlAction.B));
    }

    [Fact]
    public void Reserved_keys_are_never_bound()
    {
        foreach (var key in new[] { "Escape", "F1", "F8", "F12", "LeftControl", "RightControl", "D1", "D4", "L", "V", "M", "OemMinus", "OemPlus", "escape", "f10" })
            Assert.True(ControlTable.IsReserved(key), key);
        foreach (var key in new[] { "X", "Z", "Enter", "Back", "D5", "LeftShift", "RightShift", "Space", "F", "S" })
            Assert.False(ControlTable.IsReserved(key), key);
        var t = ControlTable.Parse(["key.a=F5|X|L|Escape|x"]);
        Assert.Equal(["X"], t.Keys(ControlAction.A));
        Assert.False(ControlTable.Defaults().SetKeys(ControlAction.B, ["M"]));
    }

    [Fact]
    public void Pad_menu_button_is_never_bound()
    {
        Assert.True(ControlTable.IsReservedPad(PadButton.Y));
        Assert.False(ControlTable.IsReservedPad(PadButton.RightShoulder));
        var t = ControlTable.Parse(["pad.a=Y|A"]);
        Assert.Equal([PadButton.A], t.Pad(ControlAction.A));
        Assert.False(ControlTable.Defaults().SetPad(ControlAction.B, [PadButton.Y]));
    }

    [Fact]
    public void Pad_buttons_map()
    {
        var t = ControlTable.Defaults();
        var pad = new PadState(true, PadButtons.A | PadButtons.DPadRight | PadButtons.Start);
        Assert.Equal(new ControlInput(false, false, false, true, true, false, false, true, false), t.Read(NoKeys, pad));
        Assert.True(t.Read(NoKeys, new PadState(true, PadButtons.X)).B);
        Assert.True(t.Read(NoKeys, new PadState(true, PadButtons.B)).B);
        Assert.True(t.Read(NoKeys, new PadState(true, PadButtons.Back)).Select);
        Assert.Equal(default, t.Read(NoKeys, new PadState(true, PadButtons.Y | PadButtons.LeftShoulder | PadButtons.RightStickPress)));
        // A pad that is not connected never holds anything, whatever its reading says.
        Assert.Equal(default, t.Read(NoKeys, new PadState(false, PadButtons.A, LeftX: 1, LeftTrigger: 1)));
    }

    [Theory]
    [InlineData(0.0f, 0.0f, false, false, false, false)]
    [InlineData(0.3f, 0.0f, false, false, false, false)]    // inside the dead zone
    [InlineData(0.2f, 0.25f, false, false, false, false)]   // 0.32 of full tilt: still inside
    [InlineData(0.4f, 0.0f, false, false, false, true)]     // just past it
    [InlineData(-1.0f, 0.0f, false, false, true, false)]
    [InlineData(0.0f, 1.0f, true, false, false, false)]     // up is positive
    [InlineData(0.0f, -0.8f, false, true, false, false)]
    [InlineData(0.7f, 0.7f, true, false, false, true)]      // diagonal
    [InlineData(-0.6f, -0.6f, false, true, true, false)]
    [InlineData(0.9f, 0.3f, false, false, false, true)]     // 18 degrees off: right only
    [InlineData(0.9f, 0.45f, true, false, false, true)]     // 27 degrees off: up-right
    public void Left_stick_moves_with_a_dead_zone(float x, float y, bool up, bool down, bool left, bool right)
    {
        var input = ControlTable.Defaults().Read(NoKeys, new PadState(true, LeftX: x, LeftY: y));
        Assert.Equal((up, down, left, right), (input.Up, input.Down, input.Left, input.Right));
        Assert.False(input.A || input.B || input.Start || input.Select || input.Rewind);
    }

    [Fact]
    public void Right_stick_is_unbound_by_default()
    {
        Assert.Equal(default, ControlTable.Defaults().Read(NoKeys, new PadState(true, RightX: 1, RightY: 1, RightTrigger: 1)));
    }

    [Theory]
    [InlineData(0.0f, false)]
    [InlineData(0.3f, false)]
    [InlineData(0.49f, false)]
    [InlineData(0.5f, true)]
    [InlineData(1.0f, true)]
    public void Left_trigger_rewinds_past_half(float trigger, bool rewind)
    {
        Assert.Equal(rewind, ControlTable.Defaults().Read(NoKeys, new PadState(true, LeftTrigger: trigger)).Rewind);
    }

    [Fact]
    public void Keyboard_and_pad_together()
    {
        var t = ControlTable.Defaults();
        // Each device adds what it holds: keyboard left and jump, pad stick right and yo-yo.
        var input = t.Read(Keys("Left", "X"), new PadState(true, PadButtons.B, LeftX: 1));
        Assert.Equal(new ControlInput(false, false, true, true, true, true, false, false, false), input);
        // Rewind from either.
        Assert.True(t.Read(Keys("Back"), new PadState(true)).Rewind);
        Assert.True(t.Read(NoKeys, new PadState(true, LeftTrigger: 1)).Rewind);
    }

    [Fact]
    public void Rebound_buttons_map()
    {
        var t = ControlTable.Parse(["key.a=Space|Up", "key.up=W", "pad.a=B", "pad.b=A", "pad.rewind=RightTrigger"]);
        var input = t.Read(Keys("Up"), PadState.None);
        Assert.True(input.A);
        Assert.False(input.Up);   // Up now jumps; W moves up
        Assert.True(t.Read(Keys("W"), PadState.None).Up);
        Assert.True(t.Read(NoKeys, new PadState(true, PadButtons.B)).A);
        Assert.False(t.Read(NoKeys, new PadState(true, PadButtons.X)).B);
        Assert.True(t.Read(NoKeys, new PadState(true, RightTrigger: 0.8f)).Rewind);
        Assert.False(t.Read(NoKeys, new PadState(true, LeftTrigger: 1)).Rewind);
    }
}

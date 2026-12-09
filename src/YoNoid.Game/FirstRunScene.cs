using YoNoid.Render;

namespace YoNoid.Game;

/// <summary>
/// N15 step 5: the window's first scene when there is no usable pack. It shows <see cref="FirstRunSetup"/> (where to put the
/// ROM, or the build's progress) and, once the pack is ready, hands the window over to the game scene made by
/// <paramref name="startGame"/> (<see cref="IScene.TakeNext"/>). A or Start (Enter) checks the folders again; the options
/// menu (Esc, pad Y) has Quit. Silent, so the window opens its sound output for the game that follows.
/// </summary>
public sealed class FirstRunScene(FirstRunSetup setup, Func<IScene?> startGame) : IScene
{
    private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    private bool _confirmWas;
    private bool _padSeen;
    private IScene? _next;
    private string? _notice;

    private static double Now => Clock.Elapsed.TotalSeconds;

    public FirstRunSetup Setup => setup;

    public string Status => $"first run: {setup.State}";

    public bool HasAudio => true;

    public void Step(HostInput input)
    {
        bool confirm = input.A || input.Start;
        if (NesHost.Controls.Pad.Connected) _padSeen = true;
        if (confirm && !_confirmWas) setup.CheckAgain(Now);
        _confirmWas = confirm;
        setup.Poll(Now);
        if (_next == null && setup.Finished(Now))
        {
            _next = startGame();
            if (_next == null)
            {
                _notice = "THE PACK WAS BUILT BUT DOES NOT LOAD: SEE LOG.TXT";
                setup.FailWith("The pack was built but the game could not load it; details in " + RunLog.PathToFile);
            }
        }
    }

    public void Draw(Span<int> rgb)
    {
        rgb.Fill(0x101018);
        var rows = setup.Rows(Now, _padSeen);
        int y = 8;
        foreach (var row in rows)
        {
            int colour = row.Kind switch
            {
                SetupRowKind.Title => 0xFFE070,
                SetupRowKind.Folder => 0x90E0FF,
                SetupRowKind.Heading => 0xFF9070,
                SetupRowKind.Progress => 0xFFE070,
                SetupRowKind.Hint => 0xA0A0A0,
                _ => 0xFFFFFF,
            };
            if (row.Text.Length > 0) TinyFont.Draw(rgb, 256, 8, y, row.Text, colour);
            y += row.Kind == SetupRowKind.Blank ? 4 : 8;
            if (y > 232) break;
        }
    }

    public void RenderAudio(Span<float> stereo, GameOptions options) => stereo.Clear();

    public string? TakeNotice()
    {
        var n = _notice;
        _notice = null;
        return n;
    }

    public IScene? TakeNext()
    {
        var next = _next;
        _next = null;
        return next;
    }
}

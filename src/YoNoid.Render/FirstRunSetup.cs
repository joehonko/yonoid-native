namespace YoNoid.Render;

/// <summary>How a first-run screen line is drawn.</summary>
public enum SetupRowKind { Title, Text, Folder, Heading, Progress, Hint, Blank }

public readonly record struct SetupRow(string Text, SetupRowKind Kind);

/// <summary>What a ROM search found (the host's search: the first supported ROM, and files that were not it).</summary>
public sealed record SetupSearchResult(string? Found, IReadOnlyList<string> Rejected);

/// <summary>
/// The first-run screen in the game window (N15 step 5, after another native port's), for when there is no usable pack and no
/// console to ask on: it says where to put the ROM ("check again" on pad and keys; Quit is in the options menu), builds the
/// pack from a ROM it finds on a background thread, and shows the build's progress and result. Framework-free: the window
/// feeds it the buttons and draws <see cref="Rows"/>.
/// </summary>
public sealed class FirstRunSetup
{
    public enum Phase { NeedRom, Building, Ready, Failed }

    /// <summary>Characters per row on the screen (the 3x5 font in 256 pixels); longer lines (paths, messages) wrap.</summary>
    public const int Columns = 60;

    /// <summary>Seconds the "ready" result stays up before the game starts.</summary>
    public const double ReadySeconds = 1.5;

    private readonly IReadOnlyList<string> _folders;
    private readonly Func<IReadOnlyList<string>, SetupSearchResult> _search;
    private readonly Action<string, Action<string>> _build;
    private readonly Func<Action, Task> _run;
    private readonly object _lock = new();
    private readonly List<string> _log = [];
    private Task? _task;
    private string? _error;
    private double _startedAt = -1, _readyAt = -1;

    /// <param name="reason">Why the screen is up (no pack, or the pack is outdated or unreadable); shown first.</param>
    /// <param name="folders">The folders searched, also listed on the screen.</param>
    /// <param name="search">The ROM search.</param>
    /// <param name="build">Builds the pack from the ROM at the given path, reporting progress lines; throws on failure (its message is shown).</param>
    /// <param name="run">Runs the build (default: on a background thread; tests run it at once).</param>
    public FirstRunSetup(string reason, IReadOnlyList<string> folders, Func<IReadOnlyList<string>, SetupSearchResult> search,
        Action<string, Action<string>> build, Func<Action, Task>? run = null)
    {
        Reason = reason;
        _folders = folders;
        _search = search;
        _build = build;
        _run = run ?? Task.Run;
    }

    public string Reason { get; }

    public Phase State { get; private set; } = Phase.NeedRom;

    /// <summary>The ROM being (or last) built from.</summary>
    public string? Rom { get; private set; }

    /// <summary>The files of the last search that looked like ROMs but are not the supported version.</summary>
    public IReadOnlyList<string> Rejected { get; private set; } = [];

    /// <summary>True once the "ready" result has been shown long enough: the host starts the game.</summary>
    public bool Finished(double now) => State == Phase.Ready && _readyAt >= 0 && now - _readyAt >= ReadySeconds;

    /// <summary>Looks for the ROM again (the "check again" button, and once at the start); a ROM found starts the build.</summary>
    public void CheckAgain(double now)
    {
        if (State is Phase.Building or Phase.Ready) return;
        var result = _search(_folders);
        Rejected = result.Rejected;
        if (result.Found == null) { State = Phase.NeedRom; _error = null; return; }
        StartBuild(result.Found, now);
    }

    /// <summary>Builds from a ROM already known (given with --rom).</summary>
    public void StartBuild(string rom, double now)
    {
        Rom = rom;
        State = Phase.Building;
        _error = null;
        _startedAt = now;
        _readyAt = -1;
        lock (_lock) _log.Clear();
        _task = _run(() => _build(rom, line => { lock (_lock) _log.Add(line); }));
    }

    /// <summary>Called every frame: moves on when the build has ended.</summary>
    public void Poll(double now)
    {
        if (State != Phase.Building || _task is not { IsCompleted: true } task) return;
        if (task.IsCompletedSuccessfully) { State = Phase.Ready; _readyAt = now; return; }
        var e = task.Exception?.GetBaseException();
        _error = e?.Message ?? "unknown error";
        State = Phase.Failed;
    }

    /// <summary>Shows a failure that came after the build (the game could not load the new pack).</summary>
    public void FailWith(string message)
    {
        _error = message;
        State = Phase.Failed;
    }

    /// <summary>The screen's lines.</summary>
    public IReadOnlyList<SetupRow> Rows(double now, bool pad)
    {
        var rows = new List<SetupRow> { new("YO! NOID NATIVE - FIRST RUN", SetupRowKind.Title), new("", SetupRowKind.Blank) };
        void Text(string text, SetupRowKind kind)
        {
            foreach (var line in Wrap(text, Columns)) rows.Add(new(line, kind));
        }
        string again = pad ? "A: CHECK AGAIN" : "ENTER: CHECK AGAIN", menu = pad ? "Y: MENU (QUIT)" : "ESC: MENU (QUIT)";
        switch (State)
        {
            case Phase.NeedRom:
                Text(Reason, SetupRowKind.Text);
                Text("The game builds its pictures and data once from your own copy of Yo! Noid (NES, USA). No ROM was found.", SetupRowKind.Text);
                rows.Add(new("", SetupRowKind.Blank));
                Text("Put the ROM file (.nes, with or without its header) in one of these folders:", SetupRowKind.Text);
                foreach (var folder in _folders) Text("  " + folder, SetupRowKind.Folder);
                if (Rejected.Count > 0)
                {
                    rows.Add(new("", SetupRowKind.Blank));
                    Text("Not the supported version (USA):", SetupRowKind.Heading);
                    foreach (var file in Rejected.Take(3)) Text("  " + Path.GetFileName(file), SetupRowKind.Text);
                }
                rows.Add(new("", SetupRowKind.Blank));
                rows.Add(new($"{again}    {menu}", SetupRowKind.Hint));
                break;
            case Phase.Building:
            case Phase.Ready:
                Text("ROM: " + Rom, SetupRowKind.Text);
                rows.Add(new("", SetupRowKind.Blank));
                lock (_lock)
                    foreach (var line in _log) Text(line, SetupRowKind.Text);
                if (State == Phase.Building)
                {
                    int seconds = (int)Math.Max(0, now - _startedAt);
                    rows.Add(new($"WORKING{new string('.', 1 + seconds % 3),-3} {seconds} S", SetupRowKind.Progress));
                }
                else rows.Add(new("STARTING THE GAME...", SetupRowKind.Progress));
                break;
            case Phase.Failed:
                Text("ROM: " + Rom, SetupRowKind.Text);
                rows.Add(new("", SetupRowKind.Blank));
                Text("The pack could not be built:", SetupRowKind.Heading);
                Text(_error ?? "", SetupRowKind.Text);
                rows.Add(new("", SetupRowKind.Blank));
                rows.Add(new($"{again}    {menu}", SetupRowKind.Hint));
                break;
        }
        return rows;
    }

    /// <summary>Splits <paramref name="text"/> into lines of at most <paramref name="width"/> characters, at spaces where it can
    /// and inside long words (paths) where it must; a leading indent is kept on every line.</summary>
    public static IEnumerable<string> Wrap(string text, int width)
    {
        var indent = new string(' ', Math.Min(text.Length - text.TrimStart(' ').Length, width / 2));
        var line = indent;
        foreach (var word in text.TrimStart(' ').Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = word;
            if (line.Length > indent.Length && line.Length + 1 + w.Length > width) { yield return line; line = indent; }
            if (line.Length > indent.Length) line += " ";
            while (line.Length + w.Length > width)
            {
                int take = width - line.Length;
                yield return line + w[..take];
                line = indent;
                w = w[take..];
            }
            line += w;
        }
        if (line.Length > indent.Length) yield return line;
    }
}

using System.Globalization;
using YoNoid.Core.Game;

namespace YoNoid.Render;

/// <summary>The looks of the sprite colours option (N8 step 7; the user chose all three from the step 7a sample).</summary>
public enum SpriteColours { Original, Natural, Shaded }

/// <summary>How the sound is drawn (N10c, decision 0011): the hardware model as the console played it, or clean in stereo.</summary>
public enum SoundStyle { Original, Clean }

/// <summary>
/// Optional departures from the original. Every option is off by default (the classic game), except display lock
/// (decision 0005: it changes only the real time a step takes); the choices are kept in
/// <c>%APPDATA%\YoNoid\options.txt</c> as key=value lines and can be switched in the window with the keys below.
/// </summary>
public sealed class GameOptions
{
    /// <summary>Draw every sprite on a line instead of the hardware's 8 (no flicker). Key F2.</summary>
    public bool NoFlicker { get; set; }

    /// <summary>Show the last 5 lines (the top of the level wrapping round) that a TV would hide. Key F3.</summary>
    public bool ShowOverscan { get; set; }

    /// <summary>Stop the game and the sound while the window is not in front. Key F4.</summary>
    public bool PauseOnFocusLoss { get; set; }

    /// <summary>Draw the visible part of sprites that reach above the top of the picture, which the original hides whole. Key F5.</summary>
    public bool DrawCutSprites { get; set; }

    /// <summary>Layer packs drawn on top of the base pack, bottom to top (full folder paths). Set with <c>--pack</c>; F10 reloads them.</summary>
    public List<string> Packs { get; set; } = [];

    /// <summary>Draw each object as one whole picture (no flicker; needed for redrawn sprite art and extra animation frames). Key F7.</summary>
    public bool WholeFrameSprites { get; set; }

    /// <summary>
    /// Modernised sprite colours (N8 step 7): the generated colour layer (<c>packs/generated/colours/natural</c> or
    /// <c>shaded</c>) under the user's layers, drawn with whole-frame sprites while on. Fades and flashes follow approximately (decision 0002).
    /// </summary>
    public SpriteColours SpriteColours { get; set; }

    /// <summary>
    /// Smoothed art (N10, decision 0009): the generated smooth layers (<c>packs/generated/smooth/original</c>, and the
    /// sprite colours' look above it) under the user's layers, drawn with whole-frame sprites while on. Pictures only.
    /// </summary>
    public bool SmoothArt { get => Labs.Enabled && _smoothArt; set => _smoothArt = value; }   // N16: labs only

    private bool _smoothArt;

    /// <summary>
    /// The sound (N10c, decision 0011): Original (the console's sound, mono) or Clean (the same voices band-limited,
    /// with fuller bass, in stereo). Sound only: the game is unchanged.
    /// </summary>
    public SoundStyle Sound { get; set; }

    /// <summary>
    /// Volume of the music and of the effects in percent, 0-100 in steps of 10 (N21, decision 0015), under the window's
    /// overall volume. Sound only: the game is unchanged.
    /// </summary>
    public int MusicVolume { get; set; } = 100;
    public int EffectsVolume { get; set; } = 100;

    private static int Percent(string text) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int v) && v <= 100 ? (v + 5) / 10 * 10 : 100;

    /// <summary>Whole-frame sprites are drawn: chosen (F7), or needed by the sprite colours or the smoothed art.</summary>
    public bool DrawWholeFrames => WholeFrameSprites || SpriteColours != SpriteColours.Original || SmoothArt;

    /// <summary>Picture pixels per game pixel for the native picture: 0 = automatic (fits the window), or 1-8. Key F8.</summary>
    public int PictureScale { get; set; }

    /// <summary>Widescreen (decision 0003): show up to 64 px more level on each side, as the window's shape allows; the game itself is unchanged. Key F1.</summary>
    public bool Widescreen { get; set; }

    /// <summary>Space above (N18, decision 0014): 32 px more picture above the level, where Noid shows when he is above the original's screen; the game itself is unchanged.</summary>
    public bool SpaceAbove { get; set; }

    /// <summary>
    /// Wide gameplay (N11, decision 0010; off by default): the side areas are play space. Objects appear 64 px further
    /// out and are removed 96 px out, and the picture always shows 64 px a side, unshaded. CHANGES THE ORIGINAL
    /// GAMEPLAY: switching it starts a new game (menu Game page, with a warning).
    /// </summary>
    public bool WideGameplay { get; set; }

    /// <summary>Extra restart points in each level (N13, decision 0012; off by default). Changes the original's gameplay: menu Gameplay page.</summary>
    public bool Checkpoints { get; set; }

    /// <summary>How the level timer runs (N13, decision 0012): original, slow (twice the time) or off. Changes the original's gameplay: menu Gameplay page.</summary>
    public TimerRule Timer { get; set; }

    /// <summary>How many tries a game has (N18, decision 0014): original (3), 5, 9 or infinite. Changes the original's gameplay: menu Gameplay page.</summary>
    public LivesRule Lives { get; set; }

    /// <summary>The rules a new game starts with, from these options.</summary>
    public GameRules Rules => new(WideGameplay, Checkpoints, Timer, Lives);

    /// <summary>The picture shows the side areas: widescreen chosen, or wide gameplay (always the full 64 px then).</summary>
    public bool ShowSides => Widescreen || WideGameplay;

    /// <summary>
    /// N16 step 3 (menu Main page RESET TO CLASSIC): everything as the released game: the picture and sound options and the
    /// rules back to the original's (widescreen, space above, sprite colours, smooth art, no flicker, sound, music and effects
    /// volume, overscan, cut sprites, whole-frame sprites; wide gameplay, checkpoints, timer, lives). Personal settings stay: controls, overall volume, picture scale,
    /// TV pixels, fill window, display lock, rewind, saves.
    /// </summary>
    public void ResetClassic()
    {
        Widescreen = false;
        SpaceAbove = false;
        SpriteColours = SpriteColours.Original;
        SmoothArt = false;
        NoFlicker = false;
        Sound = SoundStyle.Original;
        MusicVolume = EffectsVolume = 100;
        ShowOverscan = false;
        DrawCutSprites = false;
        WholeFrameSprites = false;
        WideGameplay = false;
        Checkpoints = false;
        Timer = TimerRule.Original;
        Lives = LivesRule.Original;
    }

    /// <summary>True when every value <see cref="ResetClassic"/> sets is the original's.</summary>
    public bool IsClassic => !Widescreen && !SpaceAbove && SpriteColours == SpriteColours.Original && !SmoothArt && !NoFlicker && Sound == SoundStyle.Original
        && MusicVolume == 100 && EffectsVolume == 100
        && !ShowOverscan && !DrawCutSprites && !WholeFrameSprites && Rules.IsOriginal;

    /// <summary>
    /// N16 step 3 (menu Main page MODERN): the proven extras on: the widescreen picture, no flicker, the clean stereo
    /// sound, and (since 2026-12-10, out of beta) the Natural sprite colours. It touches no rule and no BETA feature (wide
    /// gameplay, checkpoints) and nothing else.
    /// </summary>
    public void SetModern()
    {
        Widescreen = true;
        NoFlicker = true;
        Sound = SoundStyle.Clean;
        SpriteColours = SpriteColours.Natural;
    }

    /// <summary>True when every value <see cref="SetModern"/> sets is on.</summary>
    public bool IsModern => Widescreen && NoFlicker && Sound == SoundStyle.Clean && SpriteColours == SpriteColours.Natural;

    /// <summary>Pixels 8/7 as wide as tall, as a TV showed them (decision 0004). Key F12.</summary>
    public bool TvPixels { get; set; }

    /// <summary>Fill the window (sharp, also between whole multiples) instead of whole multiples with black bars (decision 0004). Key left Shift + F8.</summary>
    public bool FillWindow { get; set; }

    /// <summary>Step the game once per refresh on a 60 Hz or 120 Hz screen, so every frame is shown equally long (decision 0005; on by default). Key L.</summary>
    public bool DisplayLock { get; set; } = true;

    /// <summary>Hold Backspace to run the game backwards through the last 10 s (N8 step 4, decision 0008; on by default, does nothing until held).</summary>
    public bool Rewind { get; set; } = true;

    /// <summary>Memory the rewind history may keep, in MiB (10 s need about 20; the cap shortens the history when lower).</summary>
    public int RewindMemoryMb { get; set; } = 64;

    /// <summary>Set by <c>--classic</c>: ignore the file for this run and do not save changes.</summary>
    public bool Classic { get; private set; }

    private static string PathToFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "YoNoid", "options.txt");

    public static GameOptions Load(bool classic)
    {
        var o = new GameOptions { Classic = classic };
        if (classic) return o;
        try
        {
            o.Read(File.ReadAllLines(PathToFile));
        }
        catch (Exception) { }   // no file yet, or unreadable: everything stays off
        return o;
    }

    /// <summary>Takes over the options of a file's lines; unknown lines are passed over.</summary>
    public void Read(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            var parts = line.Split('=', 2);
            if (parts.Length != 2) continue;
            bool on = parts[1].Trim().Equals("on", StringComparison.OrdinalIgnoreCase);
            switch (parts[0].Trim().ToLower(CultureInfo.InvariantCulture))
            {
                case "noflicker": NoFlicker = on; break;
                case "showoverscan": ShowOverscan = on; break;
                case "pauseonfocusloss": PauseOnFocusLoss = on; break;
                case "drawcutsprites": DrawCutSprites = on; break;
                case "wholeframesprites": WholeFrameSprites = on; break;
                case "packs": Packs = parts[1].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(); break;
                case "picturescale": PictureScale = int.TryParse(parts[1].Trim(), out int s) && s is >= 1 and <= 8 ? s : 0; break;
                case "spritecolours": SpriteColours = Enum.TryParse<SpriteColours>(parts[1].Trim(), ignoreCase: true, out var c) && Enum.IsDefined(c) ? c : SpriteColours.Original; break;
                case "smoothart": SmoothArt = on; break;
                case "sound": Sound = Enum.TryParse<SoundStyle>(parts[1].Trim(), ignoreCase: true, out var st) && Enum.IsDefined(st) ? st : SoundStyle.Original; break;
                case "musicvolume": MusicVolume = Percent(parts[1]); break;
                case "effectsvolume": EffectsVolume = Percent(parts[1]); break;
                case "widescreen": Widescreen = on; break;
                case "spaceabove": SpaceAbove = on; break;
                case "widegameplay": WideGameplay = on; break;
                case "checkpoints": Checkpoints = on; break;
                case "timer": Timer = Enum.TryParse<TimerRule>(parts[1].Trim(), ignoreCase: true, out var tr) && Enum.IsDefined(tr) ? tr : TimerRule.Original; break;
                case "lives": Lives = LivesRules.Parse(parts[1]) ?? LivesRule.Original; break;
                case "tvpixels": TvPixels = on; break;
                case "fillwindow": FillWindow = on; break;
                case "displaylock": DisplayLock = on; break;
                case "rewind": Rewind = on; break;
                case "rewindmemory": RewindMemoryMb = int.TryParse(parts[1].Trim(), out int mb) && mb is >= 1 and <= 4096 ? mb : 64; break;
            }
        }
    }

    public void Save()
    {
        if (Classic) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathToFile)!);
            File.WriteAllLines(PathToFile, Lines());
        }
        catch (Exception) { }
    }

    /// <summary>The options as the file's lines.</summary>
    public string[] Lines() =>
    [
        $"noflicker={(NoFlicker ? "on" : "off")}",
        $"showoverscan={(ShowOverscan ? "on" : "off")}",
        $"pauseonfocusloss={(PauseOnFocusLoss ? "on" : "off")}",
        $"drawcutsprites={(DrawCutSprites ? "on" : "off")}",
        $"wholeframesprites={(WholeFrameSprites ? "on" : "off")}",
        $"packs={string.Join('|', Packs)}",
        $"picturescale={(PictureScale == 0 ? "auto" : PictureScale.ToString(CultureInfo.InvariantCulture))}",
        $"spritecolours={SpriteColours.ToString().ToLowerInvariant()}",
        $"smoothart={(SmoothArt ? "on" : "off")}",
        $"sound={Sound.ToString().ToLowerInvariant()}",
        $"musicvolume={MusicVolume.ToString(CultureInfo.InvariantCulture)}",
        $"effectsvolume={EffectsVolume.ToString(CultureInfo.InvariantCulture)}",
        $"widescreen={(Widescreen ? "on" : "off")}",
        $"spaceabove={(SpaceAbove ? "on" : "off")}",
        $"widegameplay={(WideGameplay ? "on" : "off")}",
        $"checkpoints={(Checkpoints ? "on" : "off")}",
        $"timer={Timer.ToString().ToLowerInvariant()}",
        $"lives={Lives.Text()}",
        $"tvpixels={(TvPixels ? "on" : "off")}",
        $"fillwindow={(FillWindow ? "on" : "off")}",
        $"displaylock={(DisplayLock ? "on" : "off")}",
        $"rewind={(Rewind ? "on" : "off")}",
        $"rewindmemory={RewindMemoryMb.ToString(CultureInfo.InvariantCulture)}",
    ];
}

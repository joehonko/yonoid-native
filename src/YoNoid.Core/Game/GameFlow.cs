using YoNoid.Core.Content;
using YoNoid.Core.Audio;
using YoNoid.Core.Objects;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;

namespace YoNoid.Core.Game;

/// <summary>
/// The game modes around play, ported from the fixed bank (rom-notes.md, "Milestone 5 research"): the level start
/// (mode 2, sub-modes 0-6: the "get ready" screen, timer, level set-up, fade in), play (2.7, with the pause), the
/// deaths (6 crushed or landed from a knockback, 8 fell off the screen, 9 drowned), losing a life, the transition
/// (mode 5: fade out, then the next mode), and the game over (mode 7). The title and the bonus games are not ported
/// (M6): mode 0 and mode 10 stop the flow (see <see cref="Stopped"/>).
/// </summary>
public sealed partial class GameFlow
{
    private readonly ClassicData _classic;

    public PlayerLogic Logic { get; }
    public FlowState Flow { get; } = new();
    public SceneState Scenes { get; } = new();
    public NesPpu Ppu { get; }

    private GameContent Content => Logic.Content;
    private LevelState Level => Logic.Level;
    private PlayerState Player => Logic.Player;
    private ObjectSystem Objects => Logic.Objects!;
    private WorldState World => Objects.World;
    private ObjectTable O => Player.Objects;

    /// <param name="classic">The sprite layouts (the minigame asks how many sprites a frame had).</param>
    public GameFlow(PlayerLogic logic, ClassicData classic, NesPpu ppu)
    {
        Logic = logic;
        _classic = classic;
        Ppu = ppu;
        Logic.Scenes = Scenes;
        Audio = new SoundEngine(logic.Content.Sound);
        World.Audio = Audio;
    }

    /// <summary>The sound engine: sound requests of the game logic go in, register writes (<see cref="SoundEngine.Writes"/>) come out.</summary>
    public SoundEngine Audio { get; }

    /// <summary>The engine's step for one frame; the original runs it at the start of every frame, before the game logic (also while it is busy setting a screen up).</summary>
    public void AudioFrame()
    {
        Audio.Paused = Flow.Paused;
        Audio.Update();
    }

    /// <summary>The flow reached a mode that is not ported (0 title, 11-13 story and ending, ...); the caller decides what follows.</summary>
    public bool Stopped => Level.Mode is not (GameMode.Title or GameMode.NewGame or GameMode.Level or GameMode.LevelClear or GameMode.Minigame or GameMode.Transition or GameMode.KnockedDown or GameMode.GameOver or GameMode.FellOff or GameMode.Drowned or GameMode.Contest or GameMode.Story or GameMode.Ending);

    /// <summary>One frame of game logic (the top-level dispatcher). The caller applies <see cref="PlayerLogic.Video"/> to the PPU in the vblank before.</summary>
    public void Step(Buttons held, Buttons pressed)
    {
        Flow.BusyFrames = 0;
        // The controller routine: the ending ignores the pad; in the demo any button returns to the title.
        if (Level.Mode == GameMode.Ending) held = pressed = Buttons.None;
        else if (held != Buttons.None && (Level.CameraMode & CameraModes.Demo) != 0)
        {
            Level.Mode = GameMode.Title;
            Level.SubMode = 0;
            HandOver();
        }
        Logic.BeginFrame(ref held, ref pressed);
        Scenes.Pressed = pressed;
        Scenes.Held = held;
        switch (Level.Mode)
        {
            case GameMode.Title: Title(); break;
            case GameMode.NewGame:
                if (TestLevel is int test && (Level.CameraMode & CameraModes.Demo) == 0)   // the title's demo plays its own level: the choice waits for the player's game
                {
                    TestLevel = null;
                    Flow.StartLevel = (byte)test;
                    if (TestContest)
                    {
                        Level.Level = (byte)test;
                        FillTimer();   // (the level was not set up; the win's tally counts the timer)
                        Level.Mode = GameMode.Contest;
                        Level.SubMode = 0;
                        break;
                    }
                }
                Level.Level = Flow.StartLevel;
                if (Flow.PlayerState == 1)
                {
                    // On the way to the minigame (item $F0): the level's state is kept, then mode 4.
                    Player.Jumping = 0;
                    SaveLevelForMinigame();
                    break;
                }
                if (Flow.PlayerState != 0) throw new NotSupportedException("Two-player and continue flows are not ported yet.");
                Level.Mode = GameMode.Level;
                break;
            case GameMode.Level: LevelStart(held, pressed); break;
            case GameMode.LevelClear: LevelClear(); break;
            case GameMode.Minigame: Minigame(held, pressed); break;
            case GameMode.Transition: Transition(); break;
            case GameMode.KnockedDown: Landed(); break;
            case GameMode.GameOver: GameOver(); break;
            case GameMode.FellOff: FellOff(); break;
            case GameMode.Drowned: Drowned(); break;
            case GameMode.Contest: Contest(); break;
            case GameMode.Story: Story(); break;
            case GameMode.Ending: Ending(); break;
        }
        HandOver();
        Typewriter();
        Logic.AlignObjects();
        RecordSpriteEnd();
    }

    private void NextSubMode() => Level.SubMode++;

    // ---- Mode 2: the level start and play.

    private void LevelStart(Buttons held, Buttons pressed)
    {
        switch (Level.SubMode)
        {
            case 0: GetReady(); break;
            case 1: WaitOnGetReady(pressed); break;
            case 2: SetUpLevel(); break;
            case 3: RestorePlayer(); break;
            case 4:
                if (Flow.SplitLine != 0) Flow.SplitOn = 1;
                Fade();
                break;
            case 5: ResetFeet(); break;
            case 6:
                World.ItemCounter = Flow.ItemCounterStart;
                World.TimerTick = 0xFF;
                NextSubMode();
                break;
            case 7: Play(held, pressed); break;
            default: throw new NotSupportedException($"Sub-mode 2.{Level.SubMode} is not ported.");
        }
    }

    /// <summary>2.0: the "get ready" screen (screen 1), with the player placed by a per-level table.</summary>
    private void GetReady()
    {
        Flow.StartLevel = Level.Level;
        if (Level.Level == 0x0F)
        {
            // Level 15 is the ending: game mode 13 (not ported yet: M8). The level byte is reused (4) and the flags cleared.
            Level.Mode = GameMode.Ending;
            Level.Level = 4;
            World.WorldFlags = 0;
            Player.Jumping = 0;
            return;
        }
        Level.SwayRestart = 0;
        if ((Level.CameraMode & CameraModes.Demo) != 0)
        {
            Level.SubMode = 2;
            SetUpLevel();
            return;
        }
        Player.AirCounter = 1;
        SetUpScreen(1);
        Player.ScreenX = Logic.Content.Game.MapX[Level.Level - 1];
        Player.ScreenY = Logic.Content.Game.MapY[Level.Level - 1];
        NextSubMode();
    }

    /// <summary>2.1: the player blinks (visible on frames with bit 4 set) until a button is pressed or 160 blinks passed.</summary>
    private void WaitOnGetReady(Buttons pressed)
    {
        if (pressed != Buttons.None)
        {
            NextSubMode();
            return;
        }
        byte flags = 0;
        if ((Level.FrameCounter & 0x10) != 0)
        {
            Player.AirCounter++;
            flags = 3;
        }
        Player.ObjectFlags = flags;
        if (Player.AirCounter >= 0xA0) NextSubMode();
    }

    /// <summary>2.2: the level's timer from a per-level table (three digits in two tile rows), then the level's own screen.</summary>
    private void SetUpLevel()
    {
        FillTimer();
        World.WorldFlags = 0;
        Level.SwayRestart = 0;
        SetUpScreen(LevelScreen(Level.Level));
        Flow.ClearedB4 = 0;
        Flow.ClearedBA = 0;
        Flow.FadeStep = 0;
        Flow.ClearedBB = 0;
        NextSubMode();
    }

    /// <summary>The level's full time from a per-level table, three digits in two tile rows (2.2; N13: also a return to a checkpoint).</summary>
    public void FillTimer()
    {
        byte time = Logic.Content.Game.Timers[Level.Level - 1];
        var t = World.TimerTiles;
        t[0] = 3;
        t[1] = (byte)(0x30 | time >> 4);
        t[2] = (byte)(0x30 | time & 0x0F);
        t[3] = 0x30;
        t[4] = 3;
        t[5] = (byte)(0x40 | time >> 4);
        t[6] = (byte)(0x40 | time & 0x0F);
        t[7] = 0x40;
    }

    /// <summary>
    /// N13: a return to a checkpoint fades in like a level start (2.4): every colour black, then the fade up to the
    /// screen's palette over 4 steps of 6 frames. The caller skips 2.5 and 2.6 afterwards (the snapshot is mid-level).
    /// </summary>
    public void StartFadeIn()
    {
        var pal = Level.Palette;
        for (int i = 0; i < 0x20; i++) pal[i] = 0x0F;
        Flow.PaletteNumber |= 0x80;
        Flow.FadeStep = 0;
        Level.FadeTimer = 0;
        QueueFullPalette();
        Level.Mode = GameMode.Level;
        Level.SubMode = 4;
    }

    /// <summary>N13: the blink after a return to a checkpoint (120 steps, as after a hit).</summary>
    public const byte RestartBlink = 0x78;

    /// <summary>2.3: per-player bytes and the blink time carried over the death.</summary>
    private void RestorePlayer()
    {
        int x = Flow.TwoPlayers == 0 && Flow.PlayerOneActive != 0 ? 1 : 0;
        Flow.PlayerByte = (Level.CameraMode & CameraModes.Demo) != 0 ? (byte)0 : Flow.PerPlayer[x];
        Player.BlinkTimer = Flow.StartBlink;
        NextSubMode();
    }

    /// <summary>2.5: the feet start on solid ground; status bookkeeping bytes are reset.</summary>
    private void ResetFeet()
    {
        byte solid = Level.SolidFrom;
        if (Logic.RulesLevel == 8) solid += 4;
        Logic.Probes.Results[1] = solid;
        Logic.Probes.Cancel(1);
        var s = World.StatusTiles;
        s[StatusBar.BookkeepingFlag] = 0;
        for (int i = StatusBar.BookkeepingFirst; i <= StatusBar.BookkeepingLast; i++) s[i] = 0;
        Level.HurtTimer = 0;
        s[StatusBar.BookkeepingCount] = 1;
        s[StatusBar.BookkeepingFlag] = 0x80;
        Flow.Byte07DF = 0x80;
        NextSubMode();
    }

    /// <summary>2.7: Start pauses (the frame counter is kept and restored); while paused nothing else runs.</summary>
    private void Play(Buttons held, Buttons pressed)
    {
        Level.ScrollsThisFrame = 0;
        DemoInput(ref held, ref pressed);
        if ((pressed & Buttons.Start) != 0)
        {
            if (Flow.Paused != 0)
            {
                Level.FrameCounter = Flow.PausedFrame;
                Audio.PauseRestore();
                Flow.Paused--;
            }
            else
            {
                World.Request(5);
                Flow.PausedFrame = Level.FrameCounter;
                Flow.StartBlink = 0;
                Audio.PauseSave();
                Flow.Paused++;
                return;
            }
        }
        else if (Flow.Paused != 0) return;
        Logic.PlayFrame(held, pressed);
        if (Logic.Objects!.Rules.Checkpoints && (Level.CameraMode & CameraModes.Demo) == 0) RememberRestartPoint();
    }

    // ---- Deaths, losing a life, the transition, the game over.

    /// <summary>Mode 6: the player landed from a knockback (or was crushed): a short animation, then the life is lost.</summary>
    private void Landed()
    {
        switch (Level.SubMode)
        {
            case 0:
                Player.ObjectFlags = 3;
                Level.HurtTimer = 3;
                Objects.TrackColumns();
                Flow.CrushStep = 0x0F;
                Level.DeathTimer = 0;
                Player.BlinkTimer = 0;
                for (int s = 2; s < 7; s++) O[s].Clear();
                World.Request(0);
                World.Request(7);
                NextSubMode();
                break;
            case 1:
                Objects.TrackColumns();
                if ((sbyte)--Level.DeathTimer >= 0) return;
                if ((sbyte)--Flow.CrushStep < 0)
                {
                    NextSubMode();
                    return;
                }
                int step = Flow.CrushStep;
                int x = step * 2 + (Player.HeldDirection == Direction.Left ? 1 : 0);
                Player.SpriteFrame = Logic.Content.Game.CrushPictures[x];
                Level.DeathTimer = Logic.Content.Game.CrushDelays[step + 2];
                break;
            default: LoseLife(); break;
        }
    }

    /// <summary>Mode 8: off the bottom of the screen; 60 frames, then the life is lost.</summary>
    private void FellOff()
    {
        if (Level.SubMode != 0)
        {
            LoseLife();
            return;
        }
        if (--Level.DeathTimer == 0) NextSubMode();
    }

    /// <summary>Mode 9: drowning; the player sinks (a new picture every 10 frames until $59) for 60 frames.</summary>
    private void Drowned()
    {
        if (Level.SubMode != 0)
        {
            LoseLife();
            return;
        }
        if (--Level.DeathTimer == 0)
        {
            NextSubMode();
            return;
        }
        if (--Level.StandStill != 0) return;
        Player.SpriteFrame++;
        Level.StandStill = 0x0A;
        if (Player.SpriteFrame >= 0x59) Player.ObjectFlags = 0;
    }

    /// <summary>
    /// Losing a life: powers, magic and the demo counters are reset, a mid-level checkpoint is remembered once the
    /// camera passed the level's checkpoint page, and the lives digits count down; with none left the next mode is the
    /// game over (7), otherwise the level start (2). The transition (mode 5) comes first.
    /// </summary>
    private void LoseLife()
    {
        // N13 (checkpoints rule): the point is judged before the powers reset clears the camera mode.
        // N18 (lives rule): infinite lives are not counted down; the demo keeps the original's count. Judged here for the same reason.
        bool demo = (Level.CameraMode & CameraModes.Demo) != 0;
        bool checkpoints = Logic.Objects!.Rules.Checkpoints && !demo;
        bool counted = Logic.Objects.Rules.Lives != LivesRule.Infinite || demo;
        if (checkpoints) RememberRestartPoint();
        ResetPowers();
        Flow.PlayerState = 0;
        ResetMagicIcon();
        if (World.WorldFlags >= 0xFE) Level.Page = 0xF0;
        if ((Flow.Checkpoint & 0x80) == 0 && Level.Page >= Logic.Content.Game.CheckpointPages[Level.Level]) Flow.Checkpoint = 0xFF;
        Flow.DeathPage = World.PlayerPage;
        Objects.TrackColumns();
        var s = World.StatusTiles;
        const int Ones = StatusBar.LivesOnes, OnesBottom = StatusBar.LivesOnesBottom;
        byte next = 2;
        if (counted)
        {
            s[Ones]--;
            s[OnesBottom]--;
        }
        if (s[Ones] < 0x30)
        {
            s[Ones] = 0x39;
            s[OnesBottom] = 0x49;
            s[Ones - 1]--;
            s[OnesBottom - 1]--;
            if (s[Ones - 1] < 0x30) next = 7;
        }
        if (next == 2) Flow.LevelReached = Flow.StartLevel;
        // N13: with lives left the run goes back to its checkpoint snapshot once the fade is over (GameRun), if it has one.
        Flow.ReturnToCheckpoint = checkpoints && next == 2;
        Flow.NextMode = next;
        Level.Mode = GameMode.Transition;
        Flow.NextSubMode = 0;
        Level.SubMode = 0;
    }

    /// <summary>
    /// N13 (checkpoints rule), every play step and when a life is lost: the furthest restart point of this level the
    /// camera has reached in the part being played is remembered (never an earlier one than before). A point counts as
    /// soon as the camera reaches it, so falling back below it later keeps it (level 13's camera follows a fall down).
    /// Horizontal parts count camera X up to the point, the vertical level camera Y down to it; a point only counts with
    /// a camera of its own kind (level 9's climb between its stretches counts none), never with the camera left of the
    /// level (the world flags' page $F0).
    /// </summary>
    private void RememberRestartPoint()
    {
        var points = Logic.Content.Checkpoints;
        bool vertical = (Level.CameraMode & CameraModes.Vertical) != 0;
        if (!vertical && Level.Page >= 0x80) return;
        int screen = LevelScreen(Level.Level);
        bool verticalLevel = screen >= 0 && Logic.Content.Screens[screen] is { } d && (d.Layout & 0x80) != 0;
        for (int i = points.Count - 1; i > Flow.RestartPoint; i--)
        {
            var p = points[i];
            if (p.Level != Level.Level || p.Part != World.AreaPart || (p.Part == 0 && verticalLevel) != vertical) continue;
            if (vertical ? Level.CameraY <= p.Camera : Level.CameraX >= p.Camera)
            {
                Flow.RestartPoint = i;
                return;
            }
        }
    }

    private void ResetPowers()
    {
        World.PowerTime = 0xFF;
        Flow.ClearedC2 = 0;
        World.Magic = Powers.None;
        Player.PowerUps = Powers.None;
        World.StunLength = 0;
        World.ItemFlags = 0;
        Level.CameraMode = CameraModes.None;
        Flow.DemoTimer = 4;
        Flow.DemoButtons = 0;
        Flow.DemoIndex = 1;
    }

    /// <summary>The magic icon goes back to "none" (a 6-byte row) and no magic is selected.</summary>
    private void ResetMagicIcon()
    {
        Content.Scenes.NoMagicIcon.CopyTo(World.MagicIcon, 0);
        World.Magic = Powers.None;
    }

    /// <summary>Mode 5: a fade (sub-mode 0; sub-mode 2 fades only the background colours), then go on to the next mode.</summary>
    private void Transition()
    {
        if (Level.SubMode is 0 or 2)
        {
            if (Level.SubMode == 2) World.ItemFlags = 0xFF;
            Fade();
            return;
        }
        if ((Level.CameraMode & CameraModes.Demo) != 0) throw new NotSupportedException("The demo's end (what follows the fade-out) is not ported until a demo is captured.");
        Level.Mode = (GameMode)Flow.NextMode;
        Level.SubMode = Flow.NextSubMode;
    }

    /// <summary>Mode 7: the game-over screen (screen 6) for 255 frames, then the title (mode 0, not ported).</summary>
    private void GameOver()
    {
        if (Level.SubMode == 0)
        {
            Flow.Checkpoint = 0;
            Flow.RestartPoint = -1;   // N13
            Level.SwayRestart = 0;
            SetUpScreen(6);
            Flow.GameOverPick = (byte)(((Level.FrameCounter & 3) + 1) * 2);
            World.Request(0x2F);
            Level.FrameCounter = 0;
            Flow.LevelReached = Level.Level;
            NextSubMode();
            return;
        }
        if (Level.FrameCounter == 0xFF)
        {
            Level.Mode = GameMode.Title;
            Level.SubMode = 0;
        }
    }

    // ---- Fades.

    /// <summary>
    /// One fade, 4 steps of 6 frames: fading in (palette number bit 7) every colour rises from its darkest shade by one
    /// brightness row per step up to the screen's palette; fading out every colour darkens by one row (to black, $0F).
    /// The sub-mode moves on after the last step. The palette is uploaded after every step.
    /// </summary>
    private void Fade()
    {
        if (Flow.FadeStep >= 4) Flow.FadeStep = 0;
        if (Level.FadeTimer >= 7) Level.FadeTimer = 0;
        if (++Level.FadeTimer < 6) return;
        Level.FadeTimer = 0;
        var pal = Level.Palette;
        if ((Flow.PaletteNumber & 0x80) != 0)
        {
            int brightness = Flow.FadeStep << 4;
            // The contest's last three background colours (entries 30-32) are the level's rival's.
            for (int y = 1; y <= 0x20; y++)
            {
                byte target = Content.Colours.Colour(Flow.PaletteNumber, y - 1);
                if (Level.Mode == GameMode.Contest && y >= 0x1E) target = Rival.Colours[y - 0x1E];
                int c = (target & 0x0F) + brightness;
                pal[y - 1] = c >= target ? target : (byte)c;
            }
            if (++Flow.FadeStep >= 4)
            {
                Flow.FadeStep = 0;
                NextSubMode();
                Flow.PaletteNumber &= 0x7F;
            }
            if (World.ItemFlags == 0xFF) Logic.Jobs!.QueuePalette(Logic.Video, 0, 0x10);
            else QueueFullPalette();
            return;
        }
        int count = Flow.FadeHalf != 0 ? 0x10 : 0x20;
        for (int i = 0; i < count; i++) pal[i] = pal[i] >= 0x10 ? (byte)(pal[i] - 0x10) : (byte)0x0F;
        if (++Flow.FadeStep >= 4)
        {
            Flow.FadeStep = 0;
            NextSubMode();
        }
        QueueFullPalette();
    }

    private void QueueFullPalette()
    {
        Logic.Jobs!.QueuePalette(Logic.Video, 0, 0x20);
        Level.VideoQueue = (byte)Logic.Video.Length;
    }

    /// <summary>The screen's palette: all black when it fades in, else the screen's palette table; then the upload.</summary>
    private void LoadPalette()
    {
        var pal = Level.Palette;
        if ((Flow.PaletteNumber & 0x80) != 0)
            for (int i = 0; i < 0x20; i++) pal[i] = 0x0F;
        else
            for (int i = 0; i < 0x20; i++) pal[i] = Content.Colours.Colour(Flow.PaletteNumber, i);
        QueueFullPalette();
    }

    // ---- The screen set-up.

    /// <summary>
    /// The screen last set up (<see cref="SetUpScreen"/>), -1 = not known (a replay that starts from a saved state sets
    /// it). The original keeps no such variable (it reads through the screen's bank); here it picks the screen data the
    /// map streamer and the spawner read, and the frame view uses it.
    /// </summary>
    public int Screen
    {
        get => _screen;
        set
        {
            _screen = value;
            Logic.Screen = value >= 0 ? Logic.Content.Screens[value] : null;   // whose data the streamer and the spawner read
        }
    }

    private int _screen = -1;
    private int _screenVariant;   // the minigame's variant ($00DC) when the screen was set up with world flags 2, else 0

    /// <summary>
    /// Screen keys 31-34: screen 2 as the minigame of variants 1-4 sets it up (its map holds one background per variant).
    /// The packs keep each as a screen of its own (<c>screens/screen31.json</c>-<c>34</c>).
    /// </summary>
    public const int MinigameScreens = 31;

    /// <summary>The screen key the frame view and the packs use: <see cref="Screen"/>, or <see cref="MinigameScreens"/> + variant - 1 for screen 2.</summary>
    public int ViewScreen => Screen == 2 && _screenVariant is >= 1 and <= 4 ? MinigameScreens + _screenVariant - 1 : Screen;

    /// <summary>The screen a level is played on (game tables), or -1 for a number that is not a level.</summary>
    public int LevelScreen(int level) => level is >= 1 and <= 15 ? Logic.Content.Game.LevelScreens[level - 1] : -1;

    /// <summary>The screen set up last is the current level's own screen: the playfield shows the level map.</summary>
    public bool ScreenIsLevel => Screen >= 0 && Screen == LevelScreen(Level.Level);

    /// <summary>
    /// The original's screen set-up (fixed bank), for screen <paramref name="screen"/>: clears the play state, reads
    /// the screen's descriptor (map, block tables, column triggers, object lists, nametable, solid tiles, scroll
    /// layout, CHR banks, status bar split, palette, starting objects, music), draws the status bar frame, scrolls the
    /// first screen in strip by strip (45 steps of 8 px for horizontal screens, 30 for vertical ones) with spawning off,
    /// draws the screen's fixed band, loads the palette and resets the frame counter to $24. The original spends
    /// several frames on this with the picture off; <see cref="FlowState.BusyFrames"/> tells the caller how many.
    /// </summary>
    public void SetUpScreen(int screen)
    {
        Screen = screen;
        var pal = Level.Palette;
        pal[0x2F] = 0xFF;
        Player.FractionY = 0;
        Level.IgnoreInput = 0;
        Player.VerticalSpeed = 0;
        Player.Flags = 0;
        Player.Speed = 0;
        if (Level.Mode == GameMode.Level && Level.SubMode != 0) Player.Jumping = 0;
        for (int i = 0; i < 16; i++)
        {
            Level.AttributeShadow[0x30 + i] = 0;
            Level.AttributeShadow[0x70 + i] = 0;
        }
        Logic.Video.Clear();
        Level.VideoQueue = 0;
        var jobs = Logic.Jobs!;
        jobs.Draw(0x10, Ppu);
        jobs.Draw(0x0F, Ppu);

        var d = Logic.Content.Screens[screen] ?? throw new ArgumentException($"Screen {screen} is not in the content.", nameof(screen));
        Level.Bank = (byte)d.Bank;
        Ppu.Oam[0] = 0xF4;
        Level.CameraMode = (Level.CameraMode & (CameraModes.Demo | CameraModes.NoSpawning | CameraModes.Bit2 | CameraModes.Bit1)) | CameraModes.NoSpawning;
        Player.Bumped = (byte)(d.DescriptorAddress >> 8);   // the descriptor pointer is kept in $0074/$0075; the player code reuses $0075 as a flag, all that is kept here

        Flow.SplitOn = 0;
        World.SecondSpriteSlot = 0;
        Flow.SplitLine = 0;
        World.PathA = World.PathA.Freed();
        World.PathB = World.PathB.Freed();
        World.FurthestColumn = 0;
        World.ColumnHigh = 0;
        Level.SpriteOrderHint = 0xFF;

        // The checkpoint (never taken in the shipped game, rom-notes N7) reads its own map pointer, column, page limit
        // and starting objects from the five bytes after the descriptor.
        var checkpoint = d.Checkpoint;
        Flow.CheckpointUsed = 0;
        if (Flow.Checkpoint != 0 && checkpoint[0] != 0)
        {
            Level.MapPointer = checkpoint[0] | checkpoint[1] << 8;
            Flow.CheckpointUsed = 0xFF;
        }
        else Level.MapPointer = d.MapPointer;
        Level.BlockColours = d.BlockColoursPointer;
        Level.BlockGraphics = d.BlockGraphicsPointer;
        // The second list's flag picks the second trigger table (the pairs are equal in every level, rom-notes N7).
        World.TriggerTable = (ushort)(World.UseSecondList != 0 ? d.SecondTriggerTablePointer : d.TriggerTablePointer);
        World.ObjectList = (ushort)d.ObjectListPointer;
        World.SecondObjectList = (ushort)d.SecondObjectListPointer;
        Level.Nametable = d.Nametable;
        Level.PpuCtrl = Level.Nametable != 0 ? (byte)(Level.PpuCtrl | 1) : (byte)(Level.PpuCtrl & 0xFE);
        for (int s = 0; s < 16; s++) O[s].Clear();
        Level.SolidFrom = d.SolidFrom;
        Level.SolidFromInAir = d.SolidFromInAir;
        Level.SolidBefore = d.SolidBefore;
        _screenVariant = 0;
        if (World.WorldFlags == 2)
        {
            // The minigame's screen 2 (world flags 2): its map holds a background of $38 bytes per variant, one after
            // the other, and the feet's bounds come from a table by the variant.
            int variant = Variant;
            _screenVariant = variant;
            Level.SolidFrom = Level.SolidFromInAir = Content.Minigame.SolidFrom[variant];
            for (int x = variant - 1; x > 0; x--) Level.MapPointer = (Level.MapPointer + 0x38) & 0xFFFF;
        }
        else if (World.WorldFlags < 0xFE) World.WorldFlags = 0;
        if (Logic.RulesLevel == 1)
            for (int i = 0; i < 8; i++) Level.AttributeShadow[0x30 + i] = 0xA0;

        byte layout = d.Layout;
        World.AreaPart = 0;
        var scroll = d.Scroll;   // descriptor bytes 19-23
        int steps;
        if ((layout & 0x80) != 0)
        {
            if ((layout & 0x40) != 0)
            {
                Level.CameraMode |= CameraModes.SecondEdges;
                World.FurthestColumn--;
            }
            World.RightColumn = scroll[0];
            World.LeftColumn = (byte)(World.RightColumn - 8);
            World.ColumnStep = scroll[1];
            Level.PageLimitY = scroll[2];
            Level.PageY = scroll[3];
            Level.FineY = scroll[4];
            Level.PageLimit = 0;
            Level.Page = 0;
            Level.FineX = 0;
            Level.CameraMode |= CameraModes.Vertical;
            steps = 0x1E;
            for (int i = 0; i < steps; i++)
            {
                Logic.ScrollDown(8);
                ScrollIn();
            }
        }
        else
        {
            if ((layout & 0x40) != 0)
            {
                Level.CameraMode |= CameraModes.SecondEdges;
                World.FurthestColumn--;
            }
            bool atCheckpoint = (Flow.CheckpointUsed & 0x80) != 0;
            byte column = atCheckpoint ? checkpoint[2] : scroll[0];
            World.RightColumn = (byte)(column - 4);
            World.LeftColumn = (byte)(World.RightColumn - 8);
            World.ColumnStep = scroll[1];
            Level.PageLimit = atCheckpoint ? checkpoint[3] : scroll[2];
            Level.Page = scroll[3];
            Level.FineX = scroll[4];
            Level.PageLimitY = 0;
            Level.PageY = 0;
            Level.FineY = 0;
            steps = 0x2D + ((Level.CameraMode & CameraModes.SecondEdges) != 0 ? 0x0C : 0);
            for (int i = 0; i < steps; i++)
            {
                Logic.Walk.ScrollRight(8);
                ScrollIn();
            }
            Level.VideoQueue = 0;
            jobs.Draw(Logic.RulesLevel == 1 ? 0x1C : 0x0E, Ppu);
        }

        Player.Acceleration = 4;
        byte chr = d.Chr;
        var banks = Content.Colours.Banks[chr & 0x3F];
        if (banks.Sprites != 0xFF) Flow.SpriteChr = banks.Sprites;
        if (banks.Background != 0xFF) Flow.BackgroundChr = banks.Background;
        if ((chr & 0x80) != 0)
        {
            World.WorldFlags = 0x80;
            Player.Acceleration = 1;
        }
        else if ((chr & 0x40) != 0) World.WorldFlags = 0x40;

        byte split = d.SplitLine;
        Level.FadeTimer = 0x19;   // (the set-up leaves its descriptor index here: the split line byte, offset 25)
        if (split != 0)
        {
            Flow.SplitLine = split;
            if (Level.Mode == GameMode.Minigame)
            {
                jobs.Draw(0x14, Ppu);
                jobs.Draw(0x15, Ppu);
            }
            else if (Level.Mode == GameMode.Level && Level.SubMode != 0)
                foreach (int job in new[] { 0x11, 0x12, 0x13, 0x17, 0x06 }) jobs.Draw(job, Ppu);
            Ppu.Oam[0] = split;
            Ppu.Oam[1] = 0;
            Ppu.Oam[2] = 0x20;
            Ppu.Oam[3] = 0;
        }
        else if (Level.Mode == GameMode.Ending)
        {
            jobs.Draw(0x22, Ppu);
            jobs.Draw(0x24, Ppu);
        }
        byte palette = d.PaletteNumber;
        // Screens 2 and 4 (the minigame) take their palette from a table by the variant ($00DC).
        if (palette == 0x77) palette = Content.Minigame.Palettes[Variant];
        if (palette == 0x66)
        {
            palette = Content.Minigame.ScenePalettes[Variant & 0x7F];
            if (palette == 0x97 && (Variant & 0x80) != 0) palette = 0x17;
        }
        if ((Level.CameraMode & CameraModes.Bit2) != 0) palette &= 0x7F;
        Flow.PaletteNumber = palette;
        byte objects = (Flow.CheckpointUsed & 0x40) != 0 ? checkpoint[4] : d.StartingObjects;
        if ((objects & 0x80) == 0) PlaceObjects(objects);

        if ((Level.CameraMode & CameraModes.Demo) == 0)
        {
            byte music = d.Music;
            bool play = (music & 0x80) == 0 && !(Level.Mode == GameMode.Ending && music == 0) && Level.Mode != GameMode.Story;
            if (play && Level.Mode == GameMode.LevelClear)
            {
                play = Level.SubMode == 0xF0;
                music = 0x36;
            }
            if (play) StartMusic(music);
        }
        else StartMusic(0);

        Flow.PpuMask = 0x1E;
        LoadPalette();
        bool spawningOff = (Level.CameraMode & CameraModes.NoSpawning) != 0;
        Level.CameraMode &= ~CameraModes.NoSpawning;
        if (spawningOff) Logic.Objects!.CatchUpWideEdges();
        Level.FrameCounter = 0x24;
        Level.SwayCounter = 0;
        if ((Level.SwayRestart & 0x40) != 0)
        {
            Level.FineY = 0x14;
            Level.FineX = 0;
        }
        if (Level.Mode != GameMode.Contest)
            World.ItemFlags = Logic.RulesLevel switch { 3 => 0x80, 8 or 0x0E => 0x08, _ => 0 };
        Flow.SpriteSet = Level.Mode switch
        {
            GameMode.Title or GameMode.Mode12 => 0x0A,
            GameMode.Minigame => 0x0E,
            GameMode.Contest or GameMode.Ending => 0x10,
            GameMode.Level when Level.SubMode == 0 => 0x0A,
            GameMode.LevelClear => (Level.SubMode & 0x80) != 0 ? (byte)0x10 : (byte)0x0E,
            _ => 0,
        };
        // Measured in the captures: 30 strips took 7-8 frames, 45 strips 11 (picture off meanwhile).
        Flow.BusyFrames = 1 + (steps * 22 + 99) / 100;
    }

    /// <summary>After each set-up strip: its attribute row, then straight to video memory (the picture is off).</summary>
    private void ScrollIn()
    {
        Logic.Scroll!.FlushAttributes();
        Logic.Video.Apply(Ppu);
        if ((World.ColumnHigh & 0x40) != 0)
        {
            World.ColumnHigh = 0;
            bool spawningOff = (Level.CameraMode & CameraModes.NoSpawning) != 0;
            Level.CameraMode &= ~CameraModes.NoSpawning;
            if (spawningOff) Logic.Objects!.CatchUpWideEdges();
        }
    }

    private void StartMusic(byte music)
    {
        World.Request(0);
        if (music == 0x2C && Logic.RulesLevel == 0x0E) music = 0x2D;
        World.Request(music);
        World.Music = music switch { 0x20 => 0x21, 0x22 => 0x30, 0x23 => 0x31, 0x26 => 0x32, 0x27 => 0x28, _ => music };
    }

    /// <summary>The screen's starting objects (content lists): slot, X, Y, picture, flags; the player's picture 4 means facing left.</summary>
    private void PlaceObjects(int list)
    {
        foreach (var e in Logic.Content.StartObjects[list])
        {
            byte slot = e.Slot;
            O[slot].X = e.X;
            O[slot].Y = e.Y;
            byte picture = e.Picture;
            O[slot].Frame = picture;
            if (slot == 0 && (Level.CameraMode & CameraModes.Bit2) == 0)
            {
                var left = picture == 4 ? Direction.Left : Direction.Right;
                Player.Facing = left;
                Player.HeldDirection = left;
            }
            O[slot].ClassicFlags = e.Flags;
        }
    }

    /// <summary>Power-on: the console's RAM is clear, the PPU is set up (picture off for the first frames) and the game starts in mode 0, the title.</summary>
    public void PowerOn()
    {
        Level.Mode = GameMode.Title;
        Level.SubMode = 0;
        Level.Level = 0;
        Level.PpuCtrl = 0xB0;
        Level.FineX = 0;
        Level.FineY = 0;
        Flow.PpuMask = 0;
    }

    /// <summary>Testing aid, like writing the "level to begin on" byte when the title hands over: the level the next new game starts on.</summary>
    public int? TestLevel { get; set; }

    /// <summary>Testing aid: the game started with <see cref="TestLevel"/> begins in that level's pizza contest.</summary>
    public bool TestContest { get; set; }
}

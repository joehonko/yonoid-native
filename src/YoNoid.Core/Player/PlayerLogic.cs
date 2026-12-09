using YoNoid.Core.Content;
using YoNoid.Core.Objects;
using YoNoid.Core.Video;

namespace YoNoid.Core.Player;

/// <summary>
/// One play frame of the player, in the original's order (rom-notes.md, "Milestone 4 research"): frame counter, jump
/// button, clear the probe queue, the player's update (walking, then rising / falling / landing), [objects, power-ups
/// and the yo-yo, enemies: later steps], apply the horizontal step and scroll, queue the probe ahead, and the level's
/// own handler (level 1: the sway).
/// The probe readback belongs to the start of the next frame, after the video memory updates: the caller does it
/// (<see cref="ProbeQueue.ReadBack"/>) before calling <see cref="Step"/>.
/// </summary>
public sealed class PlayerLogic
{
    public PlayerState Player { get; }
    public LevelState Level { get; }
    public ProbeQueue Probes { get; }
    public HorizontalMovement Walk { get; }
    public VerticalMovement Jump { get; }
    public Yoyo Yoyo { get; }

    /// <summary>The objects (enemies, items) when the classic data was given; null runs the player alone.</summary>
    public ObjectSystem? Objects { get; }

    /// <summary>The game content the logic plays.</summary>
    public GameContent Content { get; }

    /// <summary>The classic level whose special rules the current level uses (<see cref="GameTables.RulesOf"/>).</summary>
    public int RulesLevel => Content.Game.RulesOf(Level.Level);

    /// <summary>The screen set up last (<see cref="Game.GameFlow.SetUpScreen"/>); null until one is.</summary>
    public ScreenDef? Screen { get; set; }

    /// <summary>The screen whose data the map streamer and the spawner read: the one set up, or else the level's own (a state loaded mid-level).</summary>
    public ScreenDef CurrentScreen =>
        Screen ?? Content.Screens[Content.Game.LevelScreens[Level.Level - 1]] ?? throw new InvalidOperationException($"Level {Level.Level} has no screen.");

    /// <summary>The video update queue built this frame; the caller applies it to video memory in the next vblank (before <see cref="Step"/>).</summary>
    public VideoQueue Video { get; } = new();

    /// <summary>The scroll code's column and row jobs (with the classic data).</summary>
    public World.ScrollEngine? Scroll { get; }

    /// <summary>The screen-update jobs (with the classic data).</summary>
    public VideoJobs? Jobs { get; }

    public PlayerLogic(GameContent content, PlayerState? player = null, LevelState? level = null, ProbeQueue? probes = null,
        ClassicData? classic = null, WorldState? world = null)
    {
        Content = content;
        Player = player ?? new PlayerState();
        Level = level ?? new LevelState();
        Video.Overflow = Level.AttributeJob;   // (the video queue overruns into the attribute job bytes when it grows past $80 bytes)
        Probes = probes ?? new ProbeQueue();
        world ??= new WorldState();
        Walk = new HorizontalMovement(Player, Level, Probes, content, world);
        Jump = new VerticalMovement(Player, Level, Probes, Walk, content, world);
        Walk.Hurt = Hurt;
        Walk.AreaChangeToHorizontal = AreaChangeToHorizontal;
        Jump.AreaChangeToVertical = AreaChangeToVertical;
        Walk.SlopeUp = n => Jump.MoveUp(n, areaCheck: false);
        Walk.SlopeDown = Jump.CarryDown;
        Walk.RampJump = Jump.StartJump;
        Yoyo = new Yoyo(Player, Level, Probes, content);
        if (classic == null) return;
        var objects = new ObjectSystem(Player, Level, Probes, content, world) { HurtPlayer = Hurt, CurrentScreen = () => CurrentScreen };
        Scroll = new World.ScrollEngine(Level, Video, a => CurrentScreen.Read(a));
        bool crossed = false;
        Walk.CrossedColumn += (right, fine) =>
        {
            objects.StepSpawnColumns(right);
            Scroll.BuildStrip(right ? 0x41 : 0x42, fine, 0, 0);
            Level.VideoQueue = (byte)Video.Length;
            objects.SpawnForScroll(right ? 0x41 : 0x42, fine);
            crossed = true;
        };
        Walk.Scrolled += (right, amount) =>
        {
            if (!crossed) FlushAttributes();   // (the original copies the attribute row on scroll steps without a new column)
            crossed = false;
            objects.ShiftForScroll(right ? 0x41 : 0x42, amount);
        };
        Objects = objects;
        Jobs = new VideoJobs(content.Jobs, ReadRam);
        objects.QueueSpritePalette = () => Jobs.QueuePalette(Video, 0x10, 0x10);
        objects.Video = Video;
        Jump.QueueSpritePalette = () =>
        {
            Jobs.QueuePalette(Video, 0x10, 0x10);
            Level.VideoQueue = (byte)Video.Length;
        };
        Walk.QueueSpritePalette = () =>
        {
            Jobs.QueuePalette(Video, 0x10, 0x10);
            Level.VideoQueue = (byte)Video.Length;
        };
        // A ridden object carries the player through his own step and move routines (bank 1 calls into the fixed bank).
        objects.CarryPlayer = (direction, pixels) =>
        {
            switch (direction)
            {
                case 0: Walk.StepLeft(pixels); break;
                case 1: Walk.StepRight(pixels); break;
                case 2: Jump.MoveUp(pixels); break;
                default: Jump.CarryDown(pixels); break;
            }
        };
        Jump.ScrollDownBy = ScrollDown;
        Jump.ScrollUpBy = ScrollUp;
        Yoyo.Magic = objects.LaunchMagic;
        Yoyo.ItemFlags = () => objects.World.ItemFlags;
        Yoyo.MagicSelected = () => objects.World.Magic;
        Yoyo.Sound = objects.World.Request;
    }

    /// <summary>The scene screens' state: some screen jobs draw from its rows; set by the game flow.</summary>
    public Game.SceneState? Scenes { get; set; }

    /// <summary>The RAM buffers the screen jobs read (status bar, timer, magic icon, palette, the scenes' rows).</summary>
    public byte ReadRam(int address)
    {
        var w = Objects!.World;
        return address switch
        {
            >= Game.MoleGame.ScoreRowAt and < Game.MoleGame.ScoreRowAt + Game.MoleGame.ScoreCells + 1 when Scenes is { Moles.HasTiles: true } => Scenes.Moles.ScoreRow[address - Game.MoleGame.ScoreRowAt],
            >= 0x0356 and < 0x035C when Scenes != null => Scenes.Moles.ClockTiles[address - 0x0356],
            >= 0x03F6 and <= 0x03F8 when Scenes != null => Scenes.Contest.CountdownTiles[address - 0x03F6],
            >= 0x03FC and <= 0x03FE when Scenes != null => Scenes.Contest.CountdownTiles[address - 0x03FC + 3],
            >= 0x0786 and < 0x07B0 when Scenes != null => Scenes.Contest.Cards[address - 0x0786],
            >= WorldState.StatusTilesAt and < WorldState.StatusTilesAt + 0x40 => w.StatusTiles[address - WorldState.StatusTilesAt],
            >= 0x07D0 and <= 0x07D8 => w.TimerTiles[address - 0x07D0],
            >= 0x03F0 and <= 0x03F5 => w.MagicIcon[address - 0x03F0],
            >= 0x0180 and < 0x01C0 => Level.Palette[address - 0x0180],
            >= 0x0730 and < 0x073C => w.TallyTiles[address - 0x0730],
            _ => throw new NotSupportedException($"Screen job source ${address:X4} is not modelled yet."),
        };
    }

    /// <summary>
    /// The contact checks between the player, the yo-yo and the objects (enemies, items, platforms), run at the
    /// original's place in the frame, after the player's update and before the yo-yo moves. They call
    /// <see cref="Hurt"/> and <see cref="Yoyo.Struck"/>. Provided by the objects code (M5); replay tests feed the
    /// events recorded in a capture.
    /// </summary>
    public Action<PlayerLogic>? ObjectContacts { get; set; }

    /// <summary>
    /// The player is hurt by an object: a knockback jump (speed 32, past the point where releasing A shortens it), the
    /// walk stops, the feet probes are cancelled, the controller is ignored until the knockback ends, and a 120-frame
    /// blink starts. In a level with camera mode bit 6 the game switches mode instead.
    /// </summary>
    /// <summary>
    /// Levels 6 and 9, in a vertical part with the camera near a page edge (fixed bank): when the camera's map pointer
    /// equals the warp's source in bank 5's level data, the game goes on in a horizontal part: the pointer, the spawning
    /// edges, the pages and the scroll mode change and the status bar is redrawn. The row of constants is in the fixed bank.
    /// </summary>
    private void AreaChangeToHorizontal()
    {
        var warp = Content.Game.ToHorizontal;
        if (Level.MapPointer != warp.Source) return;
        var w = Objects!.World;
        Level.MapPointer = warp.Destination;
        w.LeftColumn = warp.Column;
        w.RightColumn = (byte)(w.LeftColumn + 8);
        w.ColumnStep = 0;
        w.ColumnHigh = 0;
        Level.CameraMode &= ~(CameraModes.Vertical | CameraModes.SecondEdges);
        Level.Page = 0;
        Level.FineY = 0;
        Level.PageY = 0;
        Level.PageLimit = warp.PageLimit;
        w.StatusRequests |= 0x0A;
        w.AreaPart = 1;   // N13: restart points of the second stretch count from here
        Objects.CatchUpWideEdges();
    }

    /// <summary>
    /// Level 9, in the horizontal part with the camera near a page edge: the warp up into the vertical part (the pointer pair
    /// is read from bank 5's level data), the mirror image of <see cref="AreaChangeToHorizontal"/>.
    /// </summary>
    private void AreaChangeToVertical()
    {
        var warp = Content.Game.ToVertical;
        if (Level.MapPointer != warp.Source) return;
        var w = Objects!.World;
        Level.MapPointer = warp.Destination;
        w.LeftColumn = 8;
        w.RightColumn = 0x10;
        w.ColumnStep = 0;
        w.ColumnHigh = 0;
        Level.CameraMode |= CameraModes.Vertical | CameraModes.SecondEdges;
        w.FurthestColumn = 0xFF;
        Level.Page = 0;
        Level.FineX = 0;
        Level.PageY = 1;
        Level.PageLimitY = 1;
    }

    public void Hurt()
    {
        if ((Level.CameraMode & CameraModes.Demo) != 0)
        {
            Level.Mode = GameMode.Title;
            Level.SubMode = 0;
            return;
        }
        Player.Jumping++;
        Player.AirCounter = 8;
        Player.VerticalSpeed = 0x20;
        Probes.Results[HorizontalMovement.RightFootSlot] = 0;
        Probes.Results[HorizontalMovement.LeftFootSlot] = 0;
        Probes.Cancel(HorizontalMovement.RightFootSlot);
        Probes.Cancel(HorizontalMovement.LeftFootSlot);
        Player.Speed = 0;
        Level.IgnoreInput--;
        Player.BlinkTimer = 0x78;
        Player.RestartBlinking = false;   // N13
        Level.HurtTimer = 0x78;
        Objects?.World.Request(0);
        Objects?.World.Request(6);
        var o = Player.Objects;
        for (int slot = 7; slot < ObjectTable.Slots; slot++)
            if ((o[slot].Attributes & 0x80) == 0)
            {
                o[slot].Speed = 0;
                o[slot].Accumulator = 0;
            }
        Player.RiddenSlot = 0;
        Player.Flags |= PlayerFlags.HitKnockback | PlayerFlags.Blinking;
    }

    /// <param name="held">Buttons held this frame.</param>
    /// <param name="pressed">Buttons newly pressed this frame.</param>
    /// <remarks>Runs only play frames (game mode 2, sub-mode 7); <see cref="Game.GameFlow"/> runs the other modes and the pause.</remarks>
    public void Step(Buttons held, Buttons pressed)
    {
        BeginFrame(ref held, ref pressed);
        if (Level.IsPlaying) PlayFrame(held, pressed);
        AlignObjects();
    }

    /// <summary>The end of a step: the objects' origin is put at the camera (after set-ups and area changes), keeping their screen bytes.</summary>
    public void AlignObjects() => Player.Objects.AlignOrigin(Level.CameraX, Level.CameraY);

    /// <summary>
    /// The start of every frame's logic: the queue was sent in the vblank, the frame counter moves on, and the
    /// controller is ignored while $0083 is set.
    /// </summary>
    public void BeginFrame(ref Buttons held, ref Buttons pressed)
    {
        Video.Clear();
        Level.VideoQueue = 0;
        Level.FrameCounter++;
        if (Level.IgnoreInput != 0) held = pressed = Buttons.None;
    }

    /// <summary>One frame of play (sub-mode 7), after the pause check.</summary>
    public void PlayFrame(Buttons held, Buttons pressed, bool scene = false)
    {
        // The ending runs the frame without the jump check and without clearing the scroll count.
        if (!scene)
        {
            Level.ScrollsThisFrame = 0;
            Jump.CheckJump(held, pressed);
        }
        TileRoutine();
        Probes.Clear();
        if (Walk.Update(held)) Jump.Update(held);
        if (Objects != null)
            Objects.ContactsAndTimer(ObjectContacts == null ? null : () => ObjectContacts(this));
        else if ((Player.Flags & PlayerFlags.HitKnockback) == 0)
        {
            Player.RiddenSlot = 0;
            ObjectContacts?.Invoke(this);
        }
        // Bank 3: power-ups and magic, then the yo-yo (skipped while a magic effect runs).
        if (Objects == null || Objects.UpdatePowerUps()) Yoyo.Update(held, pressed);
        Objects?.UpdateObjects(held);
        Walk.ApplyStep();
        Walk.QueueAheadProbe(held);
        if (Level.ScrollsThisFrame == 0) FlushAttributes();
        if (Level.Mode == GameMode.Minigame) return;
        TailScroll();
        Objects?.TrackColumns();
        if ((Player.PowerUps & (Powers.Flash | Powers.Tremor)) == 0)
        {
            LevelHandler();
            Objects?.TrackFurthestColumn();
        }
        DeferredVideoJobs();
    }

    /// <summary>
    /// The level-specific tile routine (fixed bank, rom-notes.md "Milestone 6 research"), run before the probe queue is
    /// cleared, so it sees last frame's feet probes. The counter $00DC is cleared while magic $80 or $20 runs. Level 11
    /// only counts frames. Level 2 counts frames standing still on the ground; on a cracked tile ($AC-$AF) after 8
    /// frames, or a sinking tile ($B0-$B3) after 40, the 4-tile-wide block above and at the feet is redrawn from a
    /// pattern (the queue is rewritten from its start), which also changes what collision reads.
    /// </summary>
    private void TileRoutine()
    {
        if ((Player.PowerUps & (Powers.Flash | Powers.Tremor)) != 0)
        {
            Level.StandStill = 0;
            return;
        }
        if (RulesLevel == 0x0B) Level.StandStill++;
        if (RulesLevel != 2) return;
        Level.StandStill++;
        if ((Player.Flags & PlayerFlags.InAir) != 0 || Player.Speed != 0)
        {
            Level.StandStill = 0;
            return;
        }
        for (int slot = 2; slot >= 1; slot--)
        {
            byte tile = Probes.Results[slot];
            if (tile is >= 0xAC and < 0xB0)
            {
                if (Level.StandStill >= 0x08) ChangeTiles(slot, sinking: false);
                return;
            }
            if (tile is >= 0xB0 and < 0xB4)
            {
                if (Level.StandStill >= 0x28) ChangeTiles(slot, sinking: true);
                return;
            }
        }
    }

    /// <summary>
    /// Level 2's tile change at a feet probe's address: one row up, aligned to 4 tiles. The pattern (4 tiles per row) depends on the half of the nametable page, so rows never cross into the next page.
    /// One sinking pattern also sets an attribute byte.
    /// </summary>
    private void ChangeTiles(int slot, bool sinking)
    {
        int address = Probes.AddressAt(slot);
        byte hi = (byte)(address >> 8);
        byte lo = (byte)((address & 0xFC) - 0x20);
        int pattern = sinking ? 5 : 2;
        if ((lo & 0x80) == 0)
        {
            if (hi is 0x21 or 0x25) pattern = sinking ? 4 : 1;
        }
        else if (hi is 0x22 or 0x26) pattern = sinking ? 3 : 0;

        var tiles = Content.Scenes.ChangedBlocks[pattern];
        Video.Clear();
        for (int y = 0; y < tiles.Length; y += 4)
        {
            Video.Add(hi);
            Video.Add(lo);
            lo += 0x20;
            Video.Add(4);
            for (int i = 0; i < 4; i++) Video.Add(tiles[y + i]);
        }
        if (pattern == 4)
        {
            byte first = Video.Bytes[1];
            Video.Add((byte)(hi | 0x23));
            Video.Add((byte)(0xD0 | (first & 0x1C) >> 2 | ((first & 0x80) != 0 ? 8 : 0)));
            Video.Add(1);
            Video.Add(0xAA);
        }
        Level.VideoQueue = (byte)Video.Length;
        Level.StandStill = 0;
    }

    /// <summary>
    /// The level's own handler, picked by level number from a table in the fixed bank (rom-notes.md, "Milestone 6
    /// research"): level 1 sways and cycles colours, a few other levels cycle or change background colours; the rest
    /// do nothing here. Each change requests the background palette upload.
    /// </summary>
    private void LevelHandler()
    {
        var p = Level.Palette;
        bool knockback = (Player.Flags & PlayerFlags.HitKnockback) != 0;
        bool every16 = (Level.FrameCounter & 0x0F) == 0;
        byte page = Objects?.World.PlayerPage ?? 0;
        switch (RulesLevel)
        {
            case 1:
                LevelSway.Update(Level, Player, Player.Objects);
                if (!every16) return;
                (p[9], p[10], p[11]) = (p[10], p[11], p[9]);
                break;
            case 2:
                if (!every16) return;
                (p[5], p[6], p[7]) = (p[7], p[5], p[6]);
                break;
            case 3:
                // One colour depends on the map page; past page 16 the test compares with a different value than it
                // writes, so the upload is requested every frame there (as in the original).
                if (page >= 0x10)
                {
                    if (p[6] == 0x12) return;
                    p[6] = 0x22;
                }
                else
                {
                    if (p[6] == 0x39) return;
                    p[6] = 0x39;
                }
                break;
            case 9:
                if (page == 0x0A && p[6] != 0x30) (p[6], p[7]) = (0x30, 0x10);
                else if (page == 0x08 && p[6] != 0x37) (p[6], p[7]) = (0x37, 0x31);
                else return;
                break;
            case 0x0C:
                if (knockback || !every16) return;
                (p[13], p[14]) = (p[14], p[13]);
                break;
            case >= 4 and <= 0x0F: return;
            default: throw new NotSupportedException($"Level {Level.Level} (rules of level {RulesLevel}) has no handler in the original's table.");
        }
        Level.PaletteRequest = 0xFF;
    }

    /// <summary>
    /// The first tail routine of the play frame: on even frames while world flag bit 2 or 3 is set, the player code
    /// asks for a vertical scroll up by 1 px (the distance is left in $0076). In a level that does not scroll
    /// vertically the scroll is refused at once.
    /// </summary>
    private void TailScroll()
    {
        var world = Objects?.World;
        if (world == null || (world.WorldFlags & 0x0C) == 0 || (Level.FrameCounter & 1) != 0) return;
        Level.FadeTimer = 1;
        ScrollUp(1);
    }

    /// <summary>
    /// The vertical scroll down by <paramref name="amount"/> px (fixed bank). Refused (false) during the knockback, or
    /// at the level's last vertical page when no page boundary is crossed.
    /// </summary>
    public bool ScrollDown(int amount)
    {
        if ((Player.Flags & PlayerFlags.HitKnockback) != 0) return false;
        var objects = Objects!;
        byte old = Level.FineY;
        int sum = (byte)(amount + old);
        int register = 4;
        if (sum >= 0xF0)
        {
            sum = (byte)(sum + 0x10);
            Level.PageY++;
            objects.StepSpawnColumns(true);
            objects.StepSpawnColumns(true);
            register = objects.World.ColumnStep;   // the edge update leaves its step in the register the next test reads
        }
        else if (Level.PageY == Level.PageLimitY) return false;
        FinishVerticalStep(4, register, old, (byte)sum, amount);
        return true;
    }

    /// <summary>The vertical scroll up by <paramref name="amount"/> px (fixed bank); refused (false) above the level's first vertical page.</summary>
    public bool ScrollUp(int amount)
    {
        var objects = Objects!;
        byte old = Level.FineY;
        int sum = old - amount;
        int register = 8;
        if (sum < 0)
        {
            sum = (byte)(sum - 0x10);
            if (Level.PageY == 0) return false;
            objects.StepSpawnColumns(false);
            objects.StepSpawnColumns(false);
            Level.PageY--;
            register = objects.World.ColumnStep;
        }
        FinishVerticalStep(8, register, old, (byte)sum, amount);
        return true;
    }

    /// <summary>
    /// The common end of a vertical scroll step. <paramref name="register"/> is what the original tests to pick the
    /// direction of the spawning edges' extra step: the direction code, or the edge step left behind by a page change.
    /// </summary>
    private void FinishVerticalStep(int code, int register, byte oldY, byte newY, int amount)
    {
        var objects = Objects!;
        if (((oldY ^ newY) & 8) != 0)
        {
            objects.StepSpawnColumns((register & 5) != 0);
            Scroll!.BuildStrip(code, Level.FineX, newY, oldY);
            objects.SpawnForScroll(code, newY);
        }
        else Scroll!.FlushAttributes();
        Level.FineY = newY;
        Level.PpuCtrl = (byte)((Level.PpuCtrl & 0xFC) | Level.Nametable);
        objects.ShiftForScroll(code, amount);
        Level.ScrollsThisFrame++;
    }

    /// <summary>Some jobs wait while the video queue ($006C) holds this many bytes or more.</summary>
    private const int Busy = 0x1D;

    /// <summary>The deferred palette uploads of the end of a frame (also run by the contest): sprite colours, then background colours, while the queue has room.</summary>
    public void DeferredPaletteJobs()
    {
        if (Jobs == null) return;
        if (Video.Length < Busy && (Level.OtherRequest & 0x40) != 0)
        {
            Jobs.QueuePalette(Video, 0x10, 0x10);
            Level.OtherRequest = 0;
        }
        if (Video.Length < Busy && (Level.PaletteRequest & 0x40) != 0)
        {
            Jobs.QueuePalette(Video, 0x00, 0x10);
            Level.PaletteRequest = 0;
        }
        Level.VideoQueue = (byte)Video.Length;
    }

    /// <summary>The attribute row of the last new column goes into the queue (frames and scroll steps without a new column).</summary>
    private void FlushAttributes()
    {
        Scroll?.FlushAttributes();
        Level.VideoQueue = (byte)Video.Length;
    }

    /// <summary>
    /// The jobs at the end of the play frame that wait while the queue is busy: the sprite palette upload (requested
    /// by power-ups), the background palette upload (requested by the level's colour cycling), then one status bar
    /// redraw.
    /// </summary>
    private void DeferredVideoJobs()
    {
        if (Jobs == null) return;
        DeferredPaletteJobs();
        if (Video.Length < Busy)
        {
            int job = Objects!.ServeStatusRequest();
            if (job >= 0) Jobs.Queue(job, Video);
        }
        Level.VideoQueue = (byte)Video.Length;
    }
}

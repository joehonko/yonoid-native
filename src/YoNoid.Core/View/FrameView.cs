namespace YoNoid.Core.View;

/// <summary>Camera and scroll state of the play field (rom-notes.md, scroll). Camera X in level pixels = Page * 256 + FineX.</summary>
public struct CameraView
{
    public byte Page, FineX, PageY, FineY;
    /// <summary>The scroll's nametable bit ($0060 bit 0).</summary>
    public byte Nametable;
    public bool VerticalScrolling;
    /// <summary>The status bar split ($7A, valid while <see cref="SplitOn"/>).</summary>
    public byte SplitLine;
    public bool SplitOn;
    /// <summary>The last page the camera reaches in this part of the level ($0090), and which horizontal part it is (1 = after level 6's or 9's climb).</summary>
    public byte PageLimit, AreaPart;
    /// <summary>The screen scrolls by itself (level 7, world flag bit 6).</summary>
    public bool SelfScrolling;
    public int CameraX => Page * 256 + FineX;
}

/// <summary>The level and the CHR banks in force. What the background shows is in <see cref="FrameView.Background"/>.</summary>
public struct LevelLayerView
{
    public byte Level;
    public byte BackgroundChr, SpriteChr;
    public byte PpuMask;
}

/// <summary>
/// The status bar and scene numbers. Raw tiles are always filled. The decoded numbers read the same tiles the way the
/// logic writes them (digit tiles $30-$39 on the top row, $40-$49 below); a value is -1 when its tiles are not digits
/// (a title or story screen, the time-out blink).
/// </summary>
public sealed class HudView
{
    public byte[] StatusTiles { get; } = new byte[0x40];
    public byte[] TimerTiles { get; } = new byte[9];
    public byte[] TallyTiles { get; } = new byte[12];
    public byte[] MagicIcon { get; } = new byte[6];

    /// <summary>Lives left: two digits at $04B1-$04B2.</summary>
    public int Lives;
    /// <summary>Score: five digits at $04DA-$04DE.</summary>
    public int Score;
    /// <summary>The level timer as displayed: three digits at $07D1-$07D3.</summary>
    public int Timer;
    /// <summary>Selected magic power ($D7: $80, $40, $20, $10; 0 = none), scrolls collected ($DD, 0-20) and power-up time left ($DB).</summary>
    public byte Magic, Scrolls, PowerTime;

    /// <summary>Fills <see cref="Lives"/>, <see cref="Score"/> and <see cref="Timer"/> from the raw tiles (the frame view builder takes them from the world state).</summary>
    public void Decode()
    {
        Lives = Objects.WorldState.Digits(StatusTiles, Objects.StatusBar.LivesOnes - 1, 2);
        Score = Objects.WorldState.Digits(StatusTiles, Objects.StatusBar.ScoreTop + 1, 5);
        Timer = Objects.WorldState.Digits(TimerTiles, 1, 3);
    }
}

/// <summary>Screen effects. Fades and colour cycling are palette writes in the original, so the live palette is their truth.</summary>
public sealed class EffectsView
{
    /// <summary>Current colours: 16 background then 16 sprite entries (colour index 0-63).</summary>
    public byte[] Palette { get; } = new byte[32];
    public byte FadeStep, FadeHalf, PaletteNumber;
    /// <summary>Level 1 sway counter ($E0).</summary>
    public byte Sway;
    public bool Paused;
    /// <summary>The picture is off or the screen is being set up: show black.</summary>
    public bool PictureOff;
}

/// <summary>What the original's sprite list builder needs besides the entities: its two priority slots, the flicker rotation and the layout set.</summary>
public struct SpriteOrderView
{
    public byte FirstSlot, SecondSlot, Rotation, LevelSetOverride;
    /// <summary>How many leading entries of <see cref="FrameView.Entities"/> the original draws in order (the priority slots, 0-2); the rest are interleaved.</summary>
    public int SequentialCount;
    /// <summary>
    /// The first hardware sprite, which the list builder leaves alone: the screen set-up puts the status bar split's marker
    /// there (list Y = split line, tile 0, behind the background, X 0) or hides it (Y $F4); before any set-up it holds
    /// whatever was there. It is drawn and counts towards the 8 sprites per line like any other. Raw list bytes.
    /// </summary>
    public byte MarkerY, MarkerTile, MarkerAttribute, MarkerX;
}

/// <summary>
/// What is on screen after one logic step, in game terms. Built by <see cref="FrameViewBuilder"/>; the buffers are
/// reused, so a view is valid until the next build. The classic PPU path does not use it.
/// </summary>
public sealed class FrameView
{
    public const int MaxEntities = 16;

    public SceneKind Scene;
    public byte Mode, SubMode;
    /// <summary>Counts the views built (one per logic step that draws): the clock presentation-side timing (pack animations) runs on.</summary>
    public int Tick;
    public CameraView Camera;
    public LevelLayerView Level;
    public BackgroundView Background { get; } = new();
    public EntityView[] Entities { get; } = new EntityView[MaxEntities];
    public int EntityCount;
    public SpriteOrderView Order;
    public HudView Hud { get; } = new();
    public EffectsView Effects { get; } = new();

    public ReadOnlySpan<EntityView> EntitySpan => Entities.AsSpan(0, EntityCount);

    /// <summary>
    /// Objects waiting just beside the screen (flags <c>$41/$C1</c>): the logic runs them, but the original never draws
    /// them. Only a picture wider than the original's (widescreen, decision 0003) shows them; see <see cref="OffScreen"/>.
    /// In slot order; <see cref="EntityView.Priority"/> continues after the drawn entities.
    /// </summary>
    public EntityView[] Waiting { get; } = new EntityView[MaxEntities];
    public int WaitingCount;
    public ReadOnlySpan<EntityView> WaitingSpan => Waiting.AsSpan(0, WaitingCount);

    /// <summary>
    /// Objects above the screen, which the original never draws: Noid and level 1's objects pushed off the top (flags
    /// <c>$81</c>), and objects waiting above (<c>$31</c>). Their true Y is the byte - 256. Only a picture with space above
    /// the level (decision 0014) shows them. In slot order.
    /// </summary>
    public EntityView[] Above { get; } = new EntityView[MaxEntities];
    public int AboveCount;
    public ReadOnlySpan<EntityView> AboveSpan => Above.AsSpan(0, AboveCount);

    /// <summary>
    /// Objects the game has not created yet, right of the screen (N23, decision 0016): only a wide picture draws them,
    /// standing still at their starting place. Filled when the view is built with a background margin.
    /// </summary>
    public List<Objects.ObjectAhead> Ahead { get; } = [];

    /// <summary>The contact boxes of this step (player, yo-yo, objects); none when the logic skipped its contact checks.</summary>
    public HitBoxView[] HitBoxes { get; } = new HitBoxView[18];
    public int HitBoxCount;
    public ReadOnlySpan<HitBoxView> HitBoxSpan => HitBoxes.AsSpan(0, HitBoxCount);
}

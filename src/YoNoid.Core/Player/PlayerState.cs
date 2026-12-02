namespace YoNoid.Core.Player;

/// <summary>
/// Controller bits as the original stores them (rom-notes.md, RAM map $0065/$0067).
/// </summary>
[Flags]
public enum Buttons : byte
{
    None = 0,
    Right = 0x01, Left = 0x02, Down = 0x04, Up = 0x08,
    Start = 0x10, Select = 0x20, B = 0x40, A = 0x80,
}

/// <summary>
/// Magic powers and item powers: the selected magic ($00D7) is one bit, copied to the active powers ($00DE) when it is
/// cast; items set the others (rom-notes.md, classic "Milestone 5 research"; meanings from the code that tests them).
/// </summary>
[Flags]
public enum Powers : byte
{
    None = 0,
    /// <summary>Item $F5: faster walking and jumping, no objects spawn, its own music.</summary>
    Fast = 0x01,
    /// <summary>(classic) never set by the ported code.</summary>
    Bit1 = 0x02,
    /// <summary>Item $F4: the helper object rises in passes (the player and objects wait).</summary>
    Helper = 0x04,
    /// <summary>Item $F6: an object floats above the player.</summary>
    Halo = 0x08,
    /// <summary>Magic $10: the long string (bigger yo-yo reach, hits defeat at once).</summary>
    LongString = 0x10,
    /// <summary>Magic $20: the screen and the player shake; objects wait.</summary>
    Tremor = 0x20,
    /// <summary>Magic $40 (classic, partly understood): faster walking and jumping, one sprite colour turned black.</summary>
    Magic40 = 0x40,
    /// <summary>Magic $80: palette flashes; enemies turn into points.</summary>
    Flash = 0x80,
}

/// <summary>The camera mode bits ($0077).</summary>
[Flags]
public enum CameraModes : byte
{
    None = 0,
    /// <summary>Bit 0: the second set of dead-zone edges.</summary>
    SecondEdges = 0x01,
    /// <summary>Bit 1 (classic): with bit 2, the scroll shifts every slot, the player too.</summary>
    Bit1 = 0x02,
    /// <summary>Bit 2 (classic): scroll shifts include the player; the screen data does not set the facing; no fade-in.</summary>
    Bit2 = 0x04,
    /// <summary>Bit 4: no objects spawn (set during screen set-ups).</summary>
    NoSpawning = 0x10,
    /// <summary>Bit 5: in the air the ahead probe goes to a fixed height.</summary>
    FixedAirProbe = 0x20,
    /// <summary>Bit 6: the demo (any button returns to the title).</summary>
    Demo = 0x40,
    /// <summary>Bit 7: vertical scrolling.</summary>
    Vertical = 0x80,
}

/// <summary>The game modes ($0070; rom-notes.md, classic "Game modes and the play frame" and "Level ends").</summary>
public enum GameMode : byte
{
    Title = 0,
    /// <summary>A new game: picks the level to start.</summary>
    NewGame = 1,
    /// <summary>A level: map screen and set-up (sub-modes 0-6), then play (7).</summary>
    Level = 2,
    LevelClear = 3,
    /// <summary>The hidden whack-a-mole minigame of item $F0 (screen 2; N10b).</summary>
    Minigame = 4,
    /// <summary>Fade out, then the mode chosen after a lost life.</summary>
    Transition = 5,
    /// <summary>Knocked down: landed from a hit knockback, or crushed.</summary>
    KnockedDown = 6,
    GameOver = 7,
    /// <summary>Fell off the screen.</summary>
    FellOff = 8,
    Drowned = 9,
    /// <summary>The pizza contest.</summary>
    Contest = 0x0A,
    Story = 0x0B,
    /// <summary>(classic) a story-like mode whose Start returns to the title; not identified.</summary>
    Mode12 = 0x0C,
    Ending = 0x0D,
}

/// <summary>The player's state bits ($00A6; rom-notes.md, classic "Milestone 4 research" and N6).</summary>
[Flags]
public enum PlayerFlags : byte
{
    None = 0,
    /// <summary>Blinking after a hit or a respawn.</summary>
    Blinking = 0x01,
    /// <summary>Item $F5's power is on: no objects spawn.</summary>
    NoSpawns = 0x02,
    /// <summary>The level timer ran out.</summary>
    TimedOut = 0x04,
    /// <summary>Narrow feet probes (on a ledge's edge).</summary>
    NarrowFeet = 0x08,
    /// <summary>Thrown back by a hit.</summary>
    HitKnockback = 0x10,
    /// <summary>(classic) never seen set; meaning unknown.</summary>
    Bit5 = 0x20,
    /// <summary>The throwing pose is running (also a power-up state).</summary>
    Throwing = 0x40,
    InAir = 0x80,
}

/// <summary>Facing or the direction last held (the original's 0 and 1).</summary>
public enum Direction : byte { Right = 0, Left = 1 }

public static class DirectionExtensions
{
    public static Direction Opposite(this Direction d) => (Direction)((byte)d ^ 1);   // (the original flips bit 0)
}

/// <summary>
/// The player's variables, one field per byte of the original's RAM (addresses in the comments; meanings and status
/// in rom-notes.md, "Milestone 4 research"). Bytes stay bytes so that the original's 8-bit wrap-around and
/// comparisons carry over unchanged.
/// </summary>
public sealed class PlayerState
{
    /// <summary>The object table; the player is slot 0.</summary>
    public ObjectTable Objects { get; } = new();

    /// <summary>The player's centre in level pixels (slot 0 of the object table; <see cref="ScreenX"/> is its screen byte).</summary>
    public int LevelX => Objects[0].LevelX;
    /// <summary>The player's feet in level pixels.</summary>
    public int LevelY => Objects[0].LevelY;

    /// <summary>$0610: screen X of the player's centre.</summary>
    public byte ScreenX { get => Objects[0].X; set => Objects[0].X = value; }
    /// <summary>$0620: screen Y of the player's feet.</summary>
    public byte ScreenY { get => Objects[0].Y; set => Objects[0].Y = value; }
    /// <summary>$0600: object flags of slot 0 (bit 7: off screen, feet probes return 0; bit 1 toggles while blinking).</summary>
    public byte ObjectFlags { get => Objects[0].ClassicFlags; set => Objects[0].ClassicFlags = value; }
    /// <summary>$0630: sprite frame of slot 0 (the player's picture; +$10 = last held direction left).</summary>
    public byte SpriteFrame { get => (byte)Objects[0].Frame; set => Objects[0].Frame = value; }
    /// <summary>$0602: the yo-yo's object flags (slot 2); not 0 while it is out.</summary>
    public byte YoyoFlags { get => Objects[2].ClassicFlags; set => Objects[2].ClassicFlags = value; }

    // Walking.
    /// <summary>$00A5: horizontal speed in 1/32 px per frame.</summary>
    public byte Speed;
    /// <summary>$00A7: top speed (40 in level 1).</summary>
    public byte MaxSpeed;
    /// <summary>$00C8: walking acceleration (4 in level 1; 3 is used in the air).</summary>
    public byte Acceleration;
    /// <summary>$00CA: horizontal fraction, 1/32 px.</summary>
    public byte FractionX;
    /// <summary>$00A3: signed whole-pixel step this frame (positive = right), applied after the objects' turn.</summary>
    public byte StepX;
    /// <summary>(classic) $00A4: cleared every frame with the step (purpose unknown).</summary>
    public byte StepXHigh;
    /// <summary>$0078: direction last held (0 right, 1 left).</summary>
    public Direction HeldDirection;
    /// <summary>$0079: facing (0 right, 1 left).</summary>
    public Direction Facing;
    /// <summary>$00A2: frames walking, stops at 128.</summary>
    public byte WalkTimer;
    /// <summary>$00CB: pixels walked, drives the walking animation.</summary>
    public byte WalkDistance;
    /// <summary>$00A6: the player's state bits.</summary>
    public PlayerFlags Flags;
    /// <summary>(classic) $0075: cleared every frame; when set, the fall step is skipped (what sets it is not traced yet).</summary>
    public byte Bumped;
    /// <summary>$00DF: the push a slope leaves (bit 7 towards the left, bit 6 towards the right; levels 3, 5, 13).</summary>
    public byte SurfacePush;
    /// <summary>$00C7: the half pixel carried between steps on gentle slopes.</summary>
    public byte SlopeHalf;
    /// <summary>$00F7: the tile the ahead probe last hit as a wall.</summary>
    public byte WallTile;

    // Hit and power-ups (only what the player's movement reads).
    /// <summary>$00A8: blink countdown after a hit.</summary>
    public byte BlinkTimer;
    /// <summary>
    /// N13 (not the original's RAM): the blink is the one after a restart at a checkpoint, not after a hit, so standing
    /// keeps Noid's own colours (the original's hurt colours are never put back once he stands).
    /// </summary>
    public bool RestartBlinking;
    /// <summary>$00DE: the powers active now (a magic in use, or an item power).</summary>
    public Powers PowerUps;
    /// <summary>$00D0: short landing pose timer.</summary>
    public byte LandingTimer;

    // Jumping and falling.
    /// <summary>$00C4: a jump is rising (not 0).</summary>
    public byte Jumping;
    /// <summary>$00C5: vertical speed in 1/8 px per frame (32 = resting value and fall cap).</summary>
    public byte VerticalSpeed;
    /// <summary>$00CC: vertical fraction, 1/8 px.</summary>
    public byte FractionY;
    /// <summary>$00B0: frames in the air (2 at a jump's start, 8 once a jump can no longer be cut short).</summary>
    public byte AirCounter;
    /// <summary>$00CE: vertical speed a jump starts with (32 normally).</summary>
    public byte JumpSpeed;
    /// <summary>$00B1: gravity applies on frames where (frame counter AND 7) is below this (8 = every frame).</summary>
    public byte GravityRate;
    /// <summary>$00CF: when not 0 a jump cannot be cut short (not set in level 1).</summary>
    public byte JumpLocked;
    /// <summary>(classic) $00CD: cleared when a jump starts (purpose unknown).</summary>
    public byte JumpCleared;
    /// <summary>$00D8: which foot probe (1 right, 2 left) last found ground.</summary>
    public byte GroundFoot;
    /// <summary>$00DA: frames of the narrow-feet slide before falling.</summary>
    public byte SlideCounter;
    /// <summary>$00B3: fall state used by the landing (0, 1, or $FF after a long fall).</summary>
    public byte FallState;
    /// <summary>$00B4: bits 7 / 6 make falls / rises move on screen even when the camera could scroll (not set in level 1).</summary>
    public byte DirectMove;
    /// <summary>(classic) $00AC and $00C6: cleared at a landing (purpose unknown).</summary>
    public byte LandingClearA, LandingClearB;

    // Animation.
    /// <summary>$00B5: walking animation step 0-3.</summary>
    public byte WalkStep;

    // The yo-yo.
    /// <summary>$00C1: frames left of the throwing pose (20 at a throw); bit 6 of <see cref="Flags"/> is set while it runs.</summary>
    public byte ThrowTimer;

    // Riding an object (not used in level 1): $00D1 is the slot being stood on, $0640/$0650 per-slot behaviour bytes.
    /// <summary>$00D1.</summary>
    public byte RiddenSlot;

    public bool IsInAir => (Flags & PlayerFlags.InAir) != 0;
}

/// <summary>
/// Scroll and level settings that the player's routines read or change (rom-notes.md, "Milestone 4 research").
/// Camera X in level pixels is <see cref="Page"/> * 256 + <see cref="FineX"/>.
/// </summary>
public sealed class LevelState
{
    /// <summary>$006F: frame counter, +1 at the start of every frame's logic.</summary>
    public byte FrameCounter;
    /// <summary>$00A9: level number (1 = level 1).</summary>
    public byte Level = 1;
    /// <summary>$0062: horizontal fine scroll.</summary>
    public byte FineX;
    /// <summary>$0092: horizontal scroll page (camera X / 256).</summary>
    public byte Page;
    /// <summary>$0090: last page the camera may scroll into.</summary>
    public byte PageLimit;
    /// <summary>$009E: nametable bit of the scroll.</summary>
    public byte Nametable;
    /// <summary>$0060: copy of PPUCTRL (its low bits are the scroll nametable).</summary>
    public byte PpuCtrl;
    /// <summary>$0063: vertical scroll.</summary>
    public byte FineY;
    /// <summary>$0077: camera mode bits (bit 7: vertical scrolling; bit 0: second set of dead-zone edges).</summary>
    public CameraModes CameraMode;
    /// <summary>$0094 / $0095: solid tile range [from, before) for the feet; $0096: lower bound used by the ahead probe in the air.</summary>
    public byte SolidFrom = 0xB4, SolidBefore = 0xC0, SolidFromInAir = 0xB4;
    /// <summary>$00A0: number of scroll steps this frame (the original flushes its video buffer only when 0).</summary>
    public byte ScrollsThisFrame;
    /// <summary>$00E0: level 1's sway counter (the whole scene bobs up and down; rom-notes "Milestone 4 research").</summary>
    public byte SwayCounter;
    /// <summary>$00E1: set to 1 by an object script command that restarts the sway (with $00E0 = 0); other readers are in the game-mode code (Hypothesis: sway direction / restart flag).</summary>
    public byte SwayRestart;
    /// <summary>
    /// $0076: frames until the next fade step (counts to 6); the set-up leaves a descriptor offset in it, and the
    /// vertical scroll calls of the player code store their distance in it.
    /// </summary>
    public byte FadeTimer;
    /// <summary>$006C: bytes in the video update queue this frame (emptied in every vblank). Some jobs wait while it holds $1D or more.</summary>
    public byte VideoQueue;
    /// <summary>$009F: size of the new column's attribute job, queued on the next frame without a column (0 = none).</summary>
    public byte PendingAttributes;
    /// <summary>$05FF / $05FE: deferred video jobs (bit 6: the palette upload; another job set by power-ups), done when the queue has room.</summary>
    public byte PaletteRequest, OtherRequest;
    /// <summary>$0084/$0085: map pointer of the scroll code (moves one map column or row per 32 px).</summary>
    public int MapPointer;
    /// <summary>$0086/$0087 and $0088/$0089: the screen's block colour table and block graphics table (16 tiles per block).</summary>
    public int BlockColours, BlockGraphics;
    /// <summary>$008F: PRG bank of the current screen's data (1 for level 1).</summary>
    public byte Bank = 1;
    /// <summary>$0091 / $0093: last vertical page / current vertical page (vertical screens).</summary>
    public byte PageLimitY, PageY;
    /// <summary>$0580-$05BF: the attribute job being prepared for the last new column or row (size in <see cref="PendingAttributes"/>).</summary>
    public byte[] AttributeJob { get; } = new byte[0x40];
    /// <summary>$0430-$04AF: shadow copy of both nametables' attribute bytes (index = the attribute byte's position 0-63 in its nametable, + 64 for the second nametable).</summary>
    public byte[] AttributeShadow { get; } = new byte[0x80];
    /// <summary>$0180-$01BF: the palette buffer (16 background, 16 sprite colours, uploaded by screen jobs), then a backup of the background colours ($01A0, its last byte starts as $FF) and spare sprite colours ($01B2). Index = address - $0180.</summary>
    public byte[] Palette { get; } = new byte[0x40];
    /// <summary>$0070: game mode.</summary>
    public GameMode Mode = GameMode.Level;
    /// <summary>$0071: the step inside the game mode (in <see cref="GameMode.Level"/>: 0-6 map screen and set-up, 7 = play).</summary>
    public byte SubMode = PlaySubMode;

    /// <summary>The level mode's sub-mode of normal play.</summary>
    public const byte PlaySubMode = 7;

    /// <summary>Normal play: <see cref="GameMode.Level"/>, sub-mode 7.</summary>
    public bool IsPlaying => Mode == GameMode.Level && SubMode == PlaySubMode;
    /// <summary>$00D5: a timer set when the player falls out (used by the death sequence; M5).</summary>
    public byte DeathTimer;
    /// <summary>$00DC: set to 10 when the player falls out (also a counter of the level 2 crumbling tiles).</summary>
    public byte StandStill;
    /// <summary>$0083: when set the game ignores the controller (Hypothesis: demo mode).</summary>
    public byte IgnoreInput;
    /// <summary>$008C: set to 2 at a yo-yo throw; read by the sprite list builder (Hypothesis: sprite order; M5).</summary>
    public byte SpriteOrderHint;
    /// <summary>$00BD: set to 120 with the blink timer when the player is hurt (reader not traced yet).</summary>
    public byte HurtTimer;

    public int CameraX => Page * 256 + FineX;

    /// <summary>
    /// Vertical camera in level pixels: pages of 240 lines (the vertical scroll skips 16 at a page change). Scroll values
    /// $F0-$FF are never a position in a page: they are -16 to -1 (the Tremor shake wraps the scroll from 0 to $FF).
    /// </summary>
    public int CameraY => PageY * 240 + (FineY >= 0xF0 ? FineY - 256 : FineY);
}

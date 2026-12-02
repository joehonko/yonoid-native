using YoNoid.Core.Objects;
using YoNoid.Core.Player;

namespace YoNoid.Core.Game;

/// <summary>
/// The scene screens (pizza contest, story screens, ending) work on the original's bytes directly: <see cref="Mem"/>
/// is a view of the 2 KB of RAM in which every address that the rest of the game models with a named field is an
/// alias of that field (see <see cref="SceneRam"/>). The aliases are listed once here.
/// </summary>
public sealed partial class GameFlow
{
    /// <summary>The original's RAM as the scene screens see it.</summary>
    public SceneRam Mem { get; } = new();

    private void RegisterSceneAliases()
    {
        void Al(int address, Func<byte> get, Action<byte> set) => Mem.Alias(address, get, set);
        void Array(int address, byte[] array, int first = 0, int count = -1)
        {
            if (count < 0) count = array.Length - first;
            for (int i = first; i < first + count; i++)
            {
                int index = i;
                Al(address + index, () => array[index], v => array[index] = v);
            }
        }

        // The object table: one 16-byte column of $0600-$06FF per field.
        for (int c = 0; c < GameObject.ClassicColumns.Length; c++)
            for (int s = 0; s < ObjectTable.Slots; s++)
            {
                var (get, set) = GameObject.ClassicColumns[c];
                var o = Player.Objects[s];
                Al(0x0600 + c * 16 + s, () => get(o), v => set(o, v));
            }

        // Level and scroll state.
        Al(0x60, () => Level.PpuCtrl, v => Level.PpuCtrl = v);
        Al(0x61, () => Flow.PpuMask, v => Flow.PpuMask = v);
        Al(0x62, () => Level.FineX, v => Level.FineX = v);
        Al(0x63, () => Level.FineY, v => Level.FineY = v);
        Al(0x6A, () => Flow.Paused, v => Flow.Paused = v);
        Al(0x6E, () => Flow.SplitOn, v => Flow.SplitOn = v);
        Al(0x6F, () => Level.FrameCounter, v => Level.FrameCounter = v);
        Al(0x70, () => (byte)Level.Mode, v => Level.Mode = (GameMode)v);
        Al(0x71, () => Level.SubMode, v => Level.SubMode = v);
        Al(0x76, () => Level.FadeTimer, v => Level.FadeTimer = v);
        Al(0x77, () => (byte)Level.CameraMode, v => Level.CameraMode = (CameraModes)v);
        Al(0x7A, () => Flow.SplitLine, v => Flow.SplitLine = v);
        Al(0x80, () => Flow.PaletteNumber, v => Flow.PaletteNumber = v);
        Al(0x83, () => Level.IgnoreInput, v => Level.IgnoreInput = v);
        Al(0x8C, () => Level.SpriteOrderHint, v => Level.SpriteOrderHint = v);
        Al(0x8F, () => Level.Bank, v => Level.Bank = v);
        Al(0x90, () => Level.PageLimit, v => Level.PageLimit = v);
        Al(0x91, () => Level.PageLimitY, v => Level.PageLimitY = v);
        Al(0x92, () => Level.Page, v => Level.Page = v);
        Al(0x93, () => Level.PageY, v => Level.PageY = v);
        Al(0x94, () => Level.SolidFrom, v => Level.SolidFrom = v);
        Al(0x95, () => Level.SolidBefore, v => Level.SolidBefore = v);
        Al(0x96, () => Level.SolidFromInAir, v => Level.SolidFromInAir = v);
        Al(0x97, () => World.RightColumn, v => World.RightColumn = v);
        Al(0x98, () => World.ColumnStep, v => World.ColumnStep = v);
        Al(0x99, () => World.LeftColumn, v => World.LeftColumn = v);
        Al(0x9A, () => (byte)World.ObjectList, v => World.ObjectList = (ushort)(World.ObjectList & 0xFF00 | v));
        Al(0x9B, () => (byte)(World.ObjectList >> 8), v => World.ObjectList = (ushort)(World.ObjectList & 0xFF | v << 8));
        Al(0x9C, () => (byte)World.SecondObjectList, v => World.SecondObjectList = (ushort)(World.SecondObjectList & 0xFF00 | v));
        Al(0x9D, () => (byte)(World.SecondObjectList >> 8), v => World.SecondObjectList = (ushort)(World.SecondObjectList & 0xFF | v << 8));
        Al(0x9E, () => Level.Nametable, v => Level.Nametable = v);
        Al(0x9F, () => Level.PendingAttributes, v => Level.PendingAttributes = v);
        Al(0xA0, () => Level.ScrollsThisFrame, v => Level.ScrollsThisFrame = v);
        Al(0xA9, () => Level.Level, v => Level.Level = v);
        Al(0xAD, () => Flow.NextMode, v => Flow.NextMode = v);
        Al(0xAE, () => Flow.NextSubMode, v => Flow.NextSubMode = v);
        Al(0xBC, () => Flow.PlayerByte, v => Flow.PlayerByte = v);
        Al(0xBD, () => Level.HurtTimer, v => Level.HurtTimer = v);
        Al(0xD5, () => Level.DeathTimer, v => Level.DeathTimer = v);
        Al(0xDC, () => Level.StandStill, v => Level.StandStill = v);
        Al(0xE0, () => Level.SwayCounter, v => Level.SwayCounter = v);
        Al(0xE1, () => Level.SwayRestart, v => Level.SwayRestart = v);
        Al(0x6C, () => Level.VideoQueue, v => Level.VideoQueue = v);

        // The player's variables.
        Al(0x75, () => Player.Bumped, v => Player.Bumped = v);
        Al(0x78, () => (byte)Player.HeldDirection, v => Player.HeldDirection = (Direction)v);
        Al(0x79, () => (byte)Player.Facing, v => Player.Facing = (Direction)v);
        Al(0xA2, () => Player.WalkTimer, v => Player.WalkTimer = v);
        Al(0xA3, () => Player.StepX, v => Player.StepX = v);
        Al(0xA4, () => Player.StepXHigh, v => Player.StepXHigh = v);
        Al(0xA5, () => Player.Speed, v => Player.Speed = v);
        Al(0xA6, () => (byte)Player.Flags, v => Player.Flags = (PlayerFlags)v);
        Al(0xA7, () => Player.MaxSpeed, v => Player.MaxSpeed = v);
        Al(0xA8, () => Player.BlinkTimer, v => Player.BlinkTimer = v);
        Al(0xAC, () => Player.LandingClearA, v => Player.LandingClearA = v);
        Al(0xB0, () => Player.AirCounter, v => Player.AirCounter = v);
        Al(0xB1, () => Player.GravityRate, v => Player.GravityRate = v);
        Al(0xB3, () => Player.FallState, v => Player.FallState = v);
        Al(0xB4, () => Player.DirectMove, v => Player.DirectMove = v);
        Al(0xB5, () => Player.WalkStep, v => Player.WalkStep = v);
        Al(0xC1, () => Player.ThrowTimer, v => Player.ThrowTimer = v);
        Al(0xC4, () => Player.Jumping, v => Player.Jumping = v);
        Al(0xC5, () => Player.VerticalSpeed, v => Player.VerticalSpeed = v);
        Al(0xC6, () => Player.LandingClearB, v => Player.LandingClearB = v);
        Al(0xC7, () => Player.SlopeHalf, v => Player.SlopeHalf = v);
        Al(0xC8, () => Player.Acceleration, v => Player.Acceleration = v);
        Al(0xCA, () => Player.FractionX, v => Player.FractionX = v);
        Al(0xCB, () => Player.WalkDistance, v => Player.WalkDistance = v);
        Al(0xCC, () => Player.FractionY, v => Player.FractionY = v);
        Al(0xCD, () => Player.JumpCleared, v => Player.JumpCleared = v);
        Al(0xCE, () => Player.JumpSpeed, v => Player.JumpSpeed = v);
        Al(0xCF, () => Player.JumpLocked, v => Player.JumpLocked = v);
        Al(0xD0, () => Player.LandingTimer, v => Player.LandingTimer = v);
        Al(0xD1, () => Player.RiddenSlot, v => Player.RiddenSlot = v);
        Al(0xD8, () => Player.GroundFoot, v => Player.GroundFoot = v);
        Al(0xDA, () => Player.SlideCounter, v => Player.SlideCounter = v);
        Al(0xDE, () => (byte)Player.PowerUps, v => Player.PowerUps = (Powers)v);
        Al(0xDF, () => Player.SurfacePush, v => Player.SurfacePush = v);
        Al(0xF7, () => Player.WallTile, v => Player.WallTile = v);

        // The object system's variables.
        Al(0x7B, () => World.SecondSpriteSlot, v => World.SecondSpriteSlot = v);
        Al(0x81, () => World.FurthestColumn, v => World.FurthestColumn = v);
        Al(0x82, () => World.ColumnHigh, v => World.ColumnHigh = v);
        Al(0xAA, () => World.StunLength, v => World.StunLength = v);
        Al(0xB6, () => World.StatusRequests, v => World.StatusRequests = v);
        Al(0xBE, () => World.PlayerPage, v => World.PlayerPage = v);
        Al(0xBF, () => World.PlayerColumnInPage, v => World.PlayerColumnInPage = v);
        Al(0xC0, () => World.CameraColumn, v => World.CameraColumn = v);
        Al(0xD3, () => World.WorldFlags, v => World.WorldFlags = v);
        Al(0xD4, () => World.ItemFlags, v => World.ItemFlags = v);
        Al(0xD7, () => (byte)World.Magic, v => World.Magic = (Powers)v);
        Al(0xDB, () => World.PowerTime, v => World.PowerTime = v);
        Al(0xDD, () => World.Scrolls, v => World.Scrolls = v);
        Al(0xE2, () => World.TimerTick, v => World.TimerTick = v);
        Al(0xE3, () => World.ItemCounter, v => World.ItemCounter = v);
        Al(0xFC, () => World.LowSlotGone, v => World.LowSlotGone = v);
        Al(0x0321, () => World.Music, v => World.Music = v);
        Al(0x0706, () => World.UseSecondList, v => World.UseSecondList = v);
        for (int s = ObjectSystem.FirstEnemySlot; s < ObjectTable.Slots; s++)
        {
            var o = Player.Objects[s];
            Al(0x0352 + s, () => o.Stun, v => o.Stun = v);
            Al(0x0360 + s, () => o.BoxLeft, v => o.BoxLeft = v);
            Al(0x0370 + s, () => o.BoxRight, v => o.BoxRight = v);
            Al(0x0380 + s, () => o.BoxTop, v => o.BoxTop = v);
            Al(0x0390 + s, () => o.Hits, v => o.Hits = v);
        }
        Array(0x0773, World.Gone);
        Array(0x07D0, World.TimerTiles);
        Array(WorldState.StatusTilesAt, World.StatusTiles);
        Array(0x03F0, World.MagicIcon);
        Array(0x0730, World.TallyTiles);
        Array(0x0180, Level.Palette);

        // Where the sprite builder stopped (the minigame's slot search reads it).
        Al(0x13, () => _spriteEnd, v => _spriteEnd = v);
        Al(0xA1, () => _probeNext, v => _probeNext = v);
        // The screen descriptor's address (low byte; the high byte is the player's $0075); the minigame keeps its schedule there.
        Al(0x74, () => _pointer74, v => _pointer74 = v);

        // The flow variables.
        Al(0xB7, () => Flow.FadeStep, v => Flow.FadeStep = v);
        Al(0xB9, () => Flow.FadeHalf, v => Flow.FadeHalf = v);
        Al(0xB4, () => Player.DirectMove, v => Player.DirectMove = v);
        Al(0xBA, () => Flow.ClearedBA, v => Flow.ClearedBA = v);
        Al(0xBB, () => Flow.ClearedBB, v => Flow.ClearedBB = v);
        Al(0xC2, () => Flow.ClearedC2, v => Flow.ClearedC2 = v);
        Al(0xC3, () => Flow.StartBlink, v => Flow.StartBlink = v);
        Al(0xD6, () => Flow.CrushStep, v => Flow.CrushStep = v);
        Al(0xD9, () => Flow.DeathPage, v => Flow.DeathPage = v);
        Al(0xE5, () => Flow.SpriteSet, v => Flow.SpriteSet = v);
        Al(0xED, () => Flow.DemoTimer, v => Flow.DemoTimer = v);
        Al(0xEE, () => Flow.DemoIndex, v => Flow.DemoIndex = v);
        Al(0xEF, () => Flow.DemoButtons, v => Flow.DemoButtons = v);
        Al(0x0320, () => Flow.PlayerState, v => Flow.PlayerState = v);
        Al(0x0329, () => Flow.StartLevel, v => Flow.StartLevel = v);
        Al(0x0350, () => Flow.PausedFrame, v => Flow.PausedFrame = v);
        Al(0x03F9, () => Flow.ItemCounterStart, v => Flow.ItemCounterStart = v);
        Al(0x03FA, () => Flow.Checkpoint, v => Flow.Checkpoint = v);
        Al(0x03FB, () => Flow.CheckpointUsed, v => Flow.CheckpointUsed = v);
        Al(0x0700, () => Flow.TwoPlayers, v => Flow.TwoPlayers = v);
        Al(0x0701, () => Flow.LevelReached, v => Flow.LevelReached = v);
        Al(0x0703, () => Flow.PlayerOneActive, v => Flow.PlayerOneActive = v);
        Al(0x0704, () => Flow.PerPlayer[0], v => Flow.PerPlayer[0] = v);
        Al(0x0705, () => Flow.PerPlayer[1], v => Flow.PerPlayer[1] = v);
        Al(0x0708, () => Flow.GameOverPick, v => Flow.GameOverPick = v);
        Al(0x070B, () => Flow.Byte070B, v => Flow.Byte070B = v);
        Al(0x07DF, () => Flow.Byte07DF, v => Flow.Byte07DF = v);
        Al(0x07E0, () => Flow.SpriteChr, v => Flow.SpriteChr = v);
        Al(0x07E1, () => Flow.BackgroundChr, v => Flow.BackgroundChr = v);
    }
}

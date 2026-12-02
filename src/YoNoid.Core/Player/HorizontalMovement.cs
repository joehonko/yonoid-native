using YoNoid.Core.Objects;
using YoNoid.Core.Content;

namespace YoNoid.Core.Player;

/// <summary>
/// The player's horizontal movement, ported from the original's routines (behaviour in rom-notes.md, "Milestone 4
/// research", "The player's frame", and "Milestone 6 research"). Includes the world-flag rules of later levels
/// ($00D3: slippery ground, soft ground, wall reactions; $00D4 bit 7: the riding state of level 3; $00DF: the push
/// left by a slope). Not ported yet (they throw): slopes (levels 3, 5, 13) and level 8's hazard tiles.
/// </summary>
public sealed class HorizontalMovement(PlayerState p, LevelState level, ProbeQueue probes, GameContent content, WorldState world)
{
    private readonly PlayerData tables = content.Player;

    /// <summary>The classic level whose special rules apply (<see cref="GameTables.RulesOf"/>).</summary>
    private int Rules => content.Game.RulesOf(level.Level);

    /// <summary>Probe slots: ahead of the player, right foot, left foot.</summary>
    public const int AheadSlot = 0, RightFootSlot = 1, LeftFootSlot = 2;

    public const byte RightmostX = 0xE8, LeftmostX = 0x0D;

    /// <summary>Queues the sprite palette at once (the original's direct upload request).</summary>
    public Action? QueueSpritePalette { get; set; }

    /// <summary>Hurts the player (the original's hurt routine, run by level 8's hazard tiles); set by <see cref="PlayerLogic"/>.</summary>
    public Action? Hurt { get; set; }

    private bool Slippery => (world.WorldFlags & 0x80) != 0;
    private bool Riding => (world.ItemFlags & 0x80) != 0;

    /// <summary>
    /// The start of the player's frame up to the feet probes: top speed, walk timer, the blink after a hit (or the
    /// speed power-up's colours), acceleration and braking from the held direction, and the step this frame. Ends by
    /// queueing the feet probes. Returns false when certain power-up states skip the rest of the player's frame.
    /// </summary>
    public bool Update(Buttons held)
    {
        if (p.LandingTimer != 0) p.LandingTimer--;
        if (Rules == 3) p.Acceleration = Level3Acceleration(held);
        if ((p.PowerUps & (Powers.Flash | Powers.Tremor | Powers.Helper)) != 0) return false;

        byte timer = 0;
        if ((held & (Buttons.Left | Buttons.Right)) != 0)
        {
            timer = p.WalkTimer;
            if ((timer & 0x80) == 0) timer++;
        }
        p.WalkTimer = timer;

        p.Bumped = 0;
        p.StepX = 0;
        p.StepXHigh = 0;

        byte top = 0x28;
        if ((p.PowerUps & (Powers.Magic40 | Powers.Fast)) != 0) top = 0x38;
        if ((p.PowerUps & Powers.Halo) != 0) top = 0x10;
        if (Rules == 7) top |= 0x08;
        if (Riding)
        {
            top = p.SurfacePush != 0 ? (byte)0x60 : (byte)0x38;
            p.MaxSpeed = top;                // set even in the air
        }
        if (!p.IsInAir) p.MaxSpeed = top;   // otherwise the top speed is frozen in the air

        if ((p.Flags & PlayerFlags.Blinking) != 0) Blink();
        else SpeedColours();

        held = PushFilter(held);
        if (Riding && p.IsInAir && p.Speed != 0) p.Speed--;

        if ((held & Buttons.Right) != 0) Walk(Direction.Right);
        else if ((held & Buttons.Left) != 0) Walk(Direction.Left);
        else if ((world.WorldFlags & 1) != 0) SlowDown();
        else if (!p.IsInAir)
        {
            if (Riding || Slippery) SlowDown();
            else p.Speed = 0;               // on the ground the player stops at once; in the air the speed is kept
        }

        if (p.HeldDirection != p.Facing) SlowDown();
        if (p.Speed != 0)
        {
            if (p.Facing == Direction.Right)
            {
                int pixels = AdvanceFraction(halveOnSoftGround: true);
                if (pixels != 0 || (world.WorldFlags & 0x40) != 0) StepRight(pixels);
            }
            else
            {
                int pixels = AdvanceFraction(halveOnSoftGround: false);   // (the leftward step skips the halving)
                if (pixels != 0) StepLeft(pixels);
            }
        }
        QueueFeetProbes();
        return true;
    }

    /// <summary>Level 3: acceleration 4 with no push, or when pressing against the push; 1 while pushed.</summary>
    private byte Level3Acceleration(Buttons held)
    {
        if (p.SurfacePush == 0) return 4;
        if ((p.SurfacePush & 0x80) != 0) return (held & Buttons.Left) != 0 ? (byte)4 : (byte)1;
        if ((p.SurfacePush & 0x40) != 0) return (held & Buttons.Right) != 0 ? (byte)4 : (byte)1;
        return 1;
    }

    /// <summary>While riding with a push: pressing against it cancels both directions, otherwise the push's direction is held.</summary>
    private Buttons PushFilter(Buttons held)
    {
        if (!Riding) return held;
        if ((p.SurfacePush & 0x80) != 0)
            return (held & Buttons.Right) != 0 ? held & ~(Buttons.Left | Buttons.Right) : held | Buttons.Left;
        if ((p.SurfacePush & 0x40) != 0)
            return (held & Buttons.Left) != 0 ? held & ~(Buttons.Left | Buttons.Right) : held | Buttons.Right;
        return held;
    }

    /// <summary>After a hit: count the blink down and toggle the visibility bit every 4 frames.</summary>
    private void Blink()
    {
        byte flags = (level.FrameCounter & 3) != 0 ? (byte)(p.ObjectFlags | 0x02) : (byte)(p.ObjectFlags & ~0x02);
        byte t = (byte)(p.BlinkTimer - 1);
        if (t == 1) t = 0;
        p.BlinkTimer = t;
        if (t == 0)
        {
            p.Flags &= ~PlayerFlags.Blinking;
            flags |= 0x02;
        }
        p.ObjectFlags = flags;
    }

    /// <summary>
    /// The player's sprite colours: at high speed (power-up) they flash every 4 frames; with the speed power-up (bit 0)
    /// the original also restarts its power-up song if another song plays; otherwise
    /// the normal colours are put back if they changed.
    /// </summary>
    private void SpeedColours()
    {
        var pal = level.Palette;
        if (p.Speed < 0x58)
        {
            if ((p.PowerUps & Powers.Fast) == 0)
            {
                if (pal[0x11] == 0x20) return;
                SetSpriteColours(0x20, 0x16, 0x0F);
                return;
            }
            // Speed power-up: the power-up song (2A) plays on pulse 2 while it lasts; restart it if another song is there.
            if (world.Audio != null && world.Audio.Ram[0x13] != 0x2A)
            {
                world.Request(0);
                world.Request(0x2A);
            }
        }
        if ((level.FrameCounter & 3) != 0) return;
        if (pal[0x13] == 0x0F) SetSpriteColours(0x24, 0x37, 0x20);
        else SetSpriteColours(0x20, 0x16, 0x0F);
    }

    private void SetSpriteColours(byte a, byte b, byte c)
    {
        var pal = level.Palette;
        (pal[0x11], pal[0x12], pal[0x13]) = (a, b, c);
        QueueSpritePalette?.Invoke();
    }

    /// <summary>Accelerates towards the held direction, or brakes when the player faces the other way.</summary>
    private void Walk(Direction direction)
    {
        p.HeldDirection = direction;
        if (p.Facing == direction) Accelerate();
        else Brake();
    }

    private void Accelerate()
    {
        if (p.Speed == p.MaxSpeed) return;
        if (p.Speed > p.MaxSpeed)
        {
            if (!Riding) p.Speed--;         // above the top speed (e.g. a power-up ended): slow down by 1 per frame
            return;
        }
        int step = p.IsInAir ? 3 : p.Acceleration;
        int speed = p.Speed + step;
        p.Speed = (byte)(speed >= p.MaxSpeed ? p.MaxSpeed : speed);
    }

    /// <summary>Pressing against the facing: lose the acceleration each frame; at 0, turn round.</summary>
    private void Brake()
    {
        int speed = (sbyte)(byte)(p.Speed - p.Acceleration);
        if (speed > 0)
        {
            p.Speed = (byte)speed;
            return;
        }
        p.Speed = 0;
        p.Facing = p.Facing.Opposite();
    }

    /// <summary>
    /// Slowing down with no push: in the air the speed loses 1 every other frame; riding, 1 every 8 frames; on
    /// slippery ground, 1 every 4 frames; otherwise it drops to 0 at once.
    /// </summary>
    public void SlowDown()
    {
        int mask;
        if (p.IsInAir) mask = 1;
        else if (Riding) mask = 7;
        else if (Slippery) mask = 3;
        else
        {
            p.Speed = 0;
            return;
        }
        if ((level.FrameCounter & mask) == 0 && p.Speed != 0) p.Speed--;
    }

    /// <summary>
    /// Adds the speed (halved on soft ground, world flag bit 4, when asked) to the fraction and returns the whole
    /// pixels it produced. The walk animation counter moves by those pixels, or by 2 every frame on slippery ground.
    /// </summary>
    private int AdvanceFraction(bool halveOnSoftGround)
    {
        int speed = halveOnSoftGround && (world.WorldFlags & 0x10) != 0 ? p.Speed >> 1 : p.Speed;
        int sum = p.FractionX + speed;
        int pixels = 0;
        if (sum >= 32)
        {
            pixels = (sum & 0xFF) >> 5;
            p.FractionX = (byte)(sum & 0x1F);
        }
        else p.FractionX = (byte)sum;
        p.WalkDistance = (byte)(p.WalkDistance + (Slippery ? 2 : pixels));
        return pixels;
    }

    /// <summary>
    /// Steps right by whole pixels unless a wall is ahead (also the 2 px nudge off a ledge and a ridden object's
    /// carry). On slopes (levels 3, 5, 13) the player also moves up or down: the leading foot on an up-slope (types
    /// 1/3), the other foot on one, or a slope tile ahead climbs; the trailing foot on a down-slope (types 2/4)
    /// descends. Types 3/4 are half as steep: a half pixel is carried in $00C7.
    /// </summary>
    public void StepRight(int pixels)
    {
        var (rightSolid, rightSlope) = Foot(RightFootSlot);
        if (rightSlope is 1 or 3)
        {
            p.SurfacePush = 0x80;
            SlopeStep(pixels, rightSlope == 3, up: true, right: true);
            return;
        }
        bool rightGround = rightSolid && rightSlope == 0;
        var (leftSolid, leftSlope) = Foot(LeftFootSlot);
        if (leftSolid && leftSlope == 0 && rightGround) p.Flags &= ~PlayerFlags.NarrowFeet;
        if (leftSlope is 1 or 3)
        {
            p.SlopeHalf++;
            SlopeStep(pixels, leftSlope == 3, up: true, right: true);
            return;
        }
        if (leftSlope is 2 or 4)
        {
            SlopeStep(pixels, leftSlope == 4, up: false, right: true);
            p.SurfacePush = 0x40;
            return;
        }
        var (wall, aheadSlope) = Ahead();
        if (wall)
        {
            p.WallTile = probes.Results[AheadSlot];   // (only the rightward check keeps the tile)
            if (aheadSlope is 1 or 3) SlopeStep(pixels, aheadSlope == 3, up: true, right: true);
            else HitWall();
            return;
        }
        if ((p.SurfacePush & 0x80) != 0) RampEnd();
        p.SurfacePush = 0;
        p.StepX = (byte)(p.StepX + pixels);
    }

    public void StepLeft(int pixels)
    {
        var (leftSolid, leftSlope) = Foot(LeftFootSlot);
        if (leftSlope is 2 or 4)
        {
            p.SurfacePush = 0x40;
            SlopeStep(pixels, leftSlope == 4, up: true, right: false);
            return;
        }
        bool leftGround = leftSolid && leftSlope == 0;
        var (rightSolid, rightSlope) = Foot(RightFootSlot);
        if (rightSolid && rightSlope == 0 && leftGround) p.Flags &= ~PlayerFlags.NarrowFeet;
        if (rightSlope is 2 or 4)
        {
            p.SlopeHalf++;
            SlopeStep(pixels, rightSlope == 4, up: true, right: false);
            return;
        }
        if (rightSlope is 1 or 3)
        {
            SlopeStep(pixels, rightSlope == 3, up: false, right: false);
            p.SurfacePush = 0x80;
            return;
        }
        var (wall, aheadSlope) = Ahead();
        if (wall)
        {
            if (aheadSlope is 2 or 4) SlopeStep(pixels, aheadSlope == 4, up: true, right: false);
            else HitWall();
            return;
        }
        if ((p.SurfacePush & 0x40) != 0) RampEnd();
        p.SurfacePush = 0;
        p.StepX = (byte)(p.StepX - pixels);
    }

    /// <summary>The player's move up a slope and down one (set by <see cref="PlayerLogic"/>: the vertical movement's routines).</summary>
    public Action<int>? SlopeUp { get; set; }
    public Action<int>? SlopeDown { get; set; }

    /// <summary>Level 3's jump off the end of a ramp (set by <see cref="PlayerLogic"/>: the jump start).</summary>
    public Action? RampJump { get; set; }

    /// <summary>
    /// A step on a slope: the horizontal step as usual, and a vertical move by the pixels stepped plus the half pixel
    /// carried over; on the gentle types the move is halved and the new half pixel kept.
    /// </summary>
    private void SlopeStep(int pixels, bool gentle, bool up, bool right)
    {
        p.StepX = (byte)(right ? p.StepX + pixels : p.StepX - pixels);
        int moved = right ? p.StepX : (byte)-p.StepX;
        int amount = (byte)(moved + p.SlopeHalf);
        byte half = 0;
        if (gentle)
        {
            half = (byte)(amount & 1);
            amount >>= 1;
        }
        p.SlopeHalf = half;
        if (up) SlopeUp!(amount);
        else SlopeDown!(amount);
    }

    /// <summary>Leaving a slope with its push: in level 3 at speed $24 or more the player jumps off the ramp.</summary>
    private void RampEnd()
    {
        if (Rules != 3 || p.Speed < 0x24) return;
        p.JumpSpeed = 0x20;
        RampJump!();
    }

    /// <summary>
    /// A wall ahead: on slippery ground the player bounces back on the ground (turns round at half speed) and stops
    /// in the air; world flag bits 5 and 0 keep the speed; otherwise the walk stops.
    /// </summary>
    private void HitWall()
    {
        byte f = world.WorldFlags;
        if ((f & 0x80) != 0)
        {
            if (p.IsInAir) p.Speed = 0;
            else
            {
                p.Facing = p.Facing.Opposite();
                p.Speed >>= 1;
            }
        }
        else if ((f & 0x40) != 0) p.Speed = 0;
        else if ((f & 0x21) == 0) p.Speed = 0;
    }

    /// <summary>A feet probe's tile: solid or not, and its slope type (0 = flat).</summary>
    public (bool Solid, int Slope) Foot(int slot) => Classify(slot, probes.Results[slot], level.SolidFrom);

    /// <summary>The probe ahead: a wall (with the lower bound $0096 while in the air), and its slope type.</summary>
    public (bool Wall, int Slope) Ahead() =>
        Classify(AheadSlot, probes.Results[AheadSlot], p.IsInAir ? level.SolidFromInAir : level.SolidFrom);

    /// <summary>
    /// The original's tile test for the player's probes: solid when in [lower bound, $0095). Level 8 treats some solid
    /// tiles as hazards (not ported yet); level 12 marks tiles $B8-$BB under the feet in world flag bit 5. The slope
    /// type comes from a per-level threshold table (levels 3, 5, 13; flat in the air).
    /// </summary>
    private (bool, int) Classify(int slot, byte tile, byte from)
    {
        if (tile < from || tile >= level.SolidBefore) return (false, 0);
        if (Rules == 8 && tile < 0xA8 && slot < 3) return Hazard();
        if (Rules == 0x0C && slot is 1 or 2) world.WorldFlags = tile is >= 0xB8 and < 0xBC ? (byte)0x20 : (byte)0;
        return (true, SlopeType(tile));
    }

    /// <summary>
    /// The ground check's classification of a solid foot tile (the original runs the same checks; level 12's marking
    /// there depends on a register left by earlier code and is not ported yet).
    /// </summary>
    public (bool, int) ClassifyGround(byte tile, int slot)
    {
        if (Rules == 8 && tile < 0xA8 && slot < 3) return Hazard();
        if (Rules == 0x0C && slot is 1 or 2) world.WorldFlags = tile is >= 0xB8 and < 0xBC ? (byte)0x20 : (byte)0;
        return (true, SlopeType(tile));
    }

    /// <summary>
    /// Level 8's hazard tiles (solid tiles below $A8): not solid while the knockback ignores the controller; otherwise they
    /// hurt the player unless he is blinking or invincible, and count as solid ground with no slope.
    /// </summary>
    /// <summary>Set when the last hazard test hurt or passed as solid (the original's register value $FE after the ground check).</summary>
    public bool HazardSolid { get; set; }

    private (bool, int) Hazard()
    {
        if (level.IgnoreInput >= 0x80) return (false, 0);
        HazardSolid = true;
        if (p.BlinkTimer == 0 && (p.PowerUps & Powers.Fast) == 0) Hurt?.Invoke();
        return (true, 0);
    }

    /// <summary>Slope type 1-4 from five thresholds per level (levels 5, 13, 3); a slope also sets the narrow-feet state.</summary>
    private int SlopeType(byte tile)
    {
        if (p.IsInAir) return 0;
        int x = Rules switch { 5 => 0, 0x0D => 5, 3 => 10, _ => -1 };
        if (x < 0 || tile < tables.SlopeThresholds[x]) return 0;
        for (int type = 1; type < 5; type++)
        {
            if (tile < tables.SlopeThresholds[++x])
            {
                p.Flags |= PlayerFlags.NarrowFeet;
                return type;
            }
        }
        return 0;
    }

    /// <summary>The two feet probes, 6 px either side (2 px in the narrow state), just under the feet.</summary>
    private void QueueFeetProbes()
    {
        int dx = (p.Flags & PlayerFlags.NarrowFeet) != 0 ? 2 : 6;
        QueueFoot(RightFootSlot, p.ScreenX + dx);
        QueueFoot(LeftFootSlot, p.ScreenX - dx);
    }

    private void QueueFoot(int slot, int screenX)
    {
        if ((p.ObjectFlags & 0x80) != 0)
        {
            probes.Results[slot] = 0;      // the player is off screen: no ground
            return;
        }
        // Swimming (item flag bit 3) while jumping: the probes look 0x18 px above the player (the ceiling). Otherwise, in the
        // air with camera mode bit 5 the probe goes to a fixed height.
        int y;
        if ((world.ItemFlags & 8) != 0 && p.Jumping != 0) y = (p.ScreenY - 0x18) & 0xFF;
        else y = p.IsInAir && (level.CameraMode & CameraModes.FixedAirProbe) != 0 ? 0x20 : (p.ScreenY + 1) & 0xFF;
        probes.Queue(slot, screenX & 0xFF, y, level.FineX, level.FineY, level.PpuCtrl);
    }

    /// <summary>
    /// Applies the step to the screen: inside the dead zone the player moves; past its edge the camera scrolls
    /// instead (at most 7 px per frame), and at the level's ends the player moves on up to the screen limits.
    /// </summary>
    public void ApplyStep()
    {
        if ((p.PowerUps & (Powers.Flash | Powers.Tremor | Powers.Helper)) != 0) return;
        // World flag pushes: bit 0 pushes the player 1 px left, bit 5 1 px right (on the ground, not riding), unless a wall is
        // ahead. (The original shifts the flags right before testing, so it is bit 5, not 4.) (The level-end item sets every flag, so bit 0 also acts on that frame.)
        byte f = world.WorldFlags;
        if ((f & 1) != 0)
        {
            if (!Ahead().Wall) p.StepX--;
        }
        else if ((f & 0x20) != 0 && p.RiddenSlot == 0)
        {
            if (!Ahead().Wall && !p.IsInAir) p.StepX++;
        }
        if ((f & 0x40) != 0)
        {
            AutoScroll();
            return;
        }
        if (p.StepX == 0) return;
        if ((p.StepX & 0x80) == 0) MoveRight(p.StepX);
        else
        {
            p.StepX = (byte)-p.StepX;
            MoveLeft(p.StepX);
        }
    }

    /// <summary>
    /// World flag bit 6 (level 7): the screen scrolls by itself. The player's step moves him on screen (up to X 224),
    /// then the camera scrolls 1 px (not during the knockback). At the level's end the step is added once more, as in
    /// the original, up to the right limit.
    /// </summary>
    private void AutoScroll()
    {
        if (p.ScreenX != 0xFF) p.ScreenX = (byte)Math.Min((p.ScreenX + p.StepX) & 0xFF, 0xE0);
        int amount = (p.Flags & PlayerFlags.HitKnockback) != 0 ? 0 : 1;
        if (ScrollRight(amount)) return;
        int limit = Rules == 22 ? 0xB7 : RightmostX;
        int nx = (byte)(p.ScreenX + p.StepX);
        p.ScreenX = (byte)(nx >= limit ? limit : nx);
    }

    /// <summary>The warp of levels 6 and 9 from a vertical part to a horizontal one (set by <see cref="PlayerLogic"/>).</summary>
    public Action? AreaChangeToHorizontal { get; set; }

    private void MoveRight(int amount)
    {
        if ((level.CameraMode & CameraModes.Vertical) != 0 && level.FineY < 4 && Rules is 6 or 9)
            AreaChangeToHorizontal?.Invoke();
        if ((level.CameraMode & CameraModes.Vertical) == 0)
        {
            byte edge = tables.ScrollRightFrom[(int)(level.CameraMode & CameraModes.SecondEdges)];   // 77 in level 1
            if (p.ScreenX < edge)
            {
                int x = p.ScreenX + amount;
                if (x < edge + 1)
                {
                    p.ScreenX = (byte)x;
                    return;
                }
                amount = x - edge;          // the part past the edge scrolls the camera
                p.StepX = (byte)amount;
                p.ScreenX = edge;
            }
            if (ScrollRight(Math.Min(amount, 7))) return;
        }
        int limit = Rules == 22 ? 0xB7 : RightmostX;
        int nx = (byte)(p.ScreenX + p.StepX);
        p.ScreenX = (byte)(nx >= limit ? limit : nx);
    }

    private void MoveLeft(int amount)
    {
        if (Rules == 0x0F && (level.CameraMode & CameraModes.Vertical) != 0 && level.FineY < 4)
            throw new NotSupportedException("Level 15's area change is not ported yet.");
        if ((level.CameraMode & CameraModes.Vertical) == 0 && p.ScreenX < tables.ScrollLeftBelow[(int)(level.CameraMode & CameraModes.SecondEdges)])
            if (ScrollLeft(Math.Min(amount, 7))) return;
        int nx = (byte)(p.ScreenX - p.StepX);
        if (level.Mode == GameMode.Ending)
        {
            p.ScreenX = (byte)nx;
            return;
        }
        int limit = Rules == 22 ? 0x48 : LeftmostX;
        p.ScreenX = (byte)(nx < limit ? limit : nx);
    }

    /// <summary>Scrolls the camera right; refused (false) when it is already in the last page.</summary>
    public bool ScrollRight(int amount)
    {
        if (level.Page == level.PageLimit) return false;
        int x = level.FineX + amount;
        if (x >= 0x100)
        {
            level.Page++;
            level.Nametable ^= 1;
        }
        CommitScrollX((byte)x, right: true);
        return true;
    }

    /// <summary>Scrolls the camera left; refused when the step would cross the level's left edge.</summary>
    public bool ScrollLeft(int amount)
    {
        int x = level.FineX - amount;
        if (x < 0)
        {
            if (level.Page == 0) return false;
            level.Page--;
            level.Nametable ^= 1;
        }
        CommitScrollX((byte)x, right: false);
        return true;
    }

    /// <summary>
    /// Raised when a horizontal scroll step crosses an 8 px boundary, before the new fine scroll is stored (the
    /// original moves its spawning edges, writes the new level column and runs the spawner here). Arguments: moving
    /// right, the new fine scroll.
    /// </summary>
    public event Action<bool, byte>? CrossedColumn;

    /// <summary>Raised after every horizontal scroll step (the original then shifts every object): moving right, pixels.</summary>
    public event Action<bool, int>? Scrolled;

    private void CommitScrollX(byte fine, bool right)
    {
        int amount = Math.Abs((sbyte)(byte)(fine - level.FineX));
        if (((level.FineX ^ fine) & 8) != 0) CrossedColumn?.Invoke(right, fine);
        level.FineX = fine;
        level.PpuCtrl = (byte)((level.PpuCtrl & 0xFC) | level.Nametable);
        Scrolled?.Invoke(right, amount);
        level.ScrollsThisFrame++;
    }

    /// <summary>
    /// The probe ahead of the player, queued at the end of the frame: 9 px to one side, 8 px above the feet. The side is
    /// the facing direction, except where the world flags make the held direction decide: bit 6 (auto-scroll, level 7;
    /// the speed threshold is 0 and 255 near the left edge), bit 0 (forced left unless right is held at 1 px per frame
    /// or more) and bit 5 (level 12's marked tiles, on the ground: left only while held at 1 px per frame or more).
    /// </summary>
    public void QueueAheadProbe(Buttons held)
    {
        int side = (int)p.Facing;
        byte f = world.WorldFlags;
        int y = 0;
        bool byHeld = false;
        if ((f & 0x40) != 0)
        {
            y = p.ScreenX < 0x0D ? 2 : 1;
            byHeld = true;
        }
        else if ((f & 1) != 0)
            side = (held & Buttons.Right) != 0 && p.Speed >= HeldSpeedThreshold[0] ? 0 : 1;
        else if ((f & 0x20) != 0 && !p.IsInAir) byHeld = true;
        if (byHeld) side = (held & Buttons.Left) != 0 && p.Speed >= HeldSpeedThreshold[y] ? 1 : 0;
        int dx = side == 0 ? 9 : -9;
        probes.Queue(AheadSlot, (p.ScreenX + dx) & 0xFF, (p.ScreenY - 8) & 0xFF, level.FineX, level.FineY, level.PpuCtrl);
    }

    private static readonly byte[] HeldSpeedThreshold = [0x20, 0x00, 0xFF];
}

using YoNoid.Core.Objects;
using YoNoid.Core.Content;

namespace YoNoid.Core.Player;

/// <summary>
/// The player's vertical movement and the animation choices made along the way, ported from the original's routines
/// (rom-notes.md, "Milestone 4 research"). Level 1 paths only; other levels' slopes, vehicles and area transitions
/// branch off where noted. The jump sound is requested; other sounds started here (landing, hurt) are added as the replays find them.
/// </summary>
public sealed class VerticalMovement(PlayerState p, LevelState level, ProbeQueue probes, HorizontalMovement walk, GameContent content, WorldState world)
{
    private readonly PlayerData tables = content.Player;

    /// <summary>The classic level whose special rules apply (<see cref="GameTables.RulesOf"/>).</summary>
    private int Rules => content.Game.RulesOf(level.Level);


    /// <summary>
    /// The jump button, checked before everything else in a play frame. Jump speed 32 (40 with some power-ups);
    /// standing on an object running script $0C early in its cycle gives 48, and at one point of the cycle throws the
    /// player up anyway. With item flag bit 6 the player bounces by himself (24, or 40 with A held) whenever he stands
    /// on something. A jump starts only with ground under the feet (or anywhere with item flag bit 3: swimming).
    /// </summary>
    public void CheckJump(Buttons held, Buttons pressed)
    {
        byte speed = (p.PowerUps & (Powers.Magic40 | Powers.Fast)) != 0 ? (byte)0x28 : (byte)0x20;
        bool jump = false;
        int ridden = p.RiddenSlot & 0x0F;
        if (((content.Scripts[p.Objects[ridden].Script]?.Rules ?? ScriptRules.None) & ScriptRules.Trampoline) != 0)
        {
            byte phase = p.Objects[ridden].ScriptPos;
            if (phase < 0x0E)
            {
                speed = 0x30;
                jump = (pressed & Buttons.A) != 0;
            }
            else jump = phase == 0x11;
        }
        if (!jump && (world.ItemFlags & 0x40) != 0 && (p.RiddenSlot != 0 || !p.IsInAir))
        {
            speed = (held & Buttons.A) != 0 ? (byte)0x28 : (byte)0x18;
            jump = true;
        }
        else if (!jump) jump = (pressed & Buttons.A) != 0;
        if (!jump) return;
        p.JumpSpeed = speed;
        if ((p.Flags & PlayerFlags.HitKnockback) != 0) return;
        if ((world.ItemFlags & 8) == 0 && !FeetOnGround().Ground) return;
        StartJump();
    }

    /// <summary>The jump start (also used by level 3's ramp end).</summary>
    public void StartJump()
    {
        p.AirCounter = 2;
        probes.Results[HorizontalMovement.RightFootSlot] = 0;
        probes.Results[HorizontalMovement.LeftFootSlot] = 0;
        p.JumpCleared = 0;
        p.Jumping++;
        p.VerticalSpeed = p.JumpSpeed;
        p.JumpLocked = 0;
        p.SurfacePush = 0;
        p.Flags = (p.Flags & ~PlayerFlags.NarrowFeet) | PlayerFlags.InAir;
        world.Request(0x0C);
    }

    /// <summary>
    /// The second half of the player's frame, after the feet probes are queued: rising, or else ground animation,
    /// ground check, falling or landing; then the check for falling out of the screen.
    /// </summary>
    public void Update(Buttons held)
    {
        if (p.Jumping != 0)
        {
            p.Flags |= PlayerFlags.InAir;
            Rise(held);
            return;
        }
        GroundAnimation();
        var (ground, slope) = FeetOnGround();
        if (Rules == 3) Level3SlopeLanding(slope);
        SlopeLanding(slope);
        if (ground)
        {
            p.SlideCounter = 0;
            p.Flags &= ~PlayerFlags.InAir;
            OnGround(held);
        }
        else
        {
            bool fall = true;
            if ((p.Flags & PlayerFlags.NarrowFeet) != 0)
            {
                // Standing on a ledge's edge: slide down 1 px per frame for 4 frames before really falling.
                p.ScreenY++;
                p.SlideCounter++;
                if (p.SlideCounter < 4) fall = false;
                else p.Flags &= ~PlayerFlags.NarrowFeet;
            }
            if (fall)
            {
                p.Flags |= PlayerFlags.InAir;
                Fall(held);
            }
        }
        CheckFellOut();
    }

    /// <summary>
    /// Ground under either foot (right foot first): a probe result in the solid range; the hit knockback state never
    /// stands. The foot found is recorded, and its tile is classified like the walking code's probes (hazards of
    /// level 8, slope type with the narrow-feet state on slopes).
    /// </summary>
    public (bool Ground, int Slope) FeetOnGround()
    {
        if ((p.Flags & PlayerFlags.HitKnockback) != 0) return (false, 0);
        for (int slot = HorizontalMovement.RightFootSlot; slot <= HorizontalMovement.LeftFootSlot; slot++)
        {
            byte tile = probes.Results[slot];
            if (tile >= level.SolidFrom && tile < level.SolidBefore)
            {
                p.GroundFoot = (byte)slot;
                return walk.ClassifyGround(tile, slot);
            }
        }
        return (false, 0);
    }

    /// <summary>
    /// Rising: the jump can be cut short by releasing A (speed 16 at once early on, capped at 16 later), gravity takes
    /// 1 per frame, and at speed below 0 the rise ends.
    /// </summary>
    private void Rise(Buttons held)
    {
        bool aHeld = (held & Buttons.A) != 0;
        // Releasing A shortens the jump, except in the narrow-feet state, for the knockback jump ($31), while bouncing
        // (item flag bit 6: the pogo stick) and in the hit knockback.
        if (p.JumpLocked == 0 && (p.Flags & PlayerFlags.NarrowFeet) == 0 && p.JumpSpeed != 0x31 && (world.ItemFlags & 0x40) == 0
            && (p.Flags & PlayerFlags.HitKnockback) == 0)
        {
            p.AirCounter++;
            if (p.AirCounter < 8)
            {
                if (!aHeld)
                {
                    p.VerticalSpeed = 0x10;
                    p.AirCounter = 8;
                }
            }
            else if (!aHeld && p.VerticalSpeed > 0x10) p.VerticalSpeed = 0x10;
        }
        walk.HazardSolid = false;
        FeetOnGround();   // (records the foot and classifies its tile; the result itself is not used here)
        if (walk.HazardSolid)
        {
            p.Jumping = 0;      // a level 8 hazard under the probes ends the jump
            p.AirCounter = 0;
        }

        int speed = p.VerticalSpeed;
        if ((level.FrameCounter & 7) < Gravity())
        {
            speed--;
            if (speed < 0)
            {
                p.Jumping = 0;
                p.AirCounter = 1;
                speed = 1;
            }
            p.VerticalSpeed = (byte)speed;
        }
        MoveUp(AdvanceFractionY(speed));
        SetFrame(tables.JumpFrames[Pose()]);
    }

    private int Gravity() => (p.Flags & PlayerFlags.HitKnockback) != 0 ? 8 : p.GravityRate;

    private int AdvanceFractionY(int speed)
    {
        int sum = (speed + p.FractionY) & 0xFF;
        p.FractionY = (byte)(sum & 7);
        return sum >> 3;
    }

    /// <summary>
    /// No ground: speed loss with nothing held, the 2 px nudge off a ledge just walked off, then gravity up to 4 px per
    /// frame.
    /// </summary>
    private void Fall(Buttons held)
    {
        if (p.Jumping != 0) return;
        bool directionHeld = (held & (Buttons.Left | Buttons.Right)) != 0;
        if ((p.Flags & PlayerFlags.NarrowFeet) == 0 && !directionHeld) walk.SlowDown();

        int counter = p.AirCounter;
        if (counter < 2 && p.VerticalSpeed == 0x20 && !directionHeld)
        {
            // Just walked off a ledge with nothing held: move 2 px away from the foot that last had ground.
            if (p.GroundFoot == 2) walk.StepRight(2);
            else walk.StepLeft(2);
        }
        if (p.FallState == 0 && counter >= 0x0B) p.FallState = 0xFF;
        SetFrame(tables.FallFrames[Pose()]);
        if (p.Bumped != 0) return;

        int speed = p.VerticalSpeed;
        if (speed > 0x20) speed = 0x20;
        else if (speed < 0x20 && (level.FrameCounter & 7) < Gravity()) speed++;
        p.VerticalSpeed = (byte)speed;
        int pixels = AdvanceFractionY(speed);
        p.AirCounter++;
        if (p.AirCounter == 0) p.AirCounter = 10;
        MoveDown(pixels);
    }

    /// <summary>
    /// On the ground: the first frames after a landing snap the feet to the 8 px grid (1 px per frame) and step up
    /// onto a ledge when a wall is ahead; afterwards the standing poses.
    /// </summary>
    private void OnGround(Buttons held)
    {
        if ((p.FallState & 0x80) != 0)
        {
            p.FallState = 1;
            return;
        }
        if (p.AirCounter == 0)
        {
            Stand(held);
            return;
        }
        p.LandingTimer = 5;
        p.LandingClearA = 0;
        p.LandingClearB = 0;
        int offset = (p.ScreenY + level.FineY) & 7;
        if ((p.Flags & PlayerFlags.NarrowFeet) == 0 && offset != 0)
        {
            if (offset == 7) p.ScreenY++;
            else p.ScreenY--;
            SetFrame(tables.FallFrames[Pose()]);
        }
        else
        {
            p.VerticalSpeed = 0x20;
            p.AirCounter = 0;
            p.FallState = 0;
            if ((p.Flags & PlayerFlags.HitKnockback) != 0)
            {
                level.Mode = GameMode.KnockedDown;      // landing from a hit knockback hands over to another game mode (M5)
                level.SubMode = 0;
            }
        }
        // Landing against a wall: a slope tile ahead lifts the player 4 px; otherwise, with a foot over the edge, he
        // steps up 8 px onto it (the tiles are classified as the walking code does, the right foot first).
        var (wall, slope) = walk.Ahead();
        if (!wall) return;
        if (slope != 0) p.ScreenY -= 4;
        else if (!walk.Foot(HorizontalMovement.RightFootSlot).Solid || !walk.Foot(HorizontalMovement.LeftFootSlot).Solid) p.ScreenY -= 8;
    }

    private void Stand(Buttons held)
    {
        if (p.BlinkTimer != 0 && !p.RestartBlinking)
        {
            // While blinking after a hit two sprite colours are set and uploaded at once (N13: not in a restart's blink).
            level.Palette[0x12] = 0x27;
            level.Palette[0x13] = 0x06;
            QueueSpritePalette?.Invoke();
        }
        if ((held & (Buttons.Left | Buttons.Right)) != 0) return;
        p.WalkDistance = 6;
        StandPicture();
    }

    /// <summary>The standing picture by pose; the idle pose 3 for the last 16 of every 64 frames.</summary>
    private void StandPicture()
    {
        int pose = Pose();
        if (pose == 0 && (level.FrameCounter & 0x3F) >= 0x30) pose = 3;
        SetFrame(tables.StandFrames[pose]);
    }

    /// <summary>Queues the sprite palette at once (set by <see cref="PlayerLogic"/>).</summary>
    public Action? QueueSpritePalette { get; set; }

    /// <summary>
    /// Every 6 px walked the walking picture advances (4 steps, other pictures while the yo-yo is out). Riding
    /// (level 3) shows the standing pictures instead.
    /// </summary>
    private void GroundAnimation()
    {
        if ((world.ItemFlags & 0x80) != 0)
        {
            StandPicture();
            return;
        }
        if (p.WalkDistance < 6) return;
        p.WalkDistance = 0;
        p.WalkStep++;
        if (p.WalkStep >= 4) p.WalkStep = 0;
        int i = p.WalkStep + (p.YoyoFlags != 0 ? 4 : 0);
        SetFrame(tables.WalkFrames[i]);
    }


    /// <summary>
    /// Level 3, landing on a slope (types 1/2) from the air: the slope's push is set, and unless a foot is on a tile
    /// from $A5 up the player drops 5 px and is moved along by speed / 8 when moving with the push.
    /// </summary>
    private void Level3SlopeLanding(int slope)
    {
        byte push;
        if (slope == 1) push = 0x80;
        else if (slope == 2) push = 0x40;
        else return;
        if (p.AirCounter == 0) return;
        p.SurfacePush = push;
        if (probes.Results[HorizontalMovement.RightFootSlot] >= 0xA5 || probes.Results[HorizontalMovement.LeftFootSlot] >= 0xA5) return;
        p.ScreenY += 5;
        PushAlong();
    }

    /// <summary>
    /// Levels 5 and 13, standing on a slope (types 1-3; type 4 is skipped by the original's test order): the vertical
    /// speed and the in-air bit are cleared; landing from the air also sets the push and, below tile $AC (level 5:
    /// $B2 too), drops the player 5 px (2 on gentle slopes) and moves him 3 px left on a gentle up-slope, or along by
    /// speed / 8.
    /// </summary>
    private void SlopeLanding(int slope)
    {
        if (Rules is not (5 or 0x0D)) return;
        byte push;
        if (slope is 1 or 3) push = 0x80;
        else if (slope == 2) push = 0x40;
        else return;
        p.VerticalSpeed = 0;
        p.Flags &= ~PlayerFlags.InAir;
        if (p.AirCounter == 0) return;
        p.SurfacePush = push;
        byte right = probes.Results[HorizontalMovement.RightFootSlot], left = probes.Results[HorizontalMovement.LeftFootSlot];
        if (Rules == 5 && (right >= 0xB2 || left >= 0xB2)) return;
        if (right >= 0xAC || left >= 0xAC) return;
        p.ScreenY = (byte)(p.ScreenY + (slope >= 3 ? 2 : 5));
        if (slope == 3)
        {
            p.ScreenX -= 3;
            return;
        }
        PushAlong();
    }

    /// <summary>Moved along the slope by speed / 8: right with push bit 7 when the last held direction is left, left with bit 6 when it is right.</summary>
    private void PushAlong()
    {
        int d = p.Speed >> 3;
        if ((p.SurfacePush & 0x80) != 0)
        {
            if (p.HeldDirection == Direction.Left) p.ScreenX = (byte)(p.ScreenX + d);
        }
        else if ((p.SurfacePush & 0x40) != 0)
        {
            if (p.HeldDirection == Direction.Right) p.ScreenX = (byte)(p.ScreenX - d);
        }
    }
    /// <summary>
    /// Pose index for the frame tables: 1 while the yo-yo is out, 7 just after landing, else 0; item flag bit 3
    /// (levels 8, 14) uses 2 (3 when slow), bit 6 uses 5 in the air and 6 on the ground, bit 7 (level 3's riding) 4.
    /// </summary>
    private int Pose()
    {
        int x = 0;
        if (p.YoyoFlags != 0) x = 1;
        else if (p.LandingTimer != 0) x = 7;
        byte items = world.ItemFlags;
        if ((items & 8) != 0) return p.Speed < 8 ? 3 : 2;
        if ((items & 0x40) != 0) return p.IsInAir ? 5 : 6;
        if ((items & 0x80) != 0) return 4;
        return x;
    }

    /// <summary>
    /// Sets the player's picture. Riding (level 3, item flag bit 7): the picture moves on by 4 (push bit 7) or 2 (bit 6), and
    /// alternates every 8 frames while moving (picture $59 never, $C8 also when standing). Otherwise: +$10 when the
    /// last held direction is left; levels 8 and 14 alternate while jumping; jump pictures from $66 up alternate every
    /// 8 frames. The hit knockback overrides everything with two alternating pictures.
    /// </summary>
    private void SetFrame(byte frame)
    {
        if ((world.ItemFlags & 0x80) != 0)
        {
            byte y = frame;
            if ((p.SurfacePush & 0x80) != 0) y += 4;
            else if ((p.SurfacePush & 0x40) != 0) y += 2;
            p.SpriteFrame = y;
            if ((level.FrameCounter & 8) != 0 && y != 0x59 && (p.Speed != 0 || y == 0xC8)) p.SpriteFrame++;
        }
        else
        {
            byte f = p.HeldDirection == Direction.Left ? (byte)(frame | 0x10) : frame;
            p.SpriteFrame = f;
            if (Rules == 14 || Rules == 8)
            {
                if (p.Jumping != 0 && (level.FrameCounter & 6) != 0) p.SpriteFrame++;
            }
            else if ((level.FrameCounter & 8) != 0 && f >= 0x66) p.SpriteFrame++;
        }
        if ((p.Flags & PlayerFlags.HitKnockback) != 0) p.SpriteFrame = (level.FrameCounter & 4) != 0 ? (byte)0x0C : (byte)0x0D;
    }

    private bool IsSolid(byte tile) => tile >= level.SolidFrom && tile < level.SolidBefore;

    private bool AheadIsSolid()
    {
        byte tile = probes.Results[HorizontalMovement.AheadSlot];
        byte from = p.IsInAir ? level.SolidFromInAir : level.SolidFrom;
        return tile >= from && tile < level.SolidBefore;
    }

    /// <summary>
    /// A ridden object carries the player down (also the slopes' move down): like <see cref="MoveDown"/>, but world
    /// flag bit 3 never scrolls, and coming back on screen from above makes him visible.
    /// </summary>
    public void CarryDown(int pixels)
    {
        if (ScrollsDownWith(pixels)) return;
        int y = p.ScreenY + pixels;
        p.ScreenY = (byte)y;
        if (y > 0xFF && (p.ObjectFlags & 0x80) != 0) p.ObjectFlags = 3;
    }

    /// <summary>
    /// A move down in a vertically scrolling level scrolls the camera instead once the player is low enough on the screen,
    /// unless world flag bit 3 forbids scrolling, the player is on a direct move, or (level 9) the camera is not on the
    /// first vertical page or is within 22 px of its end. Returns true when the camera scrolled.
    /// </summary>
    private bool ScrollsDownWith(int pixels)
    {
        if ((world.WorldFlags & 8) != 0 || (p.DirectMove & 0x80) != 0 || (level.CameraMode & CameraModes.Vertical) == 0) return false;
        if (Rules == 9 && (level.PageY != 0 || level.FineY >= 0xEA)) return false;
        return p.ScreenY >= tables.ScrollDownFrom[(int)(level.CameraMode & CameraModes.SecondEdges)] && ScrollDown(pixels);
    }

    /// <summary>Moves the player down on screen (or scrolls the camera down in levels that scroll vertically).</summary>
    private void MoveDown(int pixels)
    {
        if (ScrollsDownWith(pixels)) return;
        int y = p.ScreenY + pixels;
        p.ScreenY = (byte)y;
        if (y > 0xFF && (p.ObjectFlags & 0x80) != 0) p.ObjectFlags = 3;   // back on screen from above
    }

    /// <summary>
    /// Moves the player up on screen (or scrolls up); above the top he is flagged off screen. Also used when a ridden
    /// object carries him up. World flag bit 3 never scrolls; with item flag bit 3 (levels 8, 14) he cannot rise above
    /// screen Y 32.
    /// </summary>
    /// <summary>Level 9's warp from the horizontal part to the vertical part (set by <see cref="PlayerLogic"/>).</summary>
    public Action? AreaChangeToVertical { get; set; }

    public void MoveUp(int pixels, bool areaCheck = true)
    {
        if (areaCheck && Rules == 9 && (level.CameraMode & CameraModes.Vertical) == 0 && level.FineX < 4)
            AreaChangeToVertical?.Invoke();
        if ((world.WorldFlags & 8) == 0 && (p.DirectMove & 0x40) == 0 && (level.CameraMode & CameraModes.Vertical) != 0)
        {
            if (p.ScreenY < tables.ScrollUpBelow[(int)(level.CameraMode & CameraModes.SecondEdges)] && ScrollUp(pixels)) return;
        }
        if ((world.ItemFlags & 8) != 0 && p.ScreenY < 0x20)
        {
            p.ScreenY = 0x20;
            return;
        }
        int y = p.ScreenY - pixels;
        p.ScreenY = (byte)y;
        if (y < 0)
        {
            if ((level.CameraMode & CameraModes.Vertical) != 0) p.ScreenY = 0;
            else p.ObjectFlags = 0x81;
        }
    }


    /// <summary>The vertical scroll routines (set by <see cref="PlayerLogic"/>; refused when not set).</summary>
    public Func<int, bool>? ScrollDownBy { get; set; }
    public Func<int, bool>? ScrollUpBy { get; set; }

    /// <summary>The player code's scroll calls leave the distance in $0076 before calling the scroll routine.</summary>
    private bool ScrollDown(int pixels)
    {
        level.FadeTimer = (byte)pixels;
        return ScrollDownBy?.Invoke(pixels) ?? false;
    }

    private bool ScrollUp(int pixels)
    {
        level.FadeTimer = (byte)pixels;
        return ScrollUpBy?.Invoke(pixels) ?? false;
    }

    /// <summary>
    /// Falling below the level's limit (level 1: into the water) or off the bottom of the screen ends the life: the
    /// game switches mode (9 or 8) and the death sequence takes over (M5). While blinking after a hit the player is
    /// thrown back up once instead.
    /// </summary>
    /// <summary>Silence, then the falling/drowning sound (not while the state flags show bit 4).</summary>
    private void FallSound()
    {
        if ((p.Flags & PlayerFlags.HitKnockback) != 0) return;
        world.Request(0);
        world.Request(6);
    }

    private void CheckFellOut()
    {
        if (p.ObjectFlags != 3) return;
        int mode;
        if (p.ScreenY >= 0xE6) mode = 8;
        else if (p.ScreenY >= tables.FallOutY[Rules % tables.FallOutY.Length]) mode = 9;   // level 1: 178, into the water
        else return;

        if ((level.CameraMode & CameraModes.Demo) != 0) mode = 0;
        else if (p.BlinkTimer != 0)
        {
            if (mode == 9) return;
            if (p.BlinkTimer == 1)
            {
                p.JumpSpeed = 0x31;
                StartJump();
                return;
            }
            level.DeathTimer = 0x3C;
            FallSound();
        }
        else
        {
            level.DeathTimer = 0x3C;
            FallSound();
        }

        level.SubMode = 0;
        level.Mode = (GameMode)mode;
        if (mode == 9)
        {
            p.SpriteFrame = 0x56;   // sinking picture; the player stays visible
            p.ObjectFlags = 3;
        }
        else p.ObjectFlags = 0;     // off the bottom of the screen: hidden
        level.StandStill = 0x0A;
    }
}

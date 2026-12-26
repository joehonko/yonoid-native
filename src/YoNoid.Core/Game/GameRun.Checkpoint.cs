using YoNoid.Core.Objects;
using YoNoid.Core.Player;
using YoNoid.Core.State;

namespace YoNoid.Core.Game;

/// <summary>
/// N13 (checkpoints rule, decision 0012): a copy of the whole run taken at a restart point. It is never changed after it
/// is taken, so the state copies of rewind share it instead of copying it (<see cref="StateCopy"/>); save files write it.
/// </summary>
public sealed class CheckpointSnapshot
{
    internal CheckpointSnapshot(GameRun run, int point)
    {
        Run = run;
        Point = point;
    }

    /// <summary>The run as it was (its own <see cref="GameRun.Checkpoint"/> is null).</summary>
    public GameRun Run { get; }

    /// <summary>The restart point (index into <see cref="Content.GameContent.Checkpoints"/>) it was taken at.</summary>
    public int Point { get; }
}

public sealed partial class GameRun
{
    /// <summary>
    /// N13 (checkpoints rule): the snapshot a lost life goes back to, or null. Taken at the first safe moment after the
    /// camera passed a restart point (<see cref="FlowState.RestartPoint"/>); dropped when that is cleared (level clear,
    /// game over). Going back to it, rather than rebuilding the level at the point, leaves the level exactly as the
    /// original had it there: its strip of map in video memory, its objects, its moving platforms (user play
    /// 2026-11-22: every rebuild missed something).
    /// </summary>
    public CheckpointSnapshot? Checkpoint { get; private set; }

    /// <summary>Times the run went back to its checkpoint (for the window: a toast and a quiet sound restart).</summary>
    public int CheckpointReturns { get; private set; }

    /// <summary>A return to the checkpoint is fading in (the level start's fade, 2.4).</summary>
    private bool _fadingIn;

    /// <summary>After a step: takes a snapshot at a newly passed point, or goes back to the snapshot after a lost life. True when it went back.</summary>
    private bool CheckpointStep()
    {
        if (!Rules.Checkpoints) return false;
        var flow = Flow.Flow;
        var level = Logic.Level;
        if (flow.RestartPoint < 0)
        {
            Checkpoint = null;
            flow.ReturnToCheckpoint = false;
            return false;
        }
        if (_fadingIn && level.Mode == GameMode.Level && level.SubMode == 5)
        {
            // The return's fade-in is over: on with the play (the level start's 2.5 and 2.6 are for a fresh level).
            _fadingIn = false;
            level.SubMode = 7;
            return false;
        }
        if (flow.ReturnToCheckpoint && level.Mode == GameMode.Level && level.SubMode == 2)
        {
            // After the lost life the original fades out and shows the map ("get ready") until a button is pressed; where
            // it would set the level up (2.2), the run goes back to the snapshot instead, faded in like a level start
            // (user play 2026-11-22: going straight to the snapshot felt too abrupt).
            flow.ReturnToCheckpoint = false;
            if (Checkpoint is { } c && c.Run.Logic.Level.Level == level.Level)
            {
                ReturnTo(c);
                return true;
            }
            // The life was lost after the point was passed but before a safe moment came: the level starts again from its
            // beginning, so the point is still to be passed (kept, its snapshot would be taken at the level's start).
            flow.RestartPoint = -1;
            return false;
        }
        if (flow.RestartPoint > (Checkpoint?.Point ?? -1) && level.Mode == GameMode.Level && level.SubMode == 7 && flow.Paused == 0
            && (level.CameraMode & CameraModes.Demo) == 0 && SafeForCheckpoint(Logic))
        {
            var copy = new StateCopy(Content, Classic).Copy(this);
            copy.Checkpoint = null;   // a snapshot never holds the one before it
            Checkpoint = new CheckpointSnapshot(copy, flow.RestartPoint);
        }
        return false;
    }

    /// <summary>
    /// A moment worth going back to: Noid stands on the ground (the floating levels 8 and 14 have none), is not blinking or
    /// knocked back, and nothing that hurts is shown within 48 px of him. N16 step 5 (user play 2026-12-01): not while
    /// riding an object (a moving platform goes on without him), not in a jump that is still rising, and not on level
    /// 2's cracked or sinking blocks ($AC-$B3): they give way under someone standing still, and a restart stands still.
    /// </summary>
    public static bool SafeForCheckpoint(PlayerLogic logic)
    {
        var p = logic.Player;
        if (p.IsInAir && logic.Level.Level is not (8 or 14)) return false;
        if (p.BlinkTimer != 0 || (p.Flags & PlayerFlags.HitKnockback) != 0) return false;
        if (p.RiddenSlot != 0 || p.Jumping != 0) return false;
        if (logic.RulesLevel == 2)
            for (int foot = 1; foot <= 2; foot++)
                if (logic.Probes.Results[foot] is >= 0xAC and < 0xB4) return false;
        var o = p.Objects;
        for (int s = 2; s < ObjectTable.Slots; s++)
        {
            if (!o[s].IsShown) continue;
            byte t = o[s].Toughness;
            bool harmless = t == 0 || t is >= 0x70 and < 0x80 || t >= 0xE0;   // as the contact check: nothing, hidden items, pick-ups
            if (!harmless && Math.Abs(o[s].ScreenX - p.ScreenX) < 48 && Math.Abs(o[s].ScreenY - p.ScreenY) < 48) return false;
        }
        return true;
    }

    /// <summary>
    /// Back to <paramref name="c"/> after a lost life: the run becomes a copy of it (written into this run's own objects,
    /// so the window keeps its references), with the lives and score of now, the level's full time and the 2 s blink.
    /// What the window set (sprite limit, cut sprites, background base and margin, the view check's buffer) and the step
    /// count stay.
    /// </summary>
    private void ReturnTo(CheckpointSnapshot c)
    {
        var status = Logic.Objects!.World.StatusTiles;
        byte[] lives = [status[StatusBar.LivesOnes - 1], status[StatusBar.LivesOnes], status[StatusBar.LivesOnesBottom - 1], status[StatusBar.LivesOnesBottom]];
        byte[] score = status.AsSpan(StatusBar.ScoreTop, StatusBar.ScoreRowsLength).ToArray();
        long steps = Steps;
        var oamBefore = OamBefore;
        int spriteLimit = Ppu.SpriteLimit;
        var topCut = Ppu.TopCut;
        var background = ViewBuilder.BackgroundBase;
        int margin = ViewBuilder.BackgroundMargin;
        int returns = CheckpointReturns;

        new StateCopy(Content, Classic).Copy(c.Run, this);

        Checkpoint = c;
        CheckpointReturns = returns + 1;
        Steps = steps;
        OamBefore = oamBefore;
        Ppu.SpriteLimit = spriteLimit;
        Ppu.TopCut = topCut;
        ViewBuilder.BackgroundBase = background;
        ViewBuilder.BackgroundMargin = margin;

        var world = Logic.Objects!.World;
        status = world.StatusTiles;
        (status[StatusBar.LivesOnes - 1], status[StatusBar.LivesOnes], status[StatusBar.LivesOnesBottom - 1], status[StatusBar.LivesOnesBottom]) = (lives[0], lives[1], lives[2], lives[3]);
        score.CopyTo(status, StatusBar.ScoreTop);
        Flow.FillTimer();
        world.StatusRequests |= 0x10 | 0x20 | 0x40;   // lives, timer, score redrawn
        var player = Logic.Player;
        StartAtRest(player);
        player.BlinkTimer = GameFlow.RestartBlink;
        player.Flags |= PlayerFlags.Blinking;
        player.RestartBlinking = true;
        Flow.StartFadeIn();
        _fadingIn = true;
    }

    /// <summary>
    /// N16 step 5 (user play 2026-12-01: a restart kept the walk or the jump it was taken in): Noid starts at rest, as at
    /// a level start: no speed or step, no jump or vertical speed, no landing pose, the stand-still count from 0.
    /// Where he stands and which way he faces stay.
    /// </summary>
    private void StartAtRest(PlayerState player)
    {
        player.Speed = 0;
        player.FractionX = 0;
        player.StepX = 0;
        player.StepXHigh = 0;
        player.WalkTimer = 0;
        player.SurfacePush = 0;
        player.SlopeHalf = 0;
        player.LandingTimer = 0;
        player.Jumping = 0;
        player.VerticalSpeed = 0;   // as the level's set-up (GameFlow.SetUpScreen)
        player.FractionY = 0;
        player.AirCounter = 1;   // as the level start (GameFlow.GetReady)
        player.JumpLocked = 0;
        Logic.Level.StandStill = 0;
    }
}

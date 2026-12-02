namespace YoNoid.Core.Tests.Replay;

/// <summary>Game-state checks on captured RAM (rom-notes.md, "Milestone 4 research").</summary>
public static class Gameplay
{
    public const int Mode = 0x70, SubMode = 0x71, Paused = 0x6A;

    /// <summary>
    /// True when the frame between two captured states ran the normal play handler: game mode 2, sub-mode 7, not
    /// paused. Other sub-modes (level intro, respawn blink, death) skip the player's logic.
    /// </summary>
    public static bool PlayerLogicRan(CaptureFrame before, CaptureFrame after) =>
        before.Ram(Mode) == 2 && before.Ram(SubMode) == 7 && before.Ram(Paused) == 0
        && after.Ram(Mode) == 2 && after.Ram(SubMode) == 7 && after.Ram(Paused) == 0;

    /// <summary>
    /// Frames whose differences come from code not ported yet; replays skip them (per-frame) or re-sync from the
    /// capture after them (continuous). world-run1 5061: the player is hurt and, in the same frame, the contact code
    /// pushes him 1-2 px (the old world captures lack the RAM the ported contact code needs; full-RAM captures run it). world-run1 5367: the first play frame after
    /// a respawn, where the old world capture cannot tell which probe slots were read back (full-RAM captures can).
    /// </summary>
    public static readonly HashSet<(string File, int Frame)> PendingFrames =
        [("world-run1.csv", 5061), ("world-run1.csv", 5367)];

    public static bool IsPending(string capturePath, int frame) => PendingFrames.Contains((Path.GetFileName(capturePath), frame));

    /// <summary>
    /// Frames where only the object replay differs because of code not ported yet: player-run1 7692 and 8888, the frame
    /// after a magic power ends, when the power-up code (bank 3, step 6) sets the power time $00DB to $FF.
    /// </summary>
    public static readonly HashSet<(string File, int Frame)> ObjectPendingFrames = [];

    public static bool IsObjectPending(string capturePath, int frame) => ObjectPendingFrames.Contains((Path.GetFileName(capturePath), frame));

    /// <summary>
    /// A power-up or magic is active or starts in this frame ($00DE not 0): the power-up system is M5 (it pauses the
    /// player's update, shakes the screen, changes speeds), so replays treat these frames as pending.
    /// </summary>
    public static bool PowerUpActive(CaptureFrame before, CaptureFrame after) => before.Ram(0xDE) != 0 || after.Ram(0xDE) != 0;

}

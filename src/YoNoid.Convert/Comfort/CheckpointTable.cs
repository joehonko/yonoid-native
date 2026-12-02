using YoNoid.Core.Content;

namespace YoNoid.Converter.Comfort;

/// <summary>
/// The restart points of the checkpoints rule (N13, decision 0012), written to <c>content/checkpoints.json</c> in the
/// base pack. Chosen by <c>tools/samples/checkpoint-survey.cs</c> and approved by the user on its sheets (2026-11-21,
/// docs/milestones/n13.md "Step 1 result"): near 1/3 and 2/3 of each level, Noid dropping in at x with ground at one
/// height 24 px either side and no object within 64 px (open space in the floating levels 8 and 14). This is new data,
/// not the original's: its own checkpoint table is never used (rom-notes N13).
/// </summary>
public static class CheckpointTable
{
    public static IReadOnlyList<CheckpointDef> All { get; } =
    [
        // Since the snapshots (user's choice 2026-11-22) only the camera counts: the run is copied at the first safe moment
        // after the camera passes it (GameRun.Checkpoint). Drop x and y are the survey's landing spots, kept as data but
        // no longer used. The cameras are those checked by simulation for the rebuilt restarts, near 1/3 and 2/3 of a level.
        new(1, 0, 1216, 48), new(1, 0, 2560, 32),
        new(2, 0, 1504, 56), new(2, 0, 2400, 176),
        new(3, 0, 1952, 136), new(3, 0, 3936, 192),
        new(4, 0, 672, 40), new(4, 0, 2432, 32),
        new(5, 0, 1120, 56), new(5, 0, 1952, 32),
        new(6, 0, 1056, 208), new(6, 0, 3232, 216),
        new(7, 0, 928, 176), new(7, 0, 2400, 176),
        new(8, 0, 1312, 192), new(8, 0, 2304, 32),
        new(9, 1, 0, 0),   // after the climb: the second stretch, from its start
        new(10, 0, 1184, 48), new(10, 0, 2560, 26),
        new(11, 0, 2720, 176),   // one point: the first part has no wide floor clear of objects
        new(12, 0, 1184, 80), new(12, 0, 2560, 72),
        // The climb (camera Y from the top; it starts at 2640), whole pages. The second point (720) is back with the
        // snapshots: the moving platforms above it are in the copy (a rebuilt restart had none).
        new(13, 0, 1920, 168, 72), new(13, 0, 720, 152, 112),
        new(14, 0, 1024, 96), new(14, 0, 2048, 120),
    ];
}

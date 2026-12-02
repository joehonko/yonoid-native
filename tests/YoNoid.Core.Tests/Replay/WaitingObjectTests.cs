using Xunit.Abstractions;
using YoNoid.Core.View;
using YoNoid.Render;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N5 step 2: objects waiting beside the screen (<see cref="FrameView.Waiting"/>) sit where <see cref="OffScreen"/> says. When
/// an object goes from waiting to on screen or back, its true position moves only by its own motion and the scroll
/// step (a few pixels), never by a screen width; and every waiting object lies inside the logic's window (64 px past an
/// edge, plus that frame's motion).
/// </summary>
[Trait("Category", "Rom")]
public class WaitingObjectTests(ITestOutputHelper output)
{
    private const int MaxJump = 16;

    [SkippableTheory]
    [InlineData("Mesen/captures/level1-full.csv", false, 10)]
    [InlineData("Mesen/captures/level8-hazards.csv", true, 10)]
    [InlineData("Mesen/captures/level13.csv", true, 0)]   // vertical: few objects wait beside the screen
    public void Waiting_objects_continue_from_their_true_position(string file, bool fromMapScreen, int minCrossings)
    {
        var builder = new FrameViewBuilder();
        var view = new FrameView();
        var previous = new Dictionary<int, (int X, int Y, bool Waiting)>();
        var current = new Dictionary<int, (int X, int Y, bool Waiting)>();
        int waitingFrames = 0, waitingObjects = 0, crossings = 0, last = int.MinValue;
        object? flow = null;
        FlowReplay.Run(output, file, fromMapScreen, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            builder.Build(view, r.Flow, logic.Level.SpriteOrderHint, logic.Objects!.World.SecondSpriteSlot, r.Before.Ram(0x6D));
            if (r.After.Number != last + 1 || r.Flow != flow) previous.Clear();   // a gap or a saved state loaded: the replay starts again
            flow = r.Flow;
            last = r.After.Number;
            current.Clear();
            foreach (var e in view.EntitySpan)
                current[e.Id] = (NativeRenderer.TrueX(e.X, e.Flags), NativeRenderer.TrueY(e.Y, e.Flags), false);
            foreach (var e in view.WaitingSpan)
            {
                int x = OffScreen.TrueX(e.X, e.Flags), y = OffScreen.TrueY(e.Y, e.Flags);
                Assert.True(x is >= -64 - MaxJump and < 256 + 64 + MaxJump,
                    $"frame {r.After.Number}: waiting slot {e.Slot} (flags {e.Flags:X2}) at {x},{y}");
                current[e.Id] = (x, y, true);
                waitingObjects++;
            }
            if (view.WaitingCount > 0) waitingFrames++;
            foreach (var (id, now) in current)
            {
                if (!previous.TryGetValue(id, out var before) || before.Waiting == now.Waiting) continue;
                crossings++;
                Assert.True(Math.Abs(now.X - before.X) <= MaxJump && Math.Abs(now.Y - before.Y) <= MaxJump,
                    $"frame {r.After.Number}: entity {id} jumped from {before.X},{before.Y} ({(before.Waiting ? "waiting" : "on screen")}) to {now.X},{now.Y}");
            }
            (previous, current) = (current, previous);
        });
        output.WriteLine($"{file}: waiting objects on {waitingFrames} frames ({waitingObjects} in all), {crossings} crossings between waiting and on screen, none jumped");
        Assert.True(crossings >= minCrossings && (minCrossings == 0 || waitingFrames > 100));
    }
}

using YoNoid.Core.Player;
using Xunit.Abstractions;
using YoNoid.Core.View;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N4 step 6: the frame view's hit boxes are the boxes the original computed. On every replayed frame where the contact
/// check ran, each object box in the view equals the original's box bytes in memory at the end of the frame ($0360
/// left, $0370 right, $0380 top, per slot), and objects without a box have none. Exception: the game can write those
/// bytes again later in the same frame (the scene code's memory writes); the view keeps what the check used, so such
/// boxes are counted, not compared. The player's and the yo-yo's boxes live in scratch memory that is reused later in
/// the frame, so they are checked for presence and shape only.
/// </summary>
[Trait("Category", "Rom")]
public class HitBoxViewTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/level1-full.csv", false, 10)]
    [InlineData("Mesen/captures/level8-hazards.csv", true, 0)]
    public void Hit_boxes_are_the_originals(string file, bool fromMapScreen, int minYoyoFrames)
    {
        var builder = new FrameViewBuilder();
        var view = new FrameView();
        int checkedFrames = 0, objectBoxes = 0, yoyoBoxes = 0, rewritten = 0;
        FlowReplay.Run(output, file, fromMapScreen, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            var world = logic.Objects!.World;
            var table = logic.Player.Objects;
            builder.Build(view, r.Flow, logic.Level.SpriteOrderHint, world.SecondSpriteSlot, r.Before.Ram(0x6D));
            if (view.HitBoxCount == 0)   // no contact check ran this step
            {
                Assert.True(!logic.Objects.LastBoxes.Checked || r.Busy || logic.Level.Mode != GameMode.Level, $"frame {r.After.Number}: no boxes in play although the check ran");
                return;
            }
            checkedFrames++;
            var boxes = view.HitBoxSpan.ToArray();
            var player = Assert.Single(boxes, b => b.Kind == HitBoxKind.Player);
            Assert.True((byte)(player.Right - player.Left) == 0x16, $"frame {r.After.Number}: player box {player.Left}-{player.Right}");
            if (boxes.Any(b => b.Kind == HitBoxKind.Yoyo)) yoyoBoxes++;
            for (int s = 7; s < 16; s++)
            {
                var mine = boxes.Where(b => b.Kind == HitBoxKind.Object && b.Slot == s).ToArray();
                var used = mine.Length == 1 ? (mine[0].Left, mine[0].Right, mine[0].Top) : (0, 0, 0);
                if (mine.Length == 1 ? used != (table[s].BoxLeft, table[s].BoxRight, table[s].BoxTop) : table[s].BoxRight != 0)
                {
                    rewritten++;   // written again after the check in this frame
                    continue;
                }
                byte left = r.After.Ram(0x360 + s), right = r.After.Ram(0x370 + s), top = r.After.Ram(0x380 + s);
                if (right == 0)
                {
                    Assert.True(mine.Length == 0, $"frame {r.After.Number}: slot {s} has no box in the original");
                    continue;
                }
                var box = Assert.Single(mine);
                Assert.True((box.Left, box.Right, box.Top) == (left, right, top), $"frame {r.After.Number}: slot {s} box {box.Left},{box.Right},{box.Top}, original {left},{right},{top}");
                objectBoxes++;
            }
        });
        output.WriteLine($"{file}: {checkedFrames} frames with contact checks, {objectBoxes} object boxes equal to the original's, {rewritten} rewritten later in the frame, yo-yo box on {yoyoBoxes} frames");
        Assert.True(checkedFrames > 1000 && objectBoxes > 1000 && yoyoBoxes >= minYoyoFrames && rewritten < objectBoxes / 100);
    }
}

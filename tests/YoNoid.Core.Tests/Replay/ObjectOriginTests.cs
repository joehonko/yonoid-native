using YoNoid.Core.Player;
using Xunit.Abstractions;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N6 step 5: objects keep positions in the level. The objects' origin moves with every scroll shift, so during play
/// it is already at the camera when the step ends; the end-of-step alignment moves it only after set-ups and area
/// changes, and by 1 px while the Tremor magic shakes the scroll without moving the objects (rom-notes N6). Also: an
/// object's level position is the camera plus its true screen position (the waiting side counting 256 px).
/// </summary>
[Trait("Category", "Rom")]
public class ObjectOriginTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/level1-full.csv", false)]
    [InlineData("Mesen/captures/level2-A.csv", true)]
    [InlineData("Mesen/captures/level4.csv", true)]
    [InlineData("Mesen/captures/level7.csv", true)]
    [InlineData("Mesen/captures/level9.csv", true)]
    [InlineData("Mesen/captures/level13.csv", true)]
    public void The_origin_follows_the_camera_during_play(string file, bool fromMapScreen)
    {
        int play = 0, alignedX = 0, alignedY = 0, tremor = 0, checkedObjects = 0;
        bool wasPlay = false;
        FlowReplay.Run(output, file, fromMapScreen, onFrame: r =>
        {
            var logic = r.Flow.Logic;
            var table = logic.Player.Objects;
            bool isPlay = logic.Level.IsPlaying;
            if (isPlay && wasPlay && r.Before.Ram(0x64) == 0)
            {
                play++;
                var (dx, dy) = table.LastAlignment;
                bool shaking = logic.Player.PowerUps != 0 || r.Before.Ram(0xDE) != 0;
                if (dx != 0)
                {
                    alignedX++;
                    output.WriteLine($"  frame {r.After.Number}: origin X aligned by {dx} (level {logic.Level.Level}, camera mode {(byte)logic.Level.CameraMode:X2})");
                }
                if (dy != 0)
                {
                    if (shaking && Math.Abs(dy) <= 1) tremor++;
                    else
                    {
                        alignedY++;
                        output.WriteLine($"  frame {r.After.Number}: origin Y aligned by {dy} (level {logic.Level.Level}, camera mode {(byte)logic.Level.CameraMode:X2})");
                    }
                }
            }
            wasPlay = isPlay;
            for (int s = 0; s < 16; s++)
            {
                var o = table[s];
                if (o.IsEmpty) continue;
                Assert.Equal(logic.Level.CameraX + View.OffScreen.TrueX(o.X, o.ClassicFlags), o.LevelX);
                Assert.Equal(logic.Level.CameraY + View.OffScreen.TrueY(o.Y, o.ClassicFlags), o.LevelY);
                checkedObjects++;
            }
        });
        output.WriteLine($"{file}: {play} play frames; origin aligned on {alignedX} (X) and {alignedY} (Y) of them, {tremor} by the Tremor shake; {checkedObjects} object positions checked");
        Assert.True(alignedX <= 1 && alignedY <= 1, "the origin left the camera during play (only level 9's area change may move it)");
    }
}

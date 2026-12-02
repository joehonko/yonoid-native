using Xunit.Abstractions;
using YoNoid.Core.Player;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// Checks the probe positions and their one-frame delay against the world captures: the tiles the game reads back in
/// frame n+1 are the ones its logic queued in frame n, at positions that follow from the captured RAM.
/// </summary>
[Trait("Category", "Rom")]
public class ProbeTimingTests(ITestOutputHelper output)
{

    [SkippableTheory]
    [InlineData("Mesen/captures/world-run1.csv")]
    [InlineData("Mesen/captures/world-run2.csv")]
    [InlineData("Mesen/captures/player-run1.csv")]
    public void Probes_read_in_a_frame_were_queued_by_the_previous_frame(string file)
    {
        var capture = Capture.Require(file);

        int compared = 0, mismatched = 0;
        foreach (var (start, end) in capture.Segments())
            for (int n = start + 1; n < end; n++)
            {
                var before = capture.Frames[n - 1];   // state when frame n's logic starts
                var after = capture.Frames[n];        // state when it ends
                var reads = capture.Frames[n + 1].TileReads;
                if (!Gameplay.PlayerLogicRan(before, after) || Gameplay.PowerUpActive(before, after)) continue;
                // A hit cancels the feet probes in its frame (ported in PlayerLogic.Hurt, checked by the replays).
                if ((before.Ram(0xA6) & 0x10) == 0 && (after.Ram(0xA6) & 0x10) != 0) continue;

                var expected = new List<int>();
                // Ahead (slot 0), queued near the end of the logic: 9 px ahead in the facing direction, 8 px above the
                // feet. Level 1's sway runs after it, so undo this frame's sway step for the position it used.
                int swayStep = (sbyte)(byte)(after.Ram(0x63) - before.Ram(0x63));
                expected.Add(ProbeQueue.AddressOf(after.Ram(0x610) + (after.Ram(0x79) == 0 ? 9 : -9), after.Ram(0x620) + swayStep - 8,
                    after.Ram(0x62), before.Ram(0x63), after.Ram(0x60)));
                // Feet (slots 1 and 2), queued before the player moves: 6 px either side (2 px in one state), one below the feet.
                if ((before.Ram(0x600) & 0x80) == 0)
                {
                    int dx = (before.Ram(0xA6) & 0x08) != 0 ? 2 : 6;
                    foreach (int sx in new[] { before.Ram(0x610) + dx, before.Ram(0x610) - dx })
                        expected.Add(ProbeQueue.AddressOf(sx, before.Ram(0x620) + 1, before.Ram(0x62), before.Ram(0x63), before.Ram(0x60)));
                }

                compared++;
                var actual = reads.Take(expected.Count).Select(r => r.Address).ToList();
                if (!actual.SequenceEqual(expected))
                {
                    mismatched++;
                    output.WriteLine($"frame {after.Number}: expected {string.Join(" ", expected.Select(a => a.ToString("X4")))}"
                        + $" got {string.Join(" ", reads.Select(r => r.Address.ToString("X4")))}"
                        + $"  before 610={before.Ram(0x610):X2} 620={before.Ram(0x620):X2} A6={before.Ram(0xA6):X2} 600={before.Ram(0x600):X2}"
                        + $" after 610={after.Ram(0x610):X2} 620={after.Ram(0x620):X2} A6={after.Ram(0xA6):X2} 600={after.Ram(0x600):X2} 70={after.Ram(0x70):X2}");
                }
            }
        output.WriteLine($"{file}: {compared} frames compared, {mismatched} mismatches");
        Assert.True(compared > 1000);
        Assert.Equal(0, mismatched);
    }
}

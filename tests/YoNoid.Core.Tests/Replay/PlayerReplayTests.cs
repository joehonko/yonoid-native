using Xunit.Abstractions;
using YoNoid.Core.Tests.Content;
using YoNoid.Core.Player;
using YoNoid.Core.Tests.Classic;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// Frame-by-frame check of the ported player frame: for every play frame, start from the captured RAM of the previous
/// frame, run <see cref="PlayerLogic.Step"/> with the captured input and probe results, and compare every modelled
/// variable with the captured RAM after the frame. Each frame starts fresh from the capture, so one error cannot
/// hide the next.
/// </summary>
[Trait("Category", "Rom")]
public class PlayerReplayTests(ITestOutputHelper output)
{
    /// <summary>Fields compared after each frame (everything the ported routines write).</summary>
    public static readonly string[] Compared =
    [
        "ScreenX", "ScreenY", "ObjectFlags", "Speed", "MaxSpeed", "FractionX", "StepX", "StepXHigh", "HeldDirection", "Facing",
        "WalkTimer", "WalkDistance", "Flags", "Bumped", "SurfacePush", "WallTile", "BlinkTimer", "LandingTimer",
        "Jumping", "VerticalSpeed", "FractionY", "AirCounter", "JumpSpeed", "JumpLocked", "JumpCleared", "GroundFoot",
        "SlideCounter", "SlopeHalf", "FallState", "LandingClearA", "LandingClearB", "WalkStep", "SpriteFrame",
        "FrameCounter", "FineX", "Page", "Nametable", "FineY", "SwayCounter", "ScrollsThisFrame", "Mode", "SubMode", "DeathTimer", "StandStill",
        "ThrowTimer", "SpriteOrderHint", "IgnoreInput", "HurtTimer", .. ClassicState.Yoyo.Select(f => f.Name),
    ];

    [SkippableTheory]
    [InlineData("Mesen/captures/world-run1.csv")]
    [InlineData("Mesen/captures/world-run2.csv")]
    public void Player_frame_matches_the_original_every_frame(string file)
    {
        var capture = Capture.Require(file);
        string romPath = Fixtures.Require(Fixtures.RomPath);
        var content = TestContent.For(NesRom.Load(romPath));

        int compared = 0, mismatched = 0;
        var byField = new Dictionary<string, int>();
        foreach (var (start, end) in capture.Segments())
            for (int n = start + 1; n <= end; n++)
            {
                var before = capture.Frames[n - 1];
                var after = capture.Frames[n];
                if (!Gameplay.PlayerLogicRan(before, after)) continue;

                var logic = new PlayerLogic(content);
                var target = new ClassicTarget(logic.Player, logic.Level);
                ClassicState.LoadPlayer(before, target);
                ClassicState.LoadProbeResults(before, after, logic.Probes);
                logic.ObjectContacts = CaptureContacts.For(before, after);
                logic.Step((Buttons)after.Ram(0x67), (Buttons)after.Ram(0x65));   // the controller is read before the logic

                if (Gameplay.IsPending(file, after.Number) || Gameplay.PowerUpActive(before, after)) continue;
                compared++;
                var diffs = Compared.Select(ClassicState.Get).Where(c => c.Get(target) != after.Ram(c.Address)).ToList();
                if (diffs.Count == 0) continue;
                foreach (var d in diffs) byField[d.Name] = byField.GetValueOrDefault(d.Name) + 1;
                if (mismatched++ < 30)
                    output.WriteLine($"frame {after.Number} held {(Buttons)after.Ram(0x67)} pressed {(Buttons)after.Ram(0x65)}: ours/original "
                        + string.Join(", ", diffs.Select(f => $"{f.Name} {f.Get(target):X2}/{after.Ram(f.Address):X2}"))
                        + $" | before A6={before.Ram(0xA6):X2} C4={before.Ram(0xC4):X2} C5={before.Ram(0xC5):X2} B0={before.Ram(0xB0):X2} 620={before.Ram(0x620):X2} reads={string.Join(" ", after.TileReads.Select(r => r.Tile.ToString("X2")))}");
            }
        output.WriteLine($"{file}: {compared} frames compared, {mismatched} with differences");
        output.WriteLine("by field: " + string.Join(", ", byField.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value}")));
        Assert.True(compared > 1000);
        Assert.Equal(0, mismatched);
    }
}

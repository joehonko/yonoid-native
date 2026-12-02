using Xunit.Abstractions;
using YoNoid.Core.View;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// The decoded HUD numbers against full-RAM captures of real play: the tile addresses and digit encoding must give
/// sensible numbers on the frames that show the play field (mode 2.7), and the numbers must move the way the game
/// moves them (the score never drops and the timer never rises inside one level; lives stay within 0-99).
/// </summary>
[Trait("Category", "Rom")]
public class HudViewTests(ITestOutputHelper output)
{
    private static HudView Read(CaptureFrame f)
    {
        var hud = new HudView();
        for (int i = 0; i < hud.StatusTiles.Length; i++) hud.StatusTiles[i] = (byte)f.Ram(0x04B0 + i);
        for (int i = 0; i < hud.TimerTiles.Length; i++) hud.TimerTiles[i] = (byte)f.Ram(0x07D0 + i);
        hud.Decode();
        return hud;
    }

    [SkippableTheory]
    [InlineData("Mesen/captures/player-run1.csv")]
    [InlineData("Mesen/captures/level2-B.csv")]
    [InlineData("Mesen/captures/level3.csv")]
    [InlineData("Mesen/captures/level4.csv")]
    [InlineData("Mesen/captures/level5.csv")]
    [InlineData("Mesen/captures/level6.csv")]
    [InlineData("Mesen/captures/level7.csv")]
    [InlineData("Mesen/captures/level8.csv")]
    public void Hud_numbers_decode_and_move_like_the_game(string file)
    {
        var capture = Capture.Require(file);
        int playFrames = 0, undecoded = 0, scoreSteps = 0, timerSteps = 0;
        foreach (var (start, end) in capture.Segments())
        {
            HudView? previous = null;
            byte previousLevel = 0;
            for (int n = start; n <= end; n++)
            {
                var f = capture.Frames[n];
                if (f.Ram(0x70) != 2 || f.Ram(0x71) != 7) { previous = null; continue; }
                var hud = Read(f);
                playFrames++;
                if (hud.Lives < 0 || hud.Score < 0 || hud.Timer < 0) { undecoded++; previous = null; continue; }
                Assert.InRange(hud.Lives, 0, 99);
                byte level = (byte)f.Ram(0xA9);
                if (previous != null && level == previousLevel)
                {
                    Assert.True(hud.Score >= previous.Score, $"score fell {previous.Score} to {hud.Score} at frame {f.Number}");
                    Assert.True(hud.Timer <= previous.Timer, $"timer rose {previous.Timer} to {hud.Timer} at frame {f.Number}");
                    if (hud.Score != previous.Score) scoreSteps++;
                    if (hud.Timer != previous.Timer) timerSteps++;
                }
                previous = hud;
                previousLevel = level;
            }
        }
        output.WriteLine($"{file}: {playFrames} play frames, {undecoded} not decodable, score changed {scoreSteps}x, timer changed {timerSteps}x");
        Assert.True(playFrames > 1000);
        Assert.True(undecoded * 50 < playFrames, "too many play frames without decodable numbers");
        Assert.True(timerSteps > 0);
    }
}

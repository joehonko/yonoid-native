using Xunit.Abstractions;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// The exit check of M5 step 7: from the first frame of each full-RAM capture, the recorded buttons alone drive the
/// whole game flow (play, pause, deaths, life loss, fades, screen set-ups, respawn, game over). Frames where the
/// original is still busy with a set-up (picture off, its vblank flag $0064 not 0) are skipped. Every other frame
/// compares the player, the object table, the object system, the scroll code, the palette buffer and the flow
/// variables with the capture.
/// </summary>
[Trait("Category", "Rom")]
public class FlowReplayTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/player-run1.csv")]
    [InlineData("Mesen/captures/level1-full.csv")]
    [InlineData("Mesen/captures/level1-powerups.csv")]
    [InlineData("Mesen/captures/level1-deaths.csv")]
    [InlineData("Mesen/captures/contest-level1.csv")]
    [InlineData("Mesen/captures/title-idle.csv")]
    [InlineData("Mesen/captures/contest-lose-points-14.csv")]
    [InlineData("Mesen/captures/contest-win-points-14.csv")]
    public void Recorded_buttons_reproduce_the_game_flow(string file) => Replay(file, fromMapScreen: false);

    /// <summary>M9: the sound engine, driven by our game logic's requests, keeps the original's sound memory.</summary>
    [SkippableTheory]
    [InlineData("Mesen/captures/level1-full.csv")]
    [InlineData("Mesen/captures/level1-powerups.csv")]
    [InlineData("Mesen/captures/level1-deaths.csv")]
    public void Sound_engine_follows_the_requests_of_the_game(string file)
    {
        
        Replay(file, fromMapScreen: false, sound: true);
    }

    [SkippableTheory]
    [InlineData("Mesen/captures/level2-start.csv")]
    [InlineData("Mesen/captures/level2-A.csv")]
    [InlineData("Mesen/captures/level2-B.csv")]
    [InlineData("Mesen/captures/level2-minigame.csv")]
    [InlineData("Mesen/captures/level2-minigame-lost.csv")]
    [InlineData("Mesen/captures/level2-sinking.csv")]
    [InlineData("Mesen/captures/level6-minigame.csv")]
    [InlineData("Mesen/captures/level7-minigame.csv")]
    [InlineData("Mesen/captures/level9-minigame.csv")]
    [InlineData("Mesen/captures/level3.csv")]
    [InlineData("Mesen/captures/level4.csv")]
    [InlineData("Mesen/captures/level5.csv")]
    [InlineData("Mesen/captures/level6.csv")]
    [InlineData("Mesen/captures/level7.csv")]
    [InlineData("Mesen/captures/level8.csv")]
    [InlineData("Mesen/captures/level9.csv")]
    [InlineData("Mesen/captures/level10.csv")]
    [InlineData("Mesen/captures/level11.csv")]
    [InlineData("Mesen/captures/level12.csv")]
    [InlineData("Mesen/captures/level13.csv")]
    [InlineData("Mesen/captures/level14.csv")]
    [InlineData("Mesen/captures/level8-hazards.csv")]
    public void Sound_engine_follows_the_requests_of_later_levels(string file) => Replay(file, fromMapScreen: true, sound: true);

    [SkippableTheory]
    [InlineData("Mesen/captures/player-run1.csv")]
    [InlineData("Mesen/captures/contest-level1.csv")]
    [InlineData("Mesen/captures/title-idle.csv")]
    [InlineData("Mesen/captures/contest-lose-points-14.csv")]
    [InlineData("Mesen/captures/contest-win-points-14.csv")]
    public void Sound_engine_follows_the_requests_of_the_other_captures(string file) => Replay(file, fromMapScreen: false, sound: true);

    /// <summary>
    /// Captures of later levels (recorded with log-player.lua's START_LEVEL) start at the map screen before the level:
    /// our own screen set-up then builds video memory, so no level loader is needed.
    /// </summary>
    /// <summary>Level 15 is the ending: its start switches to game mode 13 (not ported yet: M8).</summary>
    [SkippableFact]
    public void Level_15_hands_over_to_the_ending_and_it_plays_to_the_title() => Replay("Mesen/captures/level15.csv", fromMapScreen: true, minFrames: 3000);

    [SkippableTheory]
    [InlineData("Mesen/captures/level2-start.csv")]
    [InlineData("Mesen/captures/level2-A.csv")]
    [InlineData("Mesen/captures/level2-B.csv")]
    [InlineData("Mesen/captures/level2-minigame.csv")]
    [InlineData("Mesen/captures/level2-minigame-lost.csv")]
    [InlineData("Mesen/captures/level2-sinking.csv")]
    [InlineData("Mesen/captures/level6-minigame.csv")]
    [InlineData("Mesen/captures/level7-minigame.csv")]
    [InlineData("Mesen/captures/level9-minigame.csv")]
    [InlineData("Mesen/captures/level3.csv")]
    [InlineData("Mesen/captures/level4.csv")]
    [InlineData("Mesen/captures/level5.csv")]
    [InlineData("Mesen/captures/level6.csv")]
    [InlineData("Mesen/captures/level7.csv")]
    [InlineData("Mesen/captures/level8.csv")]
    [InlineData("Mesen/captures/level9.csv")]
    [InlineData("Mesen/captures/level10.csv")]
    [InlineData("Mesen/captures/level12.csv")]
    [InlineData("Mesen/captures/level11.csv")]
    [InlineData("Mesen/captures/level8-hazards.csv")]
    [InlineData("Mesen/captures/level13.csv")]
    [InlineData("Mesen/captures/level14.csv")]
    public void Recorded_buttons_reproduce_a_level_from_its_map_screen(string file) => Replay(file, fromMapScreen: true);

    private void Replay(string file, bool fromMapScreen, int minFrames = 0, bool sound = false) => FlowReplay.Run(output, file, fromMapScreen, minFrames, sound);
}

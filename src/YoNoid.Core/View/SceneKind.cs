namespace YoNoid.Core.View;

/// <summary>What the game is showing, named from the original's game mode / sub-mode ($0070 / $0071).</summary>
public enum SceneKind
{
    /// <summary>A mode the logic does not model (yet).</summary>
    Unknown,
    Title,
    /// <summary>Mode 1: the hand-off from the title to the level start.</summary>
    Loading,
    /// <summary>Mode 2.0: the "get ready" screen.</summary>
    GetReady,
    /// <summary>Mode 2.1-2.6: the player blinks, the level is set up, fade in.</summary>
    LevelStart,
    /// <summary>Mode 2.7: normal play (also while paused).</summary>
    Play,
    LevelClear,
    /// <summary>Mode 5: fade out, then the next mode.</summary>
    FadeOut,
    /// <summary>Modes 6, 8, 9: crushed or landed, fell off the screen, drowned.</summary>
    Death,
    GameOver,
    Contest,
    Story,
    Ending,
    /// <summary>Mode 3 below $F0: the screens before and after the hidden minigame of item $F0 (N10b).</summary>
    MinigameScreens,
    /// <summary>Mode 4: the hidden whack-a-mole minigame.</summary>
    Minigame,
}

public static class SceneKinds
{
    /// <summary>Maps the original's game mode and sub-mode to a scene (rom-notes.md; classic GameFlow.Step).</summary>
    public static SceneKind From(byte mode, byte subMode) => mode switch
    {
        0 => SceneKind.Title,
        1 => SceneKind.Loading,
        2 => subMode == 0 ? SceneKind.GetReady : subMode == 7 ? SceneKind.Play : SceneKind.LevelStart,
        3 => subMode < 0xF0 ? SceneKind.MinigameScreens : SceneKind.LevelClear,
        4 => SceneKind.Minigame,
        5 => SceneKind.FadeOut,
        6 or 8 or 9 => SceneKind.Death,
        7 => SceneKind.GameOver,
        0x0A => SceneKind.Contest,
        0x0B => SceneKind.Story,
        0x0D => SceneKind.Ending,
        _ => SceneKind.Unknown,
    };
}

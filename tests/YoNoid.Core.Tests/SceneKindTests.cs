using YoNoid.Core.View;

namespace YoNoid.Core.Tests;

public class SceneKindTests
{
    [Theory]
    [InlineData(0, 0, SceneKind.Title)]
    [InlineData(0, 4, SceneKind.Title)]
    [InlineData(1, 0, SceneKind.Loading)]
    [InlineData(2, 0, SceneKind.GetReady)]
    [InlineData(2, 1, SceneKind.LevelStart)]
    [InlineData(2, 6, SceneKind.LevelStart)]
    [InlineData(2, 7, SceneKind.Play)]
    [InlineData(3, 0xF0, SceneKind.LevelClear)]
    [InlineData(5, 0, SceneKind.FadeOut)]
    [InlineData(6, 0, SceneKind.Death)]
    [InlineData(8, 0, SceneKind.Death)]
    [InlineData(9, 0, SceneKind.Death)]
    [InlineData(7, 7, SceneKind.GameOver)]   // mode 7 is the game over, whatever the sub-mode
    [InlineData(0x0A, 0, SceneKind.Contest)]
    [InlineData(0x0B, 0, SceneKind.Story)]
    [InlineData(0x0D, 0, SceneKind.Ending)]
    [InlineData(3, 0x05, SceneKind.MinigameScreens)]
    [InlineData(4, 0, SceneKind.Minigame)]
    [InlineData(4, 2, SceneKind.Minigame)]
    [InlineData(0x0C, 0, SceneKind.Unknown)]   // never entered by the original
    public void Mode_maps_to_scene(int mode, int subMode, SceneKind expected) =>
        Assert.Equal(expected, SceneKinds.From((byte)mode, (byte)subMode));
}

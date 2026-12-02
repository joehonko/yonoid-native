namespace YoNoid.Core.World;

/// <summary>
/// The camera of a horizontally scrolling level: where the left edge of the screen is, in level pixels, plus the
/// vertical scroll. Limits and the player dead zone are the original's (rom-notes.md, "Milestone 3 research" and
/// "Player movement").
/// </summary>
public sealed class Camera
{
    public const int ScreenWidth = 256;

    /// <summary>The player stays between these screen X values while the camera scrolls (Verified, level 1).</summary>
    public const int DeadZoneLeft = 43, DeadZoneRight = 77;

    /// <summary>Largest vertical scroll seen in level 1 (Hypothesis that it is the real limit).</summary>
    public const int Level1MaxY = 28;

    public int MaxX { get; }
    public int MaxY { get; }

    /// <summary>Level X of the left screen edge.</summary>
    public int X { get; private set; }

    /// <summary>Vertical scroll in pixels (the nametable row offset of the top screen line).</summary>
    public int Y { get; private set; }

    public Camera(int levelWidthPixels, int maxY = Level1MaxY)
    {
        MaxX = Math.Max(0, levelWidthPixels - ScreenWidth);
        MaxY = maxY;
    }

    public void SetX(int x) => X = Math.Clamp(x, 0, MaxX);

    public void SetY(int y) => Y = Math.Clamp(y, 0, MaxY);

    /// <summary>
    /// Scrolls just enough to keep a player at <paramref name="playerLevelX"/> inside the dead zone (the screen
    /// does not move while he is inside it). Returns the player's screen X afterwards.
    /// </summary>
    public int FollowX(int playerLevelX)
    {
        int screenX = playerLevelX - X;
        if (screenX > DeadZoneRight) SetX(playerLevelX - DeadZoneRight);
        else if (screenX < DeadZoneLeft) SetX(playerLevelX - DeadZoneLeft);
        return playerLevelX - X;
    }
}

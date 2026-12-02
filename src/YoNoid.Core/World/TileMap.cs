using YoNoid.Core.Ppu;

namespace YoNoid.Core.World;

/// <summary>
/// Collision queries, done the way the original does them: by reading the tile that is currently in the
/// nametable at a screen position (rom-notes.md, "Collision reads the nametable"). The map is therefore whatever the
/// column streamer and the game's own tile changes (platforms, objects) have put into video memory.
/// </summary>
public static class TileMap
{
    /// <summary>
    /// Solid tile range of level 1: tile numbers $B4-$BF. In the original the bounds are RAM variables ($0094, $0095;
    /// $0096 replaces the lower one in one state), constant in level 1; other levels are unchecked.
    /// </summary>
    public const int Level1SolidFrom = 0xB4, Level1SolidBefore = 0xC0;

    /// <summary>
    /// The tile under a screen position. Mirrors the original's address calculation: X is the screen X plus the
    /// scroll (the level starts in nametable 1, so the nametable-space scroll is cameraX + 256, modulo 512); Y is the
    /// screen Y plus one plus the vertical scroll, wrapping at 240.
    /// </summary>
    public static int TileAtScreen(NesPpu ppu, int cameraX, int cameraY, int screenX, int screenY)
    {
        int x = (screenX + cameraX + 256) & 511;
        int y = (screenY + 1 + cameraY) % 240;
        int col = x >> 3;
        return ppu.Nametables[(col >> 5) * 0x400 + (y >> 3) * 32 + (col & 31)];
    }

    /// <summary>The tile under a level position (convenience for tests and the viewer; the camera must show it in the window).</summary>
    public static int TileAtLevel(NesPpu ppu, int levelX, int levelY)
    {
        int col = (levelX + 256) & 511;
        return ppu.Nametables[(col >> 8) * 0x400 + (levelY >> 3) * 32 + ((col >> 3) & 31)];
    }

    public static bool IsSolid(int tile) => tile >= Level1SolidFrom && tile < Level1SolidBefore;
}

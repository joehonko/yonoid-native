using YoNoid.Core.Ppu;

namespace YoNoid.Core.World;

/// <summary>
/// Keeps the two nametables filled with the part of the level around the camera, the way the original does it:
/// one 26-tile column at a time, written 352 px to the right of the screen's left edge when scrolling right and
/// 96 px to the left of it when scrolling left. The window (56 of the 64 columns) never reaches the
/// visible area, so the half-built blocks of the original (attribute bytes arrive a frame later) are invisible
/// and we write each block's full attribute byte together with its column.
/// Level 1 starts in the second nametable: level tile column t lives in nametable column (t + 32) mod 64.
/// Rows 26-29 (water and status bar) are never touched here.
/// </summary>
public sealed class ColumnStreamer
{
    public const int AheadRight = 352, BehindLeft = 96;
    public const int PlayfieldRows = 26;

    private readonly NesPpu _ppu;
    private readonly int _tileColumns;
    private readonly Func<int, int, int> _tile;
    private readonly Func<int, int, byte> _blockColour;

    /// <summary>Block rows of a horizontal level map (7 blocks of 4 tiles).</summary>
    public const int BlockRows = 7;
    private int _left, _right;   // the right and left trigger columns of the last camera position (they follow the camera in both directions)

    /// <summary>Raised for every column written: level tile column. For tests and debugging.</summary>
    public event Action<int>? ColumnWritten;

    /// <summary>A streamer for a level map: its width in tiles, the tile at (tile column, tile row) and the colour byte of the block at (block column, block row).</summary>
    public ColumnStreamer(NesPpu ppu, int tileColumns, Func<int, int, int> tile, Func<int, int, byte> blockColour)
    {
        _ppu = ppu;
        _tileColumns = tileColumns;
        _tile = tile;
        _blockColour = blockColour;
    }

    /// <summary>Fills the whole window for a camera position (level start, or a jump).</summary>
    public void Reset(int cameraX)
    {
        _left = LeftColumn(cameraX);
        _right = _left - 1;
        Update(cameraX);
    }

    /// <summary>Writes the columns that the camera movement has brought into the window.</summary>
    public void Update(int cameraX)
    {
        int wantRight = RightColumn(cameraX), wantLeft = LeftColumn(cameraX);
        while (_right < wantRight) WriteColumn(++_right);
        _right = wantRight;   // scrolling back left moves the trigger back without writing
        while (_left > wantLeft) WriteColumn(--_left);
        _left = wantLeft;
    }

    private static int RightColumn(int cameraX) => (cameraX + AheadRight) >> 3;

    private static int LeftColumn(int cameraX) => (cameraX - BehindLeft) >> 3;   // arithmetic shift: floors negatives

    public static int NametableColumn(int tileColumn) => (tileColumn + 32) & 63;

    private void WriteColumn(int t)
    {
        if (t < 0 || t >= _tileColumns) return;   // the original writes junk past the level end; never visible
        int col = NametableColumn(t);
        int nt = (col >> 5) * 0x400, c = col & 31;
        for (int row = 0; row < PlayfieldRows; row++)
            _ppu.Nametables[nt + row * 32 + c] = (byte)_tile(t, row);

        // One attribute byte covers a 4x4 tile block; the level's block colour byte has exactly that layout.
        int attrCol = c >> 2;
        for (int blockRow = 0; blockRow < BlockRows; blockRow++)
        {
            int at = nt + 0x3C0 + blockRow * 8 + attrCol;
            byte color = _blockColour(t >> 2, blockRow);
            // The bottom block row shares its attribute byte with the water / status bar rows (26-27): the lower half
            // belongs to that band and is not ours to write (Verified: it differs per nametable in a snapshot).
            _ppu.Nametables[at] = blockRow == BlockRows - 1 ? (byte)((color & 0x0F) | (_ppu.Nametables[at] & 0xF0)) : color;
        }
        ColumnWritten?.Invoke(t);
    }
}

namespace YoNoid.Core.Ppu;

/// <summary>
/// What the picture hardware is set to for one scanline. A normal frame is a few bands of identical
/// settings (see <see cref="NesPpu.SetBand"/>); mid-frame tricks such as a fixed status bar are just a
/// different setup for the lines below the split.
/// </summary>
public struct LineSetup
{
    /// <summary>Horizontal scroll inside the starting nametable, 0-255 (coarse tile column and fine pixel).</summary>
    public int ScrollX;

    /// <summary>Which of the two side-by-side nametables the line starts in (0 or 1).</summary>
    public int NametableX;

    /// <summary>
    /// Pixel row inside the nametable for this line: tile row * 8 + fine row. Rows 0-29 hold tiles; the
    /// picture wraps from row 29 back to row 0, as the hardware does.
    /// </summary>
    public int YOffset;

    /// <summary>4 KB CHR bank used for background tiles (and for sprite tiles with an odd tile number).</summary>
    public int BackgroundBank;

    /// <summary>4 KB CHR bank used for sprite tiles with an even tile number.</summary>
    public int SpriteBank;

    public bool SpritesEnabled;

    /// <summary>Background switched off (mask bit 3 clear): the line shows the backdrop colour, sprites still draw.</summary>
    public bool BackgroundHidden;

    /// <summary>Mask bits 1 / 2 clear: the background / sprites are hidden in the leftmost 8 pixels.</summary>
    public bool HideLeftBackground, HideLeftSprites;

    /// <summary>The setup for a PPUMASK value (the sprite and background switches and the left-edge clipping).</summary>
    public readonly LineSetup WithMask(int mask) => this with
    {
        SpritesEnabled = (mask & 0x10) != 0,
        BackgroundHidden = (mask & 0x08) == 0,
        HideLeftBackground = (mask & 0x02) == 0,
        HideLeftSprites = (mask & 0x04) == 0,
    };
}

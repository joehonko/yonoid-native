namespace YoNoid.Core.Ppu;

/// <summary>
/// A sprite the hardware list cannot hold: one whose top part is above the picture. When <see cref="Active"/>, the
/// renderer draws this entry instead of the list entry of the same slot. <see cref="Y"/> is in list units (one less than
/// the top line) and may be negative. Used only by the "draw sprites cut at the top" option.
/// </summary>
public struct SpriteOverride
{
    public bool Active;
    public int Y;
    public byte Tile, Attribute, X;
}

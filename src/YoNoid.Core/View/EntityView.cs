namespace YoNoid.Core.View;

/// <summary>Slot 0 the player, 2 the yo-yo, 1 and 3-6 small effects (points), 7-15 enemies and items (the logic has no item flag yet; <see cref="EntityView.Kind"/> tells them apart).</summary>
public enum EntityRole : byte { Player, Yoyo, Effect, Enemy }

/// <summary>
/// One thing drawn on screen. Only objects the original would draw appear here (flags say on screen, picture not
/// $7C-$7F). Positions are screen pixels. The picture is the original's picture number; the native renderer maps it to
/// an image. Flip, priority and palette come from the ROM's layouts and are applied when the pieces are placed.
/// </summary>
public struct EntityView
{
    /// <summary>Stable while the object lives, never reused for another object (see <see cref="FrameViewBuilder"/>).</summary>
    public int Id;
    /// <summary>The object-table slot (0-15) the classic logic keeps it in.</summary>
    public byte Slot;
    public EntityRole Role;
    /// <summary>Enemies and items: kind ($0670 + slot). Other roles: 0.</summary>
    public byte Kind;
    /// <summary>Picture number ($0630 + slot).</summary>
    public int Picture;
    public byte X, Y;
    /// <summary>The object's flags ($0600 + slot); bits 4-5 change the clipping rules (above / below the screen), bit 2 puts the sprites behind the background. There is no object-level flip: facing is part of the picture number, any flip comes from the ROM layout.</summary>
    public byte Flags;
    /// <summary>Flags bit 2: all of the object's sprites are drawn behind the background.</summary>
    public bool BehindBackground;
    /// <summary>Order the original draws it in: 0 = first. Equal to its position in <see cref="FrameView.Entities"/>.</summary>
    public int Priority;
}

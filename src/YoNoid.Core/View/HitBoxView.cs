namespace YoNoid.Core.View;

public enum HitBoxKind : byte { Player, Yoyo, Object }

/// <summary>
/// A contact box the logic used this step, in screen pixels: left and top inclusive, right and bottom as the checks
/// compare them. For the hit-box overlay only: it shows that boxes come from the logic and its data, never from art.
/// </summary>
public struct HitBoxView
{
    public HitBoxKind Kind;
    /// <summary>The object slot (0 player, 2 yo-yo, 7-15 enemies and items).</summary>
    public byte Slot;
    public int Left, Top, Right, Bottom;
}

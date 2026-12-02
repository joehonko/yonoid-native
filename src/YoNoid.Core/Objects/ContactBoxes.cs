namespace YoNoid.Core.Objects;

/// <summary>
/// The contact boxes the last contact check used, in screen pixels (left and top inclusive, as the checks compare
/// them). Written by <see cref="ObjectSystem.ContactsAndTimer"/> for presentation only (the hit-box overlay); the logic
/// never reads it, so it cannot change how the game plays.
/// </summary>
public sealed class ContactBoxes
{
    /// <summary>The contact checks ran in the last call (they are skipped during a knockback and when the timer runs out).</summary>
    public bool Checked;
    /// <summary>Counts the checks that built boxes: a reader sees whether a check ran since it last looked (some steps never call the contact routine at all).</summary>
    public int Serial;

    /// <summary>The player's box: <see cref="PlayerBottom"/> is the feet line.</summary>
    public byte PlayerLeft, PlayerRight, PlayerTop, PlayerBottom;

    /// <summary>The yo-yo's box, when it was out and checked.</summary>
    public bool YoyoChecked;
    public byte YoyoLeft, YoyoRight, YoyoTop, YoyoBottom;

    /// <summary>Per object slot (enemies and items, slots 7-15): whether it had a box (visible and not harmless) and the box; bottom is the object's Y.</summary>
    public bool[] Has { get; } = new bool[16];
    public byte[] Left { get; } = new byte[16];
    public byte[] Right { get; } = new byte[16];
    public byte[] Top { get; } = new byte[16];
    public byte[] Bottom { get; } = new byte[16];
}

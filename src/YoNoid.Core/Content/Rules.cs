namespace YoNoid.Core.Content;

/// <summary>
/// Behaviour the original's code gives to particular kinds by number (rom-notes N7, "behaviour tied to numbers").
/// As data, any kind can have it; the classic kinds carry exactly the original's.
/// </summary>
[Flags]
public enum KindRules
{
    None = 0,
    /// <summary>Kind $0D: its slot becomes the second sprite-order slot when it appears.</summary>
    SpriteOrder = 1 << 0,
    /// <summary>Kind $16: touching it gives the halo power instead of hurting.</summary>
    GivesHalo = 1 << 1,
    /// <summary>Kind $31: while the player is powered up a harmless one is stood on, never collected.</summary>
    StoodOnWhenPowered = 1 << 2,
    /// <summary>Kind $43: its drop ($50 with kind $FF) is one of the four random drops.</summary>
    RandomDrop = 1 << 3,
    /// <summary>Kind $57: the drop's X offset is mirrored when its picture is $8A or higher.</summary>
    MirroredDrop = 1 << 4,
    /// <summary>Kind $61: crushes the player against a wall (early in its script) and crushes instead of hurting.</summary>
    Crusher = 1 << 5,
    /// <summary>Kind $6D: leaving the screen to the left clears world flag bit 4.</summary>
    ClearsWorldBit4 = 1 << 6,
    /// <summary>Kinds $74-$76: the animation keeps running while falling.</summary>
    AnimatesWhileFalling = 1 << 7,
    /// <summary>Kinds $79, $7A: stay put on screen while it scrolls sideways.</summary>
    Pinned = 1 << 8,
    /// <summary>Kinds $84, $86: can drop objects near the bottom of the screen too.</summary>
    DropsLow = 1 << 9,
    /// <summary>Kinds $A0-$A5: the yo-yo hits them through toughness bit 7 and defeats them at once.</summary>
    YoyoBreaks = 1 << 10,
    /// <summary>Kinds $AA-$AD: never hurt the player.</summary>
    NeverHurts = 1 << 11,
    /// <summary>The player cannot stand on it.</summary>
    NotStandable = 1 << 12,
    /// <summary>Its side push never crushes.</summary>
    NoCrushPush = 1 << 13,
    /// <summary>Kind $5F: follows the first object of its partner kind (or disappears); its ground probe is 16 px lower.</summary>
    Follower = 1 << 14,
}

/// <summary>Behaviour the original's code gives to particular scripts by number.</summary>
[Flags]
public enum ScriptRules
{
    None = 0,
    /// <summary>Script $0C: a trampoline; jumping off it is stronger early in the script.</summary>
    Trampoline = 1 << 0,
    /// <summary>Script $0D: as a defeat script, no score and the object stays hittable.</summary>
    DefeatQuietly = 1 << 1,
    /// <summary>Script $0F: no reaction to the player coming near.</summary>
    NoReaction = 1 << 2,
    /// <summary>Scripts $72-$74: the object stays put on screen while it scrolls sideways.</summary>
    Pinned = 1 << 3,
}

/// <summary>Pictures, kinds and scripts the logic itself uses (rom-notes N7).</summary>
public sealed record CommonIds
{
    /// <summary>The hit spark ($2A) and the points picture ($2B); objects showing either count down and vanish.</summary>
    public byte SparkPicture { get; init; } = 0x2A;
    public byte PointsPicture { get; init; } = 0x2B;
    /// <summary>The halo ($22) and the helper ($CC) in slot 3.</summary>
    public byte HaloPicture { get; init; } = 0x22;
    public byte HelperPicture { get; init; } = 0xCC;
    /// <summary>The player's magic pose: on land ($05) and swimming ($C6).</summary>
    public byte MagicPose { get; init; } = 0x05;
    public byte MagicPoseSwimming { get; init; } = 0xC6;
    /// <summary>What the strong magic turns enemies into: kind $05 running script $0D.</summary>
    public byte MagicVictimKind { get; init; } = 0x05;
    public byte MagicVictimScript { get; init; } = 0x0D;
}

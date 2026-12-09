namespace YoNoid.Core.Player;

/// <summary>
/// One slot of the object table: the original's 16 columns of $0600-$06FF for this slot, plus the per-slot bytes the
/// object system keeps in other RAM pages (rom-notes.md, RAM map; classic "Milestone 5 research"). Field names give the
/// enemies' meaning (slots 7-15); the other roles reuse some fields for their own purposes (the yo-yo through
/// <see cref="YoyoView"/>, slot 3's halo and the sparks keep a height or countdown in <see cref="Script"/>). Bytes stay
/// bytes so the original's 8-bit arithmetic carries over.
/// </summary>
public sealed class GameObject(ObjectTable? table = null)
{
    // Presence: the parts of the original's flags byte $0600 (rom-notes N6). The side an object waits on is stored, not
    // worked out from its position (in level 13 a script moves objects while they wait), and it is kept apart from
    // the drawn bit that a blink toggles. Changing a part keeps the screen bytes (the original changes only the flags).
    private bool _inUse, _drawn;
    private HorizontalSide _horizontal;
    private VerticalSide _vertical;

    /// <summary>Bit 0: the slot is in use.</summary>
    public bool InUse { get => _inUse; set { var keep = Screen; _inUse = value; Screen = keep; } }
    /// <summary>Bit 1: drawn (on screen on both axes; a blink toggles it).</summary>
    public bool Drawn { get => _drawn; set { var keep = Screen; _drawn = value; Screen = keep; } }
    /// <summary>Bit 2: drawn behind the background.</summary>
    public bool Behind;
    /// <summary>Bit 3 (classic): only seen in the yo-yo's $FF; meaning unknown.</summary>
    public bool Bit3;
    /// <summary>Bits 7-6: the side the object waits on beside the screen.</summary>
    public HorizontalSide Horizontal { get => _horizontal; set { var keep = Screen; _horizontal = value; Screen = keep; } }
    /// <summary>Bits 5-4: the side the object waits on above or below the screen.</summary>
    public VerticalSide Vertical { get => _vertical; set { var keep = Screen; _vertical = value; Screen = keep; } }

    /// <summary>$0600 as the original's byte, built from the presence parts (and split into them when set).</summary>
    public byte ClassicFlags
    {
        get => (byte)((int)_horizontal << 6 | (int)_vertical << 4 | (Bit3 ? 8 : 0) | (Behind ? 4 : 0) | (_drawn ? 2 : 0) | (_inUse ? 1 : 0));
        set
        {
            var keep = Screen;
            _inUse = (value & 1) != 0;
            _drawn = (value & 2) != 0;
            Behind = (value & 4) != 0;
            Bit3 = (value & 8) != 0;
            _vertical = (VerticalSide)(value >> 4 & 3);
            _horizontal = (HorizontalSide)(value >> 6);
            Screen = keep;
        }
    }

    /// <summary>Flags 0: the slot is free.</summary>
    public bool IsEmpty => !InUse && !Drawn && !Behind && !Bit3 && Horizontal == HorizontalSide.None && Vertical == VerticalSide.None;
    /// <summary>Flags exactly 3: in use, drawn, on screen, nothing else.</summary>
    public bool IsShown => InUse && Drawn && !Behind && !Bit3 && Horizontal == HorizontalSide.None && Vertical == VerticalSide.None;
    /// <summary>Flags bits 0 and 1 set: in use and drawn (other bits ignored).</summary>
    public bool IsVisible => InUse && Drawn;
    /// <summary>In use with no waiting side (drawn or not): flags & $F1 = 1.</summary>
    public bool IsInsideScreen => InUse && Horizontal == HorizontalSide.None && Vertical == VerticalSide.None;
    /// <summary>Flags exactly $31: waiting above, nothing else.</summary>
    public bool IsPlainWaitingAbove => InUse && !Drawn && !Behind && !Bit3 && Horizontal == HorizontalSide.None && Vertical == VerticalSide.Above;
    /// <summary>
    /// The original's test for "waiting right" (flags & $C3 = $41): in use, not drawn, right side. A stunned object in
    /// its hidden blink phase on the right side would pass too (the N5 ambiguity; unreachable in the shipped game).
    /// </summary>
    public bool WaitsRight => InUse && !Drawn && Horizontal == HorizontalSide.Right;
    /// <summary>The original's test for "waiting left" (flags & $C3 = $C1); see <see cref="WaitsRight"/>.</summary>
    public bool WaitsLeft => InUse && !Drawn && Horizontal == HorizontalSide.Left;
    /// <summary>Waiting beside the screen (right or left) and not stunned: what a wider picture shows (N5).</summary>
    public bool WaitsBeside => Stun == 0 && (WaitsRight || WaitsLeft);
    /// <summary>The original's tests for waiting below / above (flags & $31 = $11 / $31, the drawn bit ignored).</summary>
    public bool WaitsBelow => InUse && Vertical == VerticalSide.Below;
    public bool WaitsAbove => InUse && Vertical == VerticalSide.Above;

    /// <summary>
    /// Just above the screen and not drawn (N18, decision 0014): pushed or jumped off the top (flags $81) or waiting above
    /// ($31), with a screen byte that says so (the upper half, counted back from line 0).
    /// </summary>
    public bool IsAboveScreen => InUse && !Drawn && Y >= 0x80
        && (Horizontal == HorizontalSide.PlayerAbove && Vertical == VerticalSide.None || Horizontal == HorizontalSide.None && Vertical == VerticalSide.Above);

    /// <summary>Flags 0: the slot is freed.</summary>
    public void Clear() => ClassicFlags = 0;
    /// <summary>Flags 3: in use, drawn, on screen.</summary>
    public void Show() => ClassicFlags = 3;
    /// <summary>Flags $41 / $C1 / $11 / $31: in use, waiting on one side only.</summary>
    public void Wait(HorizontalSide side) => ClassicFlags = (byte)((int)side << 6 | 1);
    public void Wait(VerticalSide side) => ClassicFlags = (byte)((int)side << 4 | 1);
    /// <summary>Flags $81: level 1's sway pushed the object above the top of the screen.</summary>
    public void PushOffTop() => ClassicFlags = 0x81;
    /// <summary>The whole presence of another object (an emitted object starts where its emitter is).</summary>
    public void CopyPresence(GameObject other) => ClassicFlags = other.ClassicFlags;

    // Position: in level pixels. The original keeps an 8-bit screen position per axis instead, plus the waiting side;
    // its screen byte is (level position - the table's origin), wrapped to a byte, and a waiting side counts one byte
    // range (256 px) further out, the rule of the original's shifts (rom-notes N5). Writing a screen byte places the
    // object in the level accordingly; the original's byte arithmetic and wrap-around run unchanged on the bytes.
    /// <summary>Level X in pixels.</summary>
    public int LevelX;
    /// <summary>Level Y in pixels.</summary>
    public int LevelY;

    /// <summary>The screen position the level position stands for: the byte plus one screen per waiting side.</summary>
    public int ScreenX => LevelX - (table?.OriginX ?? 0);
    public int ScreenY => LevelY - (table?.OriginY ?? 0);

    private int SideX => WaitsRight ? 256 : WaitsLeft ? -256 : 0;
    private int SideY => WaitsBelow ? 256 : WaitsAbove ? -256 : 0;

    /// <summary>$0610: the original's screen X byte.</summary>
    public byte X
    {
        get => (byte)ScreenX;
        set => LevelX = (table?.OriginX ?? 0) + value + SideX;
    }

    /// <summary>$0620: the original's screen Y byte.</summary>
    public byte Y
    {
        get => (byte)ScreenY;
        set => LevelY = (table?.OriginY ?? 0) + value + SideY;
    }

    /// <summary>Both screen bytes: a presence change keeps them, and the level position follows the new side.</summary>
    private (byte X, byte Y) Screen
    {
        get => (X, Y);
        set => (X, Y) = value;
    }

    /// <summary>
    /// $0630: sprite frame (picture number). The original's pictures are $00-$FF; new content's are $100 and up (named
    /// pack images in groups of four, decision 0007); the classic views keep the low byte.
    /// </summary>
    public int Frame;
    /// <summary>$0640: script number ($FF = path mode, 0 = none).</summary>
    public byte Script;
    /// <summary>$0650: position in the script.</summary>
    public byte ScriptPos;
    /// <summary>$0660: the object's entry in the level's object list.</summary>
    public byte Entry;
    /// <summary>$0670: kind.</summary>
    public byte Kind;
    /// <summary>$0680: attribute bits (bit 7 no ground checks, 6 counted wait, 5 harmless / fast, 4 faces the player, 3 falling, 2 jumping, 1 no probes, low bits sprite colours).</summary>
    public byte Attributes;
    /// <summary>$0690: speed (1/8 px per frame).</summary>
    public byte Speed;
    /// <summary>$06A0: movement accumulator.</summary>
    public byte Accumulator;
    /// <summary>$06B0: hits left / item type.</summary>
    public byte Toughness;
    /// <summary>$06C0: animation countdown ($FF = none).</summary>
    public byte AnimTimer;
    /// <summary>$06D0: jump speed (bit 7 = rising) / wait length / path number.</summary>
    public byte JumpOrWait;
    /// <summary>$06E0: wait countdown (script paused while not 0); jump strength.</summary>
    public byte WaitTimer;
    /// <summary>$06F0: direction of travel, 0-23 (0 down, 6 left, 12 up, 18 right); bit 7/6 in path mode.</summary>
    public byte Heading;

    /// <summary>$0352 + slot: stun countdown after a yo-yo hit (unreachable in the shipped game: rom-notes N6).</summary>
    public byte Stun;
    /// <summary>$0360 / $0370 / $0380 + slot: contact box left, right (0 = no contact) and top, rebuilt every frame.</summary>
    public byte BoxLeft, BoxRight, BoxTop;
    /// <summary>$0390 + slot: hits taken (bosses).</summary>
    public byte Hits;

    /// <summary>
    /// The 16 table columns in the original's RAM order ($0600, $0610, ... $06F0) as get/set pairs, for the classic view
    /// of the state (the test adapter).
    /// </summary>
    public static readonly (Func<GameObject, byte> Get, Action<GameObject, byte> Set)[] ClassicColumns =
    [
        (o => o.ClassicFlags, (o, v) => o.ClassicFlags = v),
        (o => o.X, (o, v) => o.X = v),
        (o => o.Y, (o, v) => o.Y = v),
        (o => (byte)o.Frame, (o, v) => o.Frame = v),
        (o => o.Script, (o, v) => o.Script = v),
        (o => o.ScriptPos, (o, v) => o.ScriptPos = v),
        (o => o.Entry, (o, v) => o.Entry = v),
        (o => o.Kind, (o, v) => o.Kind = v),
        (o => o.Attributes, (o, v) => o.Attributes = v),
        (o => o.Speed, (o, v) => o.Speed = v),
        (o => o.Accumulator, (o, v) => o.Accumulator = v),
        (o => o.Toughness, (o, v) => o.Toughness = v),
        (o => o.AnimTimer, (o, v) => o.AnimTimer = v),
        (o => o.JumpOrWait, (o, v) => o.JumpOrWait = v),
        (o => o.WaitTimer, (o, v) => o.WaitTimer = v),
        (o => o.Heading, (o, v) => o.Heading = v),
    ];
}

/// <summary>Bits 7-6 of the original's object flags.</summary>
public enum HorizontalSide : byte
{
    None = 0,
    Right = 1,
    /// <summary>Bit 7 alone: the player above the top of the screen ($81; also level 1's sway).</summary>
    PlayerAbove = 2,
    Left = 3,
}

/// <summary>Bits 5-4 of the original's object flags.</summary>
public enum VerticalSide : byte
{
    None = 0,
    Below = 1,
    /// <summary>Bit 5 alone: never seen.</summary>
    Unused = 2,
    Above = 3,
}

/// <summary>The yo-yo's meaning of the shared object fields (slot 2).</summary>
public sealed class YoyoView(GameObject o)
{
    public GameObject Object => o;
    /// <summary>$0652: distance out in steps of 4 px ($FF = in the hand).</summary>
    public byte Distance { get => o.ScriptPos; set => o.ScriptPos = value; }
    /// <summary>$0662: direction (0 right, 1 left).</summary>
    public byte Direction { get => o.Entry; set => o.Entry = value; }
    /// <summary>$0672: state (bit 7 coming back, bit 6 thrown upwards).</summary>
    public byte State { get => o.Kind; set => o.Kind = value; }
    /// <summary>$0692: height at the throw.</summary>
    public byte ThrowHeight { get => o.Speed; set => o.Speed = value; }
    /// <summary>$06A2: current curve height.</summary>
    public byte CurveHeight { get => o.Accumulator; set => o.Accumulator = value; }
    /// <summary>$06B2: curve step.</summary>
    public byte CurveStep { get => o.Toughness; set => o.Toughness = value; }
    /// <summary>$06C2: curve direction.</summary>
    public byte CurveDirection { get => o.AnimTimer; set => o.AnimTimer = value; }
}

/// <summary>
/// The original's object table: 16 slots. Slot 0 is the player, slot 2 the yo-yo, slot 3 an item power's helper,
/// slots 4-6 small effects (points, sparks), slots 7-15 enemies and items.
/// </summary>
public sealed class ObjectTable
{
    public const int Slots = 16;
    public const int PlayerSlot = 0, YoyoSlot = 2, HelperSlot = 3, FirstEffectSlot = 4, FirstEnemySlot = 7;

    private readonly GameObject[] _slots;

    public ObjectTable()
    {
        _slots = new GameObject[Slots];
        for (int s = 0; s < Slots; s++) _slots[s] = new GameObject(this);
        Yoyo = new YoyoView(_slots[YoyoSlot]);
    }

    /// <summary>
    /// The level position of screen byte 0: the objects' screen bytes are their level positions minus this origin. It
    /// follows the camera: a scroll step moves it with the original's shift (<see cref="MoveOrigin"/>), and the end of
    /// each step re-aligns it with the camera (<see cref="AlignOrigin"/>) after set-ups and area changes.
    /// </summary>
    public int OriginX { get; private set; }
    public int OriginY { get; private set; }

    /// <summary>Moves the origin and every object with it: all screen bytes stay as they were.</summary>
    public void MoveOrigin(int dx, int dy)
    {
        OriginX += dx;
        OriginY += dy;
        foreach (var o in _slots)
        {
            o.LevelX += dx;
            o.LevelY += dy;
        }
    }

    /// <summary>Puts the origin at the camera, keeping every screen byte.</summary>
    public void AlignOrigin(int cameraX, int cameraY)
    {
        LastAlignment = (cameraX - OriginX, cameraY - OriginY);
        MoveOrigin(LastAlignment.X, LastAlignment.Y);
    }

    /// <summary>How far the last <see cref="AlignOrigin"/> moved the origin (0 while the scroll shifts kept it at the camera).</summary>
    public (int X, int Y) LastAlignment { get; private set; }

    public GameObject this[int slot] => _slots[slot];

    /// <summary>Slot 2 with the yo-yo's names for its fields.</summary>
    public YoyoView Yoyo { get; }
}

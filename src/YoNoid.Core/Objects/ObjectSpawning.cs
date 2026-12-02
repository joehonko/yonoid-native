using YoNoid.Core.Content;
using YoNoid.Core.Player;

namespace YoNoid.Core.Objects;

/// <summary>
/// Creating objects: the column-trigger spawner run by the scroll code (fixed bank), the set-up from the kind tables
/// (bank 1 entry 3), and objects created by other objects (dropped items, emitted along paths).
/// </summary>
public sealed partial class ObjectSystem
{
    /// <summary>
    /// Where an object appears when its column scrolls in (screen bytes before the fine scroll is taken off): 13 px past
    /// the right edge ($0D, waiting right), 4 px past the left edge ($FC, waiting left), and in vertical levels row $E0
    /// (on screen at the bottom, or one screen up: waiting above). The other edges a real widescreen would move.
    /// </summary>
    public const int SpawnRight = 0x0D, SpawnLeft = 0xFC, SpawnRowY = 0xE0;

    /// <summary>
    /// Wide gameplay (decision 0010): the side areas are 64 px wide, so the spawner reads the trigger column two level
    /// columns further out and objects appear 64 px further out than the original's (screen bytes $4D and $BC).
    /// </summary>
    public const int WideSide = 0x40, WideColumns = WideSide / 32, WideSpawnRight = SpawnRight + WideSide, WideSpawnLeft = SpawnLeft - WideSide;

    /// <summary>
    /// The wide edges apply: wide gameplay in a horizontal part (a vertical part has no side areas to fill), not in the
    /// title's demo (its recorded inputs are for the original's game).
    /// </summary>
    private bool WideEdges => Rules.WideGameplay && (_level.CameraMode & (CameraModes.Vertical | CameraModes.Demo)) == 0;

    /// <summary>
    /// The scroll code moves the spawning edges every 8 px of scroll: one 8 px step per call, four steps per level
    /// column (32 px). <paramref name="right"/> = the camera moved right.
    /// </summary>
    public void StepSpawnColumns(bool right)
    {
        var edges = Edges.Of(World);
        edges.Step(right, (_level.CameraMode & CameraModes.Vertical) != 0);
        edges.To(World);
    }

    /// <summary>The spawner's edge counters (<see cref="WorldState"/>), so the wide catch-up can step copies of them.</summary>
    private struct Edges
    {
        public byte InColumn, Right, Left, High;

        public static Edges Of(WorldState w) => new() { InColumn = w.ColumnStep, Right = w.RightColumn, Left = w.LeftColumn, High = w.ColumnHigh };

        public readonly void To(WorldState w) => (w.ColumnStep, w.RightColumn, w.LeftColumn, w.ColumnHigh) = (InColumn, Right, Left, High);

        public void Step(bool right, bool vertical)
        {
            if (right)
            {
                if (++InColumn < 4) return;
                InColumn = 0;
                if (++Right == 0 && !vertical) High |= 0x80;
                if (++Left == 0 && !vertical) High |= 0x40;
            }
            else
            {
                if (InColumn-- != 0) return;
                InColumn = 3;
                if (Right-- == 0 && !vertical) High &= 0x7F;
                if (Left-- == 0 && !vertical) High &= 0xBF;
            }
        }

        /// <summary>The trigger table index the edge reads: the column with its ninth bit.</summary>
        public readonly int Column(bool leftEdge) => leftEdge ? ((High & 0x40) != 0 ? 0x100 : 0) + Left : ((High & 0x80) != 0 ? 0x100 : 0) + Right;
    }

    /// <summary>
    /// The spawner (fixed bank), run after each 8 px scroll step. <paramref name="direction"/> is the scroll code's
    /// direction byte ($41 right, $42 left), <paramref name="newFine"/> the fine scroll (X or Y) after the step. The level column
    /// at the edge the camera moves towards may hold an object (column trigger table → entry of the object list: Y and
    /// kind). The entry's low two Y bits pick which of the column's four 8 px steps creates it. An object is not created
    /// twice: an occupied slot with the same list entry blocks it. It waits just outside the screen edge.
    /// </summary>
    public void SpawnForScroll(int direction, int newFine)
    {
        if ((_level.CameraMode & CameraModes.NoSpawning) != 0) return;
        // Vertical scrolling (directions 4 down, 8 up): the same table walk with the row edges, and the objects appear at the
        // bottom edge ("fine" is then the fine vertical scroll).
        bool vertical = (direction & 3) == 0;
        bool leftEdge = vertical ? (direction & 8) != 0 : (direction & 3) >> 1 != 0;
        int index = Edges.Of(World).Column(leftEdge);
        if (!vertical && (_level.CameraMode & CameraModes.Vertical) != 0 && (index & 0xFF) >= 0xFC) return;
        int fine = _level.FineX & 7;   // the fine scroll before this step (it is stored after the spawner runs)
        if (!vertical && WideEdges)
        {
            // A column whose object found no free slot at the wide edge gets a second chance at the original's edge, so
            // the wider band never loses an object the original would create.
            if (_missed.Contains(Missed(index, leftEdge)))
                SpawnBeside(index, leftEdge, newFine, (leftEdge ? SpawnLeft : SpawnRight) - fine, direction, retry: true);
            // (the scroll code has set the page already; the fine scroll is stored after the spawner)
            if (Reachable(_level.Page * 256 + newFine, leftEdge, WideSide))
                SpawnBeside(index + (leftEdge ? -WideColumns : WideColumns), leftEdge, newFine, (leftEdge ? WideSpawnLeft : WideSpawnRight) - fine, direction);
            return;
        }
        // The trigger table and the object list sit in the level's own bank (mapped while the scroll code runs).
        int entry = LevelByte(World.TriggerTable + index);
        if (entry == 0) return;

        int list = World.UseSecondList != 0 ? World.SecondObjectList : World.ObjectList;
        byte place = LevelByte(list + (byte)(entry * 2));
        byte kind = LevelByte(list + (byte)(entry * 2 + 1));
        if ((newFine & 0x18) != (place & 3) << 3) return;
        int s = FindSlotFor((byte)entry);
        if (s == 0) return;

        if (vertical)
        {
            O[s].Y = (byte)(SpawnRowY - (_level.FineY & 7));
            if (leftEdge) O[s].Wait(VerticalSide.Above);
            else O[s].Show();
            O[s].X = (byte)(((place & 0x7C) << 1) + 4);
            SetUp(s, (byte)entry, kind, direction);
            return;
        }

        O[s].Y = (byte)(((place & 0x7C) << 1) + 8 - _level.FineY);
        if (!leftEdge)
        {
            O[s].X = (byte)(SpawnRight - fine);
            O[s].Wait(HorizontalSide.Right);
        }
        else
        {
            O[s].X = (byte)(SpawnLeft - fine);
            O[s].Wait(HorizontalSide.Left);
        }
        Spawned?.Invoke(s, index);
        SetUp(s, (byte)entry, kind, direction);
    }

    /// <summary>
    /// Wide gameplay: the horizontal spawn of trigger index <paramref name="index"/>, waiting beside the screen at screen
    /// byte <paramref name="x"/>. The same table walk as the original's; callers read only columns the original's edge
    /// will reach too (<see cref="Reachable"/>), so nothing past the part's end is read.
    /// </summary>
    private void SpawnBeside(int index, bool leftEdge, int newFine, int x, int direction, bool retry = false)
    {
        if (index < 1) return;
        int entry = LevelByte(World.TriggerTable + index);
        if (entry == 0) return;
        int list = World.UseSecondList != 0 ? World.SecondObjectList : World.ObjectList;
        byte place = LevelByte(list + (byte)(entry * 2));
        byte kind = LevelByte(list + (byte)(entry * 2 + 1));
        if ((newFine & 0x18) != (place & 3) << 3) return;
        if (!retry && KeepsOriginalEdge(kind))
        {
            // N16 step 6: left to the original's edge, so it appears at the original's step and place.
            _missed.Add(Missed(index, leftEdge));
            return;
        }
        if (retry) _missed.Remove(Missed(index, leftEdge));
        int s = FindSlotFor((byte)entry);
        if (s == 0)
        {
            if (!retry && FindFreeSlot() == 0) _missed.Add(Missed(index, leftEdge));
            return;
        }
        O[s].Y = (byte)(((place & 0x7C) << 1) + 8 - _level.FineY);
        O[s].X = (byte)x;
        O[s].Wait(leftEdge ? HorizontalSide.Left : HorizontalSide.Right);
        Spawned?.Invoke(s, index);
        SetUp(s, (byte)entry, kind, direction);
        // (the set-up can still drop it: a backward scroll, or a kind that appears only at the furthest column reached,
        // which right after an area change is not up to date yet; then the original's edge tries it)
        if (!O[s].IsEmpty) _missed.Remove(Missed(index, leftEdge));
    }

    /// <summary>
    /// Wide gameplay: the columns (trigger index, plus $1000 for the left edge) whose object has not appeared at the wide
    /// edge: every enemy slot was taken, or the catch-up when spawning started did not place it. Each is tried once
    /// more when the original's edge reaches it (at the original's time and place).
    /// </summary>
    private readonly HashSet<int> _missed = [];

    private static int Missed(int index, bool leftEdge) => index | (leftEdge ? 0x1000 : 0);

    /// <summary>
    /// N16 step 6 (user play 2026-11-22: level 2's moving icicles arrived out of step, the gap near camera 2250 could
    /// not be crossed): harmless objects that can be stood on (moving platforms) keep the original's spawn edge with
    /// wide gameplay, so their movement lines up as in the original. Only what attacks needs the wider band.
    /// </summary>
    private bool KeepsOriginalEdge(byte kind)
    {
        var def = KindOf(kind);
        return def.Toughness == 0 && (def.Rules & KindRules.NotStandable) == 0;
    }

    /// <summary>
    /// The original's spawner would read this column too: from camera X <paramref name="camera"/> the camera can still
    /// move <paramref name="ahead"/> px that way (the 8 px step there is crossed). The camera stops in the part's last page
    /// (<c>PageLimit</c>) on the right and at page 0 on the left. Pages count from the part's start while the edge counters
    /// do not (level 9's last part starts at column 64), so the bound is the camera's, not a column number.
    /// </summary>
    private bool Reachable(int camera, bool leftEdge, int ahead)
    {
        int step = camera & ~7;
        return leftEdge ? step - ahead >= 0 : step + ahead <= _level.PageLimit * 256;
    }

    /// <summary>For tests: a horizontal spawn created an object in this slot from this trigger index (before its set-up).</summary>
    public event Action<int, int>? Spawned;

    /// <summary>
    /// Wide gameplay: spawning has just been switched on (during a level's scroll-in, or at an area change) with the
    /// wide edges already two columns past the original's, so the columns in between would never be read. Their objects
    /// appear now, where the wide edges would have put them: the original's next 8 scroll steps on each side are walked
    /// through on copies of the edge counters, each found object placed at the level position the original's spawn in
    /// that step would give it. Objects of a backward scroll follow the original's rule (only kinds that allow it).
    /// The guess assumes sideways scrolling only; a vertical scroll also moves the counters (level 9 just after its
    /// climb), so every column in between whose object was not placed is left to the original's edge (<see cref="_missed"/>).
    /// </summary>
    public void CatchUpWideEdges()
    {
        if (!WideEdges || (_level.CameraMode & CameraModes.NoSpawning) != 0 || _level.Mode != GameMode.Level) return;
        _missed.Clear();
        int fine = _level.FineX & 7;
        foreach (bool right in new[] { true, false })
        {
            var edges = Edges.Of(World);
            for (int c = 0; c <= WideColumns; c++)
            {
                int index = edges.Column(!right) + (right ? c : -c);
                if (index >= 1 && LevelByte(World.TriggerTable + index) != 0) _missed.Add(Missed(index, !right));
            }
            for (int i = 1; i <= WideColumns * 4; i++)
            {
                edges.Step(right, vertical: false);
                int newFine = (_level.FineX + (right ? 8 * i : -8 * i)) & 0xFF;
                // The original's spawn at step i, then that step's own 8 px shift, seen from the camera now.
                int x = right ? SpawnRight - fine - 8 + 8 * i : SpawnLeft - fine + 8 - 8 * i;
                if (!Reachable(_level.CameraX, !right, 8 * i)) break;
                SpawnBeside(edges.Column(!right), !right, newFine, x, right ? 0x41 : 0x42);
            }
        }
    }

    /// <summary>The current screen, whose trigger table and object list the spawner reads; set by <see cref="PlayerLogic"/>.</summary>
    public Func<ScreenDef>? CurrentScreen { get; set; }

    private byte LevelByte(int address) => (CurrentScreen ?? throw new InvalidOperationException("No screen data.")).Invoke().Read(address);

    /// <summary>The last empty enemy slot, or 0 when none is empty or an object of the same list entry exists.</summary>
    private int FindSlotFor(byte entry)
    {
        int free = 0;
        for (int s = FirstEnemySlot; s < 16; s++)
        {
            if (O[s].IsEmpty) free = s;
            else if (O[s].Entry == entry) return 0;
        }
        return free;
    }

    /// <summary>The last empty enemy slot, or 0.</summary>
    private int FindFreeSlot()
    {
        int free = 0;
        for (int s = FirstEnemySlot; s < 16; s++)
            if (O[s].IsEmpty) free = s;
        return free;
    }

    /// <summary>
    /// Bank 1 entry 3: sets up a new object of <paramref name="kind"/> in slot <paramref name="s"/> (position and flags
    /// already set) for list entry <paramref name="entry"/>. Objects created while the camera scrolls back are dropped
    /// unless their kind allows it (property bit 2); kinds with property bit 3 appear only at the camera's furthest
    /// column and not during a power-up state. <paramref name="direction"/> is the scroll direction byte.
    /// </summary>
    private void SetUp(int s, byte entry, byte kind, int direction)
    {
        O[s].Entry = entry;
        O[s].Kind = kind;
        var def = KindOf(kind);
        byte p = def.Properties;
        if ((p & 4) == 0)
        {
            bool vertical = (_level.CameraMode & CameraModes.Vertical) != 0, second = (_level.CameraMode & CameraModes.SecondEdges) != 0;
            int backwards = vertical ? (second ? 4 : 8) : (second ? 0x41 : 0x42);
            if (direction == backwards) { O[s].Clear(); return; }
        }
        if ((def.Rules & KindRules.SpriteOrder) != 0) World.SecondSpriteSlot = (byte)s;
        if ((p & 8) != 0)
        {
            bool behind = (_level.CameraMode & CameraModes.SecondEdges) == 0 ? World.CameraColumn < World.FurthestColumn : World.FurthestColumn < World.CameraColumn;
            if (behind || (_player.Flags & PlayerFlags.NoSpawns) != 0) { O[s].Clear(); return; }
        }
        Initialise(s, kind);
    }

    /// <summary>Copies a kind's starting values into a slot and clears its work bytes.</summary>
    private void Initialise(int s, byte kind)
    {
        var def = KindOf(kind);
        O[s].Script = (byte)def.StartScript;
        O[s].Attributes = (byte)(def.Properties & 0x93);
        O[s].Frame = def.Picture;
        byte a = def.Animation;
        O[s].AnimTimer = a == 0xFF ? a : (byte)(a & 0x7F);
        O[s].Toughness = def.Toughness;
        O[s].ScriptPos = 0;
        O[s].Speed = 0;
        O[s].Accumulator = 0;
        O[s].WaitTimer = 0;
        O[s].Stun = 0;
        O[s].Hits = 0;
        _probes.Results[s] = 0;
    }

    /// <summary>
    /// An object in path mode emits the next object of its path (the path byte is the new object's kind). Where it
    /// appears comes from the emitter's animation byte: 0 = at the emitter, bit 7 = at a column of the top or bottom edge,
    /// otherwise at a row of the left or right edge.
    /// </summary>
    private void EmitAlongPath(int emitter, byte kind)
    {
        int s = FindFreeSlot();
        if (s == 0) return;
        byte entry = O[emitter].Entry;
        byte where = O[emitter].AnimTimer;
        if (where == 0)
        {
            O[s].X = O[emitter].X;
            O[s].Y = O[emitter].Y;
            O[s].CopyPresence(O[emitter]);
        }
        else if ((where & 0x80) != 0)
        {
            O[s].X = (byte)((where & 0x3F) << 3);
            O[s].Show();
            O[s].Y = (where & 0x40) != 0 ? (byte)0x00 : (byte)0xD0;
        }
        else
        {
            O[s].Y = (byte)((where & 0x3F) << 3);
            bool fromLeft = (where & 0x40) != 0;
            O[s].Wait(fromLeft ? HorizontalSide.Left : HorizontalSide.Right);
            O[s].X = fromLeft ? (byte)0xF0 : (byte)0x10;
            if (WideEdges) O[s].X = fromLeft ? (byte)(0xF0 - WideSide) : (byte)(0x10 + WideSide);   // beyond the wide picture's edge
        }
        // Hypothesis: the original passes its scratch byte $06 as the scroll direction here; it is never $41/$42 at
        // this point of the frame in level 1, so 0 is used.
        SetUp(s, entry, kind, 0);
    }
}

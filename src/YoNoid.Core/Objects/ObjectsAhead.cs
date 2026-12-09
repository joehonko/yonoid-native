using YoNoid.Core.Player;

namespace YoNoid.Core.Objects;

/// <summary>An object of the level list that has not appeared yet: its list entry, kind, starting picture and where it will appear (screen pixels; X from 256 up).</summary>
public readonly record struct ObjectAhead(byte Entry, byte Kind, int Picture, int X, byte Y);

public sealed partial class ObjectSystem
{
    /// <summary>
    /// Picture only (N23, decision 0016): what the spawner will create at the right edge over the next
    /// <paramref name="reach"/> px of scrolling, so a wide picture can show it standing there before the game creates it.
    /// Walks the original's next scroll steps on copies of the edge counters, like <see cref="CatchUpWideEdges"/>, and
    /// changes nothing. With wide gameplay the first 64 px were read already: only what was left to the original's edge
    /// (platforms, full slots) is listed there.
    /// </summary>
    public void ListAhead(List<ObjectAhead> into, int reach)
    {
        into.Clear();
        if ((_level.CameraMode & (CameraModes.NoSpawning | CameraModes.Vertical)) != 0 || CurrentScreen == null) return;
        int fine = _level.FineX & 7, inColumn = World.ColumnStep;
        bool wide = WideEdges;
        var edges = Edges.Of(World);
        int list = World.UseSecondList != 0 ? World.SecondObjectList : World.ObjectList;
        for (int i = 1; i * 8 <= reach && Reachable(_level.CameraX, leftEdge: false, 8 * i); i++)
        {
            edges.Step(right: true, vertical: false);
            int index = edges.Column(leftEdge: false);
            int entry = LevelByte(World.TriggerTable + index);
            if (entry == 0) continue;
            byte place = LevelByte(list + (byte)(entry * 2)), kind = LevelByte(list + (byte)(entry * 2 + 1));
            if (((_level.FineX + 8 * i) & 0x18) != (place & 3) << 3) continue;
            if (wide && i <= WideColumns * 4 && !_missed.Contains(Missed(index, leftEdge: false))) continue;
            bool exists = false;
            for (int s = FirstEnemySlot; s < ObjectTable.Slots; s++) exists |= !O[s].IsEmpty && O[s].Entry == entry;
            if (exists) continue;
            var def = KindOf(kind);
            // Kinds that appear only at the furthest column reached (SetUp), seen from where the camera will be then.
            if ((def.Properties & 8) != 0 && ((_player.Flags & PlayerFlags.NoSpawns) != 0 || World.CameraColumn + (inColumn + i) / 4 < World.FurthestColumn)) continue;
            into.Add(new ObjectAhead((byte)entry, kind, def.Picture, 256 + SpawnRight - fine - 8 + 8 * i, (byte)(((place & 0x7C) << 1) + 8 - _level.FineY)));
        }
    }
}

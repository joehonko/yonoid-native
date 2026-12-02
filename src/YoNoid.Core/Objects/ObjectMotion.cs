using YoNoid.Core.Content;
using YoNoid.Core.Player;

namespace YoNoid.Core.Objects;

/// <summary>
/// Moving objects by a few pixels (bank 1). "Move" is an object moving by itself: a fast object (attribute bit 5)
/// moves twice as far, and the object the player stands on carries him along. "Shift" is the bare position change,
/// also used when the camera scrolls. Objects that leave the screen keep waiting just outside it (flags $41 right,
/// $C1 left, $31 above, $11 below) and come back when they re-enter; harmless or fast ones are removed instead, and
/// waiting ones are removed once they are 64 px away.
/// </summary>
public sealed partial class ObjectSystem
{
    /// <summary>$0007: the distance of the current move. Some moves double it in place, and the original keeps the
    /// doubled value for the next move of the same frame, so it is a field, not a parameter.</summary>
    private byte _step;

    /// <summary>Buttons held this frame ($0067).</summary>
    private Player.Buttons _held;

    private void MoveLeft(int s)
    {
        if (DoubledOrCarry(s))
        {
            if ((_held & (Player.Buttons.Left | Player.Buttons.Right)) == 0) _player.Facing = Player.Direction.Left;
            Carry(0, _step);
        }
        ShiftLeft(s);
    }

    private void MoveRight(int s)
    {
        if (DoubledOrCarry(s))
        {
            if ((_held & (Player.Buttons.Left | Player.Buttons.Right)) == 0) _player.Facing = Player.Direction.Right;
            Carry(1, _step);
        }
        ShiftRight(s);
    }

    private void MoveUp(int s)
    {
        if (DoubledOrCarry(s) && !_player.IsInAir && _level.ScrollsThisFrame == 0) Carry(2, _step);
        ShiftUp(s);
    }

    private void MoveDown(int s)
    {
        if (DoubledOrCarry(s) && !_player.IsInAir && _level.ScrollsThisFrame == 0) Carry(3, _step);
        ShiftDown(s);
    }

    /// <summary>
    /// The common start of the four moves: a fast object doubles the step (and is never ridden); otherwise true when
    /// the player stands on this object. A doubled step of 0 falls through to the riding test, as in the original.
    /// </summary>
    private bool DoubledOrCarry(int s)
    {
        if ((O[s].Attributes & 0x20) != 0)
        {
            _step <<= 1;
            if (_step != 0) return false;
        }
        return s == _player.RiddenSlot;
    }

    private void Carry(int direction, int amount)
    {
        if (CarryPlayer == null) throw new InvalidOperationException("No player to carry.");
        CarryPlayer(direction, amount);
    }

    // The shifts test the original's flags under a mask (ShiftLeft/Right: $C3, ShiftUp: $31, ShiftDown: $33); each test
    // is written with the presence parts it covers. "Absent" means every part under the mask is clear.

    /// <summary>
    /// Objects waiting beside (or above or below) the screen are removed once they are this far past its edge (64 px; the
    /// original's screen byte limits $40 and $C0). One of the edges a real widescreen would move (decision 0003).
    /// </summary>
    public const int WaitingRange = 0x40;

    /// <summary>
    /// Wide gameplay (decision 0010): objects beside the screen are removed 96 px out, the limit of the nametable ring
    /// their ground probes read (<see cref="Core.World.ColumnStreamer"/>: 96 px left to 352 px right of the camera).
    /// </summary>
    public const int WideWaitingRange = 0x60;

    /// <summary>The removal distance beside the screen under the run's rules.</summary>
    private int SideRange => WideEdges ? WideWaitingRange : WaitingRange;

    private void ShiftLeft(int s)
    {
        var o = O[s];
        if (!o.InUse && !o.Drawn && o.Horizontal == HorizontalSide.None) return;
        if (o.WaitsLeft)
        {
            if ((o.Attributes & 0x20) != 0) { Remove(s); return; }
            o.X = (byte)(o.X - _step);
            if (o.X < 0x100 - SideRange && _level.Mode != GameMode.NewGame) Remove(s);
            return;
        }
        if (o.WaitsRight)
        {
            int x = o.X - _step;
            o.X = (byte)x;
            if (x < 0) ReappearFromSide(s);
            return;
        }
        int nx = o.X - _step;
        byte v = (byte)nx;
        if (s == 0 && v < 0x0C)
        {
            // The player pushed against the left edge (only when the whole scene shifts, other levels).
            if (_player.Facing == Player.Direction.Left) _player.Speed = 0;
            CrushedByScroll();
            v = 0x0C;
        }
        o.X = v;
        if (nx >= 0) return;
        if ((o.Attributes & 0x20) != 0) { Remove(s); return; }
        Leave(s, HorizontalSide.Left);
        if ((KindOf(o.Kind).Rules & KindRules.ClearsWorldBit4) != 0) World.WorldFlags &= 0xEF;
    }

    private void ShiftRight(int s)
    {
        var o = O[s];
        if (!o.InUse && !o.Drawn && o.Horizontal == HorizontalSide.None) return;
        if (o.WaitsLeft)
        {
            int x = o.X + _step;
            o.X = (byte)x;
            if (x > 0xFF) ReappearFromSide(s);
            return;
        }
        if (o.WaitsRight)
        {
            if ((o.Attributes & 0x20) != 0) { Remove(s); return; }
            o.X = (byte)(o.X + _step);
            if (o.X >= SideRange && _level.Mode != GameMode.NewGame) Remove(s);
            return;
        }
        int nx = o.X + _step;
        o.X = (byte)nx;
        if (nx <= 0xFF) return;
        if ((o.Attributes & 0x20) != 0) { Remove(s); return; }
        Leave(s, HorizontalSide.Right);
    }

    private void ShiftUp(int s)
    {
        var o = O[s];
        if (!o.InUse && o.Vertical == VerticalSide.None) return;
        if (o.InUse && o.Vertical == VerticalSide.None)
        {
            int y = o.Y - _step;
            o.Y = (byte)y;
            if (y < 0) Leave(s, VerticalSide.Above);
            return;
        }
        if (o.InUse && o.Vertical == VerticalSide.Above)
        {
            if ((o.Attributes & 0x20) != 0) { Remove(s); return; }
            o.Y = (byte)(o.Y - _step);
            if (o.Y < 0x100 - WaitingRange) Remove(s);
            return;
        }
        int ny = o.Y - _step;
        o.Y = (byte)ny;
        if (ny < 0) ReappearFromAboveOrBelow(s);
    }

    private void ShiftDown(int s)
    {
        var o = O[s];
        if (!o.InUse && !o.Drawn && o.Vertical == VerticalSide.None) return;
        if (o.InUse && !o.Drawn && o.Vertical == VerticalSide.Above)
        {
            int y = o.Y + _step;
            o.Y = (byte)y;
            if (y > 0xFF) ReappearFromAboveOrBelow(s);
            return;
        }
        if (o.InUse && !o.Drawn && o.Vertical == VerticalSide.Below)
        {
            if ((o.Attributes & 0x20) != 0) { Remove(s); return; }
            o.Y = (byte)(o.Y + _step);
            if (o.Y >= WaitingRange) Remove(s);
            return;
        }
        int ny = o.Y + _step;
        o.Y = (byte)ny;
        if (ny > 0xFF) Leave(s, VerticalSide.Below);
    }

    /// <summary>
    /// An object leaves the screen sideways: it is no longer drawn and waits on that side (the original ORs the side
    /// bits into the flags); slots below 4 are emptied instead.
    /// </summary>
    private void Leave(int s, HorizontalSide side)
    {
        var o = O[s];
        if (s < 4) o.Clear();
        else
        {
            o.Drawn = false;
            o.Horizontal |= side;
        }
        if (o.IsEmpty) World.LowSlotGone = 0;
    }

    /// <summary>An object leaves the screen at the top or bottom: no longer drawn, waits on that side (any slot).</summary>
    private void Leave(int s, VerticalSide side)
    {
        var o = O[s];
        o.Drawn = false;
        o.Vertical |= side;
        if (o.IsEmpty) World.LowSlotGone = 0;
    }

    /// <summary>
    /// A waiting object comes back from beside the screen: only its vertical side is kept (the rest cleared); it is in
    /// use, and drawn again unless it still waits above or below.
    /// </summary>
    private void ReappearFromSide(int s)
    {
        var o = O[s];
        var vertical = o.Vertical;
        o.Clear();
        o.Vertical = vertical;
        o.InUse = true;
        o.Drawn = vertical == VerticalSide.None;
    }

    /// <summary>A waiting object comes back from above or below: only its horizontal side is kept (see <see cref="ReappearFromSide"/>).</summary>
    private void ReappearFromAboveOrBelow(int s)
    {
        var o = O[s];
        var horizontal = o.Horizontal;
        o.Clear();
        o.Horizontal = horizontal;
        o.InUse = true;
        o.Drawn = horizontal == HorizontalSide.None;
    }

    /// <summary>Removes an object (slot 3 is never removed here). A path object frees its path.</summary>
    private void Remove(int s)
    {
        if (s == 3) return;
        O[s].Clear();
        if (O[s].Script != 0xFF) return;
        if (O[s].JumpOrWait == 0) World.PathA = World.PathA.Freed();
        else World.PathB = World.PathB.Freed();
    }

    /// <summary>
    /// The player was pushed into a wall by the scene shifting: the tile ahead of him is solid, so he is crushed
    /// (game mode 6; mode 0 in levels with camera mode bit 6).
    /// </summary>
    private void CrushedByScroll()
    {
        byte tile = _probes.Results[0];
        if (tile < _level.SolidFromInAir || tile >= _level.SolidBefore) return;
        if ((_level.CameraMode & CameraModes.Demo) != 0)
        {
            _level.Mode = GameMode.Title;
            _level.SubMode = 0;
            return;
        }
        _level.Mode = GameMode.KnockedDown;
        _level.SubMode = 0;
        _player.Jumping = 0;
        Sound(7);
    }

    /// <summary>
    /// Bank 1 entry 0, called by the scroll code after every scroll step: shifts every object the opposite way so it
    /// stays put in the level. <paramref name="direction"/> is the scroll code's direction byte ($41 right, $42 left,
    /// 4 down, 8 up), <paramref name="amount"/> the pixels scrolled. Slots from 4 are shifted (from 2 with the magic
    /// power $20 selected, which drags the yo-yo along; from 0 in levels with camera mode bits 1-2).
    /// The objects' origin moves with the camera first, keeping every screen byte; the original's shift then moves the
    /// bytes of the shifted objects back, so they keep their level position, while the others keep their screen position.
    /// </summary>
    public void ShiftForScroll(int direction, int amount)
    {
        _step = (byte)amount;
        int start = World.Magic == Powers.Tremor ? 2 : 4;
        if ((World.WorldFlags & 0x40) != 0)
        {
            O.MoveOrigin(_step, 0);
            ShiftAllLeft(0);
            return;
        }
        if ((direction & 1) != 0)
        {
            O.MoveOrigin(_step, 0);
            ShiftAllLeft((_level.CameraMode & (CameraModes.Bit1 | CameraModes.Bit2)) != 0 ? 0 : start);
            return;
        }
        if ((direction & 2) != 0)
        {
            O.MoveOrigin(-_step, 0);
            for (int s = (_level.CameraMode & (CameraModes.Bit1 | CameraModes.Bit2)) != 0 ? 0 : start; s < 16; s++)
                if (!PinnedHorizontally(s)) ShiftRight(s);
            return;
        }
        start = (_level.CameraMode & (CameraModes.Bit1 | CameraModes.Bit2)) != 0 ? 0 : 4;
        if ((direction & 4) != 0)
        {
            O.MoveOrigin(0, _step);
            for (int s = start; s < 16; s++)
                if (!(s >= FirstEnemySlot && (O[s].Attributes & 0x20) != 0)) ShiftUp(s);
            return;
        }
        if ((World.WorldFlags & 0x08) != 0)
        {
            start = 0;
            _step = 1;
        }
        O.MoveOrigin(0, -_step);
        for (int s = start; s < 16; s++)
            if (!(s >= FirstEnemySlot && (O[s].Attributes & 0x20) != 0)) ShiftDown(s);
    }

    private void ShiftAllLeft(int start)
    {
        for (int s = start; s < 16; s++)
            if (!PinnedHorizontally(s)) ShiftLeft(s);
    }

    /// <summary>Objects that stay put on screen while it scrolls sideways: pinned scripts ($72-$74) and kinds ($79, $7A).</summary>
    private bool PinnedHorizontally(int s) =>
        s >= FirstEnemySlot && ((ScriptRulesOf(O[s].Script) & ScriptRules.Pinned) != 0 || (KindOf(O[s].Kind).Rules & KindRules.Pinned) != 0);
}

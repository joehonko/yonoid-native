using YoNoid.Core.Ppu;

namespace YoNoid.Core.Player;

/// <summary>
/// The original's collision probe queue (rom-notes.md, "Collision reads the nametable" and "Milestone 4"). During a
/// frame's logic the game turns screen positions into nametable addresses and queues them in 16 slots; in the next
/// frame's vblank, after that frame's screen updates, it reads each queued tile back. Game logic therefore always sees
/// the tiles probed one frame earlier, and a slot keeps its old result while nothing is queued in it.
/// </summary>
public sealed class ProbeQueue
{
    public const int Slots = 16;

    private readonly int[] _address = new int[Slots];   // PPU address, 0 = empty

    /// <summary>The tiles read back, by slot. Logic may also overwrite them (the original clears some at a jump).</summary>
    public byte[] Results { get; } = new byte[Slots];

    /// <summary>Number of entries queued this frame (the original counts them; nothing reads the count in level 1).</summary>
    public int Count { get; private set; }

    /// <summary>Empties every slot (the original does this once per frame, before the player's logic).</summary>
    public void Clear() => Array.Clear(_address);

    /// <summary>Removes a queued probe (the original clears its address byte).</summary>
    public void Cancel(int slot) => _address[slot] = 0;

    /// <summary>The address currently queued in a slot (0 when empty). For tests.</summary>
    public int AddressAt(int slot) => _address[slot];

    /// <summary>
    /// Queues the tile under a screen position. <paramref name="screenY"/> is the probe's Y before the original's
    /// own +1. <paramref name="ppuCtrl"/> supplies the nametable bit of the horizontal scroll.
    /// </summary>
    public void Queue(int slot, int screenX, int screenY, int scrollX, int scrollY, int ppuCtrl, int objectFlags = 0)
    {
        if (slot >= Slots) return;
        if ((objectFlags & 0x10) != 0)
        {
            Results[slot] = 0;                 // an object flagged "no probes" (e.g. off screen) reads nothing
            return;
        }
        int ctrl = (objectFlags & 0x40) != 0 ? ppuCtrl + 1 : ppuCtrl;   // flag bit 6 probes the other nametable
        _address[slot] = AddressOf(screenX, screenY, scrollX, scrollY, ctrl);
        Count++;
    }

    /// <summary>
    /// The nametable address for a screen position: X plus the fine scroll, carrying into the nametable bit; Y plus one
    /// plus the vertical scroll, wrapping at 240 (the original's position-to-address helper).
    /// </summary>
    public static int AddressOf(int screenX, int screenY, int scrollX, int scrollY, int ppuCtrl)
    {
        int x = (screenX & 0xFF) + (scrollX & 0xFF);
        int nametable = ((ppuCtrl & 1) + (x >> 8)) & 1;
        int col = (x & 0xFF) >> 3;
        int y = ((screenY + 1) & 0xFF) + (scrollY & 0xFF);
        if (y >= 240) y = (y - 240) & 0xFF;   // the original subtracts 240 when the 8-bit sum carries or passes 239
        return 0x2000 + nametable * 0x400 + (y >> 3) * 32 + col;
    }

    /// <summary>Reads every queued tile from the nametables (the original does this in vblank, then clears the count).</summary>
    public void ReadBack(NesPpu ppu)
    {
        for (int slot = 0; slot < Slots; slot++)
            if (_address[slot] != 0)
                Results[slot] = ppu.Nametables[(_address[slot] - 0x2000) & 0x7FF];
        Count = 0;
    }
}

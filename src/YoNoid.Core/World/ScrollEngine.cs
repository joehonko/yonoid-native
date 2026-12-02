using YoNoid.Core.Player;
using YoNoid.Core.Video;

namespace YoNoid.Core.World;

/// <summary>
/// The fixed bank's scroll code, as far as video memory is concerned: every time a scroll step crosses an 8 px
/// boundary, the next level column (horizontal) or row (vertical) is built as one queued job from the screen's map,
/// and its attribute (colour) row is prepared and queued on the next frame without a new column. The map pointer
/// ($0084) moves by one map column (7 blocks) or row (8 blocks) every 32 px. Attribute bytes are merged in a shadow
/// copy ($0430-$04AF) so a block's colours are complete once both of its halves have arrived. Notes: rom-notes.md,
/// "Milestone 5 research".
/// </summary>
public sealed class ScrollEngine(LevelState level, VideoQueue queue, Func<int, byte> levelBank)
{
    // Scratch bytes of the original routines, kept with their roles.
    private byte _code;          // $0006: direction ($41 right, $42 left, 4 down, 8 up)
    private byte _fineX, _fineY; // $0008 / $0009: the scroll after the step
    private byte _lo, _hi;       // $0002 / $0003: video address of the new column / row
    private int _map;            // $0000/$0001: map address of the strip
    private byte _tileOffset;    // $000A: tile column (horizontal) or row x 4 (vertical) inside each block
    private byte _left;          // $000B: tiles still to write
    private byte _attrAt;        // $000D: next data slot of the attribute job
    private byte _shadowRow;     // $0012: shadow index of the vertical strip

    private bool Horizontal => (_code & 0x40) != 0;

    /// <summary>The level bank's byte at a CPU address (maps and block tables).</summary>
    private byte Map(int address) => levelBank(address & 0xFFFF);

    /// <summary>
    /// A scroll step crossed an 8 px boundary: build the new strip's job. <paramref name="code"/> is the direction,
    /// <paramref name="fineX"/> / <paramref name="fineY"/> the scroll after the step, <paramref name="oldY"/> the
    /// vertical scroll before it. The caller moved the spawning edges already and runs the spawner afterwards.
    /// </summary>
    public void BuildStrip(int code, byte fineX, byte fineY, byte oldY)
    {
        _code = (byte)code;
        _fineX = fineX;
        _fineY = fineY;
        StripAddress();
        MovePointer();
        QueueStrip();
        if (_code == 4 && oldY < 0xE0 && ((oldY ^ _fineY) & 0x10) == 0) level.PendingAttributes = 0;
    }

    /// <summary>Video address of the strip: the column 352 px ahead (96 px behind) of the screen, or the row 232 px below (at) its top.</summary>
    private void StripAddress()
    {
        int row = _fineY;
        if ((_code & 4) != 0)
        {
            row += 0xE8;
            if (row > 0xFF || row >= 0xF0) row += 0x10;
            row &= 0xFF;
        }
        int other = 0, x;
        if (!Horizontal) x = _fineX;
        else if ((_code & 1) != 0)
        {
            x = _fineX + 0x60;
            if (x > 0xFF) other = 1;
        }
        else
        {
            x = _fineX - 0x60;
            if (x < 0) other = 1;
        }
        x &= 0xFF;
        int high = row >> 6;
        _lo = (byte)((x >> 3) | ((row << 2) & 0xE0));
        bool second = ((_code ^ level.Nametable ^ other) & 1) != 0;
        _hi = (byte)((second ? 0x24 : 0x20) | high);
    }

    /// <summary>The map pointer moves on at a 32 px boundary; the strip's own map address is an offset from it.</summary>
    private void MovePointer()
    {
        int sub = _lo & 3;
        if ((_code & 1) != 0)
        {
            if (sub == 0) level.MapPointer += 7;
            _map = level.MapPointer + 0x4D;
        }
        else if ((_code & 2) != 0)
        {
            if (sub == 3) level.MapPointer -= 7;
            _map = level.MapPointer - 0x15;
        }
        else if ((_code & 4) != 0)
        {
            int r = _fineY & 0x1F;
            if (r < 8) level.MapPointer += 8;
            _map = level.MapPointer + (r < 8 ? 0x38 : 0x40);
        }
        else
        {
            int r = _fineY & 0x1F;
            if (r >= 0x18 || _fineY >= 0xE8) level.MapPointer -= 8;
            _map = level.MapPointer;
        }
        level.MapPointer &= 0xFFFF;
        _map &= 0xFFFF;
    }

    private void QueueStrip()
    {
        byte count;
        if (Horizontal)
        {
            _tileOffset = (byte)(_lo & 3);
            queue.Add((byte)(0x80 | _hi));
            count = 0x1A;
        }
        else
        {
            _tileOffset = (byte)((_lo & 0x60) >> 3);
            queue.Add(_hi);
            count = 0x20;
        }
        queue.Add(_lo);
        queue.Add(count);
        _left = count;
        PrepareAttributes();
        for (int block = 0; _left != 0; block++) Block(block);
    }

    /// <summary>
    /// The attribute job for the strip ($0580): horizontal = 7 one-byte writes down the attribute column; vertical =
    /// one 8-byte write along the attribute row. The data bytes are filled in block by block.
    /// </summary>
    private void PrepareAttributes()
    {
        var job = level.AttributeJob;
        int x = level.PendingAttributes;
        byte hi = (byte)(_hi | 0x23);
        job[x++] = hi;
        int a = (_lo >> 2) | ((_hi & 3) << 6);
        byte lo = (byte)(0xC0 | ((a >> 2) & 0x38) | (a & 7));
        job[x++] = lo;
        if (Horizontal)
        {
            job[x++] = 1;
            _attrAt = (byte)x;
            for (int i = 0; i < 6; i++)
            {
                x++;
                job[x++] = hi;
                lo += 8;
                job[x++] = lo;
                job[x++] = 1;
            }
        }
        else
        {
            job[x++] = 8;
            _attrAt = (byte)x;
            x += 7;
        }
        x++;
        job[x] = 0;
        level.PendingAttributes = (byte)x;
    }

    /// <summary>Masks for merging a block's colour bits into the shadow: (keep in the shadow, take from the block), by quadrant layout.</summary>
    private static readonly (byte Keep, byte Take)[] Merge =
        [(0xF0, 0x0F), (0x0F, 0xF0), (0xCF, 0x30), (0x3F, 0xC0), (0xFC, 0x03), (0xF3, 0x0C), (0xCC, 0x33), (0x33, 0xCC)];

    private void Block(int block)
    {
        byte number = Map(_map + block);
        int graphics = level.BlockGraphics + number * 16;
        byte colours = Map(level.BlockColours + number);

        var job = level.AttributeJob;
        byte at = _attrAt;
        int shadow = job[at - 2] & 0x7F;
        if (job[at - 3] < 0x24) shadow &= 0x3F;
        int layout;
        bool direct = false;
        if (!Horizontal)
        {
            if (_left == 0x20) _shadowRow = (byte)shadow;
            else shadow = ++_shadowRow;
            layout = (_lo & 0x40) != 0 ? 1 : 0;
        }
        else if (_left == 0x1E)
        {
            int part = _lo & 0x60;
            if (part == 0) layout = (_lo & 2) != 0 ? 7 : 6;
            else if (part == 0x60)
            {
                direct = true;
                layout = 0;
            }
            else layout = (_lo & 2) != 0 ? 3 : 2;
        }
        else if (_left >= 3) layout = (_lo & 2) != 0 ? 7 : 6;
        else layout = (_lo & 2) != 0 ? 5 : 4;

        byte merged = direct
            ? level.AttributeShadow[shadow]
            : (byte)((level.AttributeShadow[shadow] & Merge[layout].Keep) | (colours & Merge[layout].Take));
        level.AttributeShadow[shadow] = merged;
        job[at] = merged;
        at++;
        if (Horizontal) at += 3;
        _attrAt = at;

        int y = _tileOffset;
        if (!Horizontal)
        {
            for (int i = 0; i < 4; i++) queue.Add(Map(graphics + y + i));
            _left -= 4;
            return;
        }
        int rows = _left >= 4 ? 4 : _left;
        for (int i = 0; i < rows; i++) queue.Add(Map(graphics + y + i * 4));
        _left -= (byte)rows;
    }

    /// <summary>The attribute job of the last strip goes into the queue (on a frame without a new strip).</summary>
    public void FlushAttributes()
    {
        int n = level.PendingAttributes;
        if (n == 0) return;
        for (int i = 0; i < n; i++) queue.Add(level.AttributeJob[i]);
        level.PendingAttributes = 0;
        level.AttributeJob[0] = 0;
    }
}

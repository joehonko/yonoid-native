using YoNoid.Core.Ppu;

namespace YoNoid.Core.Video;

/// <summary>
/// The original's video update queue ($0500, length in $006C): built during the game logic, copied to video memory
/// in the next vblank, then emptied. Entries: address high byte (bit 7 = write down a column, +32 per byte; $7F alone
/// = re-point the PPU at the palette, a 1-byte entry), address low byte, count, then the bytes. Some jobs wait
/// while the queue holds $1D bytes or more.
/// </summary>
public sealed class VideoQueue
{
    // The original's buffer at $0500: entries written from the length $006C on, each followed by a 0 that ends the
    // copy in the vblank unless another entry is written over it.
    private readonly byte[] _buffer = new byte[0x100];
    private int _length;

    /// <summary>The 64 bytes at $0580-$05BF, which the queue overruns when it grows past $80 bytes: the scroll code keeps its attribute job there.</summary>
    public byte[]? Overflow { get; set; }

    private byte At(int i) => Overflow != null && i >= 0x80 && i < 0xC0 ? Overflow[i - 0x80] : _buffer[i];

    private void Put(int i, byte v)
    {
        if (Overflow != null && i >= 0x80 && i < 0xC0) Overflow[i - 0x80] = v;
        else _buffer[i] = v;
    }

    /// <summary>Bytes in the queue ($006C).</summary>
    public int Length => _length;

    /// <summary>The counted entries in the original's format.</summary>
    public IReadOnlyList<byte> Bytes => Enumerable.Range(0, _length).Select(At).ToList();

    public void Add(byte value)
    {
        Put(_length++, value);
        Put(_length, 0);
    }

    public void ReplaceLast(byte value) => Put(_length - 1, value);

    /// <summary>A byte of the buffer at its position ($0500 + index), counted or not (some routines read or patch earlier entries).</summary>
    public byte this[int index]
    {
        get => At(index);
        set => Put(index, value);
    }

    /// <summary>
    /// Writes bytes at a fixed position without counting them in <see cref="Length"/> (a routine of the original
    /// does this). They are sent only while no later entry is written over them.
    /// </summary>
    public void WriteAt(int position, ReadOnlySpan<byte> bytes)
    {
        for (int i = 0; i < bytes.Length; i++) Put(position + i, bytes[i]);
    }

    public void Clear()
    {
        _length = 0;
        Put(0, 0);
    }

    /// <summary>The vblank copy: writes every entry up to the first 0 to video memory, then empties the queue.</summary>
    public void Apply(NesPpu ppu)
    {
        int i = 0;
        while (i < _buffer.Length)
        {
            byte hi = At(i++);
            if (hi == 0) break;
            int step = (hi & 0x80) != 0 ? 32 : 1;
            if ((hi & 0x7F) == 0x7F) continue;   // palette re-point: no write
            int address = (hi & 0x7F) << 8 | At(i++);
            int count = At(i++);
            do
            {
                ppu.Write(address, At(i++));
                address += step;
            } while (--count != 0);
        }
        Clear();
    }
}

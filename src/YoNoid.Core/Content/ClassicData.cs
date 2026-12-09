namespace YoNoid.Core.Content;

/// <summary>
/// The original's graphics data that the exact (piece by piece) sprites and the classic picture read as it is (decision
/// 0007, item 8; N20 made the rest readable content): the sprite layouts in its program bank 0, and all tiles. The
/// generated pack keeps them in <c>classic/</c>; the converter writes them from the user's ROM.
/// </summary>
public sealed class ClassicData(byte[] spriteLayouts, byte[] chr)
{
    /// <summary>The sprite layouts with their pointer tables, read by the original's addresses.</summary>
    public ClassicBank SpriteLayouts { get; } = new(spriteLayouts);

    /// <summary>The 8 KB pattern tables for the classic picture (all CHR banks).</summary>
    public byte[] Chr { get; } = chr;
}

/// <summary>A 16 KB program bank as the original's CPU sees it at $8000-$BFFF.</summary>
public sealed class ClassicBank
{
    public const int Size = 0x4000;

    public byte[] Bytes { get; }

    public ClassicBank(byte[] bytes)
    {
        if (bytes.Length != Size) throw new ArgumentException($"A program bank is {Size} bytes, not {bytes.Length}.", nameof(bytes));
        Bytes = bytes;
    }

    public byte this[int cpuAddress] => cpuAddress is >= 0x8000 and < 0xC000
        ? Bytes[cpuAddress - 0x8000]
        : throw new ArgumentOutOfRangeException(nameof(cpuAddress), $"${cpuAddress:X4} is outside the bank");

    public int ReadWord(int cpuAddress) => this[cpuAddress] | this[cpuAddress + 1] << 8;
}

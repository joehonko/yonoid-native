namespace YoNoid.RomTools;

/// <summary>
/// The CPU's view of program ROM with one 16 KB bank mapped at $8000-$BFFF and the last bank fixed at $C000-$FFFF
/// (the reference board's MMC1 setup). Lets ported routines follow the original's pointers into its data tables,
/// read from the user's ROM at runtime.
/// </summary>
public sealed class PrgView(NesRom rom, int switchableBank)
{
    private const int FixedBank = 7;

    public byte this[int cpuAddress] => Read(cpuAddress);

    public byte Read(int cpuAddress)
    {
        cpuAddress &= 0xFFFF;
        if (cpuAddress < 0x8000) throw new ArgumentOutOfRangeException(nameof(cpuAddress), $"${cpuAddress:X4} is not program ROM");
        int bank = cpuAddress >= 0xC000 ? FixedBank : switchableBank;
        return rom.File.Span[Mmc1Banks.PrgFileOffset(bank, cpuAddress & 0x3FFF)];
    }

    /// <summary>A little-endian 16-bit pointer.</summary>
    public int ReadWord(int cpuAddress) => Read(cpuAddress) | (Read(cpuAddress + 1) << 8);
}

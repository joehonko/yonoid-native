namespace YoNoid.RomTools;

/// <summary>
/// Address arithmetic for the reference board (MMC1, 16 KB PRG banks, 4 KB CHR banks). This is not an emulator:
/// it only converts "bank n, offset o" into a position in the .nes file and back. File offsets include the
/// 16-byte header, matching the numbers in docs/rom-notes.md.
/// </summary>
public static class Mmc1Banks
{
    public const int PrgBankSize = 16 * 1024;
    public const int ChrBankSize = 4 * 1024;

    public static int PrgFileOffset(int bank, int offsetInBank = 0) =>
        NesRom.HeaderSize + bank * PrgBankSize + offsetInBank;

    /// <summary>File offset of a 4 KB CHR bank, given the size of the PRG area (PRG comes first in the file).</summary>
    public static int ChrFileOffset(int prgSize, int bank4K, int offsetInBank = 0) =>
        NesRom.HeaderSize + prgSize + bank4K * ChrBankSize + offsetInBank;

    public static int PrgBankOfFileOffset(int fileOffset) => (fileOffset - NesRom.HeaderSize) / PrgBankSize;
}

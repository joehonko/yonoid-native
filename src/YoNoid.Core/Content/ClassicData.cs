namespace YoNoid.Core.Content;

/// <summary>
/// The original's data that is not readable content yet (decision 0007, item 8): its 8 program banks and its graphics,
/// as the generated pack keeps them (<c>classic/</c>). The parts of the logic still ported routine by routine read
/// through it the way the original's CPU does, with one 16 KB bank mapped at $8000 and the last bank fixed at $C000:
/// music and sound, screen jobs, text, palettes table, scenes, contest, sprite layouts, the classic picture's CHR.
/// It never comes from the ROM file at run time; the converter writes it from the user's ROM.
/// </summary>
public sealed class ClassicData
{
    public const int BankSize = 0x4000, BankCount = 8, FixedBank = 7;
    /// <summary>PRG bank 6 holds the screen-update jobs, their data, the palettes, the screen layouts and the sound.</summary>
    public const int ScreenBank = 6;

    private readonly byte[][] _banks;
    private readonly ClassicBank?[] _views = new ClassicBank?[BankCount];

    /// <summary>The 8 KB pattern tables for the classic picture (all CHR banks).</summary>
    public byte[] Chr { get; }

    public ClassicData(byte[][] programBanks, byte[] chr)
    {
        if (programBanks.Length != BankCount || programBanks.Any(b => b.Length != BankSize))
            throw new ArgumentException($"Expected {BankCount} program banks of {BankSize} bytes.", nameof(programBanks));
        _banks = programBanks;
        Chr = chr;
    }

    public byte[] ProgramBank(int bank) => _banks[bank];

    /// <summary>A byte as the CPU sees it with <paramref name="bank"/> mapped at $8000.</summary>
    public byte InBank(int bank, int cpuAddress)
    {
        cpuAddress &= 0xFFFF;
        if (cpuAddress < 0x8000) throw new ArgumentOutOfRangeException(nameof(cpuAddress), $"${cpuAddress:X4} is not program data");
        return _banks[cpuAddress >= 0xC000 ? FixedBank : bank][cpuAddress & 0x3FFF];
    }

    /// <summary>A little-endian word with any bank mapped at $8000.</summary>
    public int InBankWord(int bank, int cpuAddress) => InBank(bank, cpuAddress) | InBank(bank, cpuAddress + 1) << 8;

    /// <summary>A byte of the fixed bank ($C000-$FFFF).</summary>
    public byte Fixed(int cpuAddress) => cpuAddress >= 0xC000 ? InBank(FixedBank, cpuAddress) : throw new ArgumentOutOfRangeException(nameof(cpuAddress));

    /// <summary>A byte with bank 6 mapped (screen jobs, palettes, sound).</summary>
    public byte Screen(int cpuAddress) => InBank(ScreenBank, cpuAddress);
    public int ScreenWord(int cpuAddress) => InBankWord(ScreenBank, cpuAddress);

    /// <summary>A byte with bank 1 mapped (the object code's bank).</summary>
    public byte this[int cpuAddress] => InBank(1, cpuAddress);
    public int Word(int cpuAddress) => InBankWord(1, cpuAddress);

    /// <summary>The CPU's view with one bank mapped (the sprite list builder reads bank 0's layouts).</summary>
    public ClassicBank Bank(int bank) => _views[bank] ??= new ClassicBank(this, bank);
}

/// <summary>The CPU's view of the program data with one bank mapped at $8000.</summary>
public sealed class ClassicBank(ClassicData data, int bank)
{
    public byte this[int cpuAddress] => data.InBank(bank, cpuAddress);
    public byte Read(int cpuAddress) => data.InBank(bank, cpuAddress);
    public int ReadWord(int cpuAddress) => data.InBankWord(bank, cpuAddress);
}

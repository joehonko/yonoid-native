using YoNoid.RomTools;

namespace YoNoid.RomTools.Tests;

public class NesRomTests
{
    // Builds a synthetic file: header + zeroed PRG/CHR. Contains no real game data.
    private static byte[] MakeFile(byte prgUnits, byte chrUnits, byte flags6, byte flags7,
        byte byte8 = 0, byte byte9 = 0, bool trainer = false)
    {
        int prg = prgUnits * NesRom.PrgUnit, chr = chrUnits * NesRom.ChrUnit;
        var file = new byte[16 + (trainer ? 512 : 0) + prg + chr];
        file[0] = (byte)'N'; file[1] = (byte)'E'; file[2] = (byte)'S'; file[3] = 0x1A;
        file[4] = prgUnits; file[5] = chrUnits; file[6] = flags6; file[7] = flags7;
        file[8] = byte8; file[9] = byte9;
        return file;
    }

    [Fact]
    public void Crc32_matches_the_standard_check_value()
    {
        // "123456789" is the canonical CRC-32 test vector.
        Assert.Equal(0xCBF43926u, Crc32.Compute("123456789"u8));
    }

    [Fact]
    public void Parses_nes2_header_with_mapper_1()
    {
        var rom = NesRom.Parse(MakeFile(8, 16, flags6: 0x10, flags7: 0x08));
        Assert.True(rom.IsNes2);
        Assert.Equal(1, rom.Mapper);
        Assert.Equal(0, rom.Submapper);
        Assert.Equal(128 * 1024, rom.PrgSize);
        Assert.Equal(128 * 1024, rom.ChrSize);
        Assert.Equal(NametableMirroring.Horizontal, rom.HeaderMirroring);
        Assert.False(rom.HasBattery);
        Assert.False(rom.HasTrainer);
    }

    [Fact]
    public void Chr_starts_right_after_prg()
    {
        var rom = NesRom.Parse(MakeFile(8, 16, 0x10, 0x08));
        Assert.Equal(0x20010, rom.ChrFileOffset);
        Assert.Equal(rom.PrgSize, rom.Prg.Length);
        Assert.Equal(rom.ChrSize, rom.Chr.Length);
    }

    [Fact]
    public void Plain_ines_header_and_trainer_are_handled()
    {
        var file = MakeFile(2, 1, flags6: 0x05, flags7: 0x00, trainer: true); // vertical, trainer
        var rom = NesRom.Parse(file);
        Assert.False(rom.IsNes2);
        Assert.True(rom.HasTrainer);
        Assert.Equal(NametableMirroring.Vertical, rom.HeaderMirroring);
        Assert.Equal(16 + 512, rom.PrgFileOffset);
    }

    [Fact]
    public void Nes2_extended_mapper_and_submapper_bits()
    {
        var rom = NesRom.Parse(MakeFile(1, 0, flags6: 0x20, flags7: 0x58, byte8: 0x31));
        Assert.Equal(0x152, rom.Mapper); // mapper bits 11-8 = 1, 7-4 = 5, 3-0 = 2
        Assert.Equal(3, rom.Submapper);
    }

    [Fact]
    public void Rejects_bad_signature_and_truncated_files()
    {
        var bad = MakeFile(1, 1, 0, 0);
        bad[0] = (byte)'X';
        Assert.Throws<RomFormatException>(() => NesRom.Parse(bad));

        var truncated = MakeFile(2, 1, 0, 0);
        Assert.Throws<RomFormatException>(() => NesRom.Parse(truncated[..^1]));
    }

    [Fact]
    public void Synthetic_file_is_not_the_reference_version()
    {
        Assert.False(NesRom.Parse(MakeFile(1, 1, 0, 0)).IsReferenceVersion);
    }
}

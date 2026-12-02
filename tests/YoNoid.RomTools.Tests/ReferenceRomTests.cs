using YoNoid.RomTools;

namespace YoNoid.RomTools.Tests;

/// <summary>Tests that need the user's own ROM. They are reported as skipped when it is not present.</summary>
[Trait("Category", "Rom")]
public class ReferenceRomTests
{
    [SkippableFact]
    public void Local_rom_is_the_reference_version()
    {
        string path = RomFixture.RequireRomPath();

        var rom = NesRom.Load(path);
        Assert.True(rom.IsReferenceVersion, $"CRC32 was {rom.FileCrc32:X8}");
        Assert.True(rom.IsNes2);
        Assert.Equal(1, rom.Mapper);
        Assert.Equal(128 * 1024, rom.PrgSize);
        Assert.Equal(128 * 1024, rom.ChrSize);
    }
}

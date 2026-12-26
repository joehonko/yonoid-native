namespace YoNoid.RomTools;

public enum NametableMirroring { Horizontal, Vertical }

/// <summary>Thrown when a file is not a readable iNES / NES 2.0 image.</summary>
public sealed class RomFormatException(string message) : Exception(message);

/// <summary>
/// A parsed .nes file: header fields plus the PRG and CHR data. Reads iNES and NES 2.0 headers.
/// Nothing here interprets the game's own data; see the level loaders for that.
/// </summary>
public sealed class NesRom
{
    public const int HeaderSize = 16;
    public const int TrainerSize = 512;
    public const int PrgUnit = 16 * 1024;
    public const int ChrUnit = 8 * 1024;

    /// <summary>CRC32 of the whole headered file for the reference ROM (rom-notes.md, "Reference ROM").</summary>
    public const uint ReferenceFileCrc32 = 0xAC488A7A;

    private readonly byte[] _file;

    public bool IsNes2 { get; }
    public int Mapper { get; }
    public int Submapper { get; }
    public NametableMirroring HeaderMirroring { get; }
    public bool HasBattery { get; }
    public bool HasTrainer { get; }
    public int PrgSize { get; }
    public int ChrSize { get; }
    public uint FileCrc32 { get; }

    /// <summary>True when the file is byte-for-byte the reference version the port was verified against.</summary>
    public bool IsReferenceVersion => FileCrc32 == ReferenceFileCrc32;

    /// <summary>Offset of the first PRG byte inside the file.</summary>
    public int PrgFileOffset { get; }

    /// <summary>Offset of the first CHR byte inside the file.</summary>
    public int ChrFileOffset => PrgFileOffset + PrgSize;

    public ReadOnlyMemory<byte> File => _file;
    public ReadOnlyMemory<byte> Prg => _file.AsMemory(PrgFileOffset, PrgSize);
    public ReadOnlyMemory<byte> Chr => _file.AsMemory(ChrFileOffset, ChrSize);

    private NesRom(byte[] file)
    {
        _file = file;
        if (file.Length < HeaderSize
            || file[0] != 'N' || file[1] != 'E' || file[2] != 'S' || file[3] != 0x1A)
            throw new RomFormatException("Not an iNES file (missing NES<EOF> signature).");

        IsNes2 = (file[7] & 0x0C) == 0x08;
        HeaderMirroring = (file[6] & 0x01) != 0 ? NametableMirroring.Vertical : NametableMirroring.Horizontal;
        HasBattery = (file[6] & 0x02) != 0;
        HasTrainer = (file[6] & 0x04) != 0;

        Mapper = (file[6] >> 4) | (file[7] & 0xF0);
        int prgUnits = file[4];
        int chrUnits = file[5];
        if (IsNes2)
        {
            Mapper |= (file[8] & 0x0F) << 8;
            Submapper = file[8] >> 4;
            // Byte 9 holds the high nibbles of the sizes. 0xF there means an exponent format we do not support.
            int prgHigh = file[9] & 0x0F, chrHigh = file[9] >> 4;
            if (prgHigh == 0x0F || chrHigh == 0x0F)
                throw new RomFormatException("NES 2.0 exponent-multiplier ROM sizes are not supported.");
            prgUnits |= prgHigh << 8;
            chrUnits |= chrHigh << 8;
        }

        PrgSize = prgUnits * PrgUnit;
        ChrSize = chrUnits * ChrUnit;
        PrgFileOffset = HeaderSize + (HasTrainer ? TrainerSize : 0);
        if (file.Length < PrgFileOffset + PrgSize + ChrSize)
            throw new RomFormatException(
                $"File is too small: header promises {PrgSize + ChrSize} bytes of ROM, file has {file.Length - PrgFileOffset}.");

        FileCrc32 = Crc32.Compute(file);
    }

    public static NesRom Parse(byte[] file) => new(file);

    public static NesRom Load(string path) => new(System.IO.File.ReadAllBytes(path));

    // N15: the reference version by SHA-1 (rom-notes "Reference ROM"), as a player's file may come with or without the header.

    /// <summary>SHA-1 of the reference ROM as a headered .nes file.</summary>
    public const string ReferenceSha1 = "58b861ed6f3a6b242ea156d28d0088a0c4ba0fd9";

    /// <summary>SHA-1 of the reference ROM without its 16-byte header (PRG then CHR), as ROM databases list it.</summary>
    public const string ReferenceHeaderlessSha1 = "c62ee99255721ab3112db7abf1b7353dbea706ca";

    /// <summary>Size of the reference ROM without its header: 128 KB of PRG and 128 KB of CHR.</summary>
    public const int ReferenceHeaderlessSize = 8 * PrgUnit + 16 * ChrUnit;

    /// <summary>SHA-1 of the whole file, lower-case hex.</summary>
    public string Sha1 => Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(_file));

    /// <summary>True when the file is the reference version by its SHA-1.</summary>
    public bool IsReference => Sha1 == ReferenceSha1;

    /// <summary>
    /// Reads a player's file. The reference ROM is recognised by the SHA-1 of its data, without a header or behind any
    /// (the same dump goes around with an older iNES 1.0 header, or with a tool's name in the unused bytes), and gets the
    /// header its board has (NES 2.0, MMC1, 8 x 16 KB PRG, 16 x 8 KB CHR, standard controllers). Another headered .nes
    /// file is read as it is; anything else without a header is not a .nes file.
    /// </summary>
    public static NesRom FromPlayerFile(byte[] file)
    {
        bool headered = file.Length >= 4 && file[0] == 'N' && file[1] == 'E' && file[2] == 'S' && file[3] == 0x1A;
        var data = file.AsSpan(headered ? Math.Min(HeaderSize, file.Length) : 0);
        if (data.Length == ReferenceHeaderlessSize
            && Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(data)) == ReferenceHeaderlessSha1)
        {
            var whole = new byte[HeaderSize + data.Length];
            ReferenceHeader().CopyTo(whole, 0);
            data.CopyTo(whole.AsSpan(HeaderSize));
            return new(whole);
        }
        if (headered) return new(file);
        throw new RomFormatException("Not an iNES file (missing NES<EOF> signature), and not the supported ROM without its header either.");
    }

    /// <summary>The iNES / NES 2.0 header of the reference board, built from its fields.</summary>
    private static byte[] ReferenceHeader()
    {
        var h = new byte[HeaderSize];
        h[0] = (byte)'N'; h[1] = (byte)'E'; h[2] = (byte)'S'; h[3] = 0x1A;
        h[4] = 8;                 // PRG: 8 units of 16 KB
        h[5] = 16;                // CHR: 16 units of 8 KB
        h[6] = 1 << 4;            // mapper 1 (MMC1), low nibble; mirroring set by the mapper
        h[7] = 0x08;              // NES 2.0 format, mapper high nibble 0
        h[15] = 1;                // default expansion device: standard controllers
        return h;
    }
}

using YoNoid.Core.Content;

namespace YoNoid.Core.Objects;

/// <summary>
/// Where an emitter is in its path (one of the two path slots): the path and a position. Like the original's pointer
/// it starts one byte before the path's first byte and moves on before each read. The original keeps a 16-bit
/// address and counts a slot as free when its low byte is 0; <see cref="ClassicAddress"/> rebuilds that address, so
/// the free test and the freeing (low byte cleared) stay exact (quirk kept and named, decision 0006).
/// </summary>
public readonly record struct PathPointer(PathDef? Path, int Offset)
{
    /// <summary>The original's pointer value (the path's classic address plus the position; new paths count from 0).</summary>
    public ushort ClassicAddress => (ushort)((Path?.ClassicAddress ?? 0) + Offset);

    /// <summary>The original's free test: the pointer's low byte is 0.</summary>
    public bool IsFree => (ClassicAddress & 0xFF) == 0;

    /// <summary>The original frees a slot by clearing the pointer's low byte (the high byte stays).</summary>
    public PathPointer Freed() => this with { Offset = Offset - (ClassicAddress & 0xFF) };

    public static PathPointer Start(PathDef path) => new(path, 0);

    public PathPointer Next() => this with { Offset = Offset + 1 };

    /// <summary>The byte the pointer is on.</summary>
    public byte Byte => Path is { } p
        ? p.Bytes[Offset - 1]
        : throw new InvalidOperationException($"Path slot ${ClassicAddress:X4} has no path.");

    /// <summary>A path's jump ($FC): continue at the original's address <paramref name="address"/> (a position in this path).</summary>
    public PathPointer JumpTo(int address) => this with { Offset = address - (Path?.ClassicAddress ?? 0) };

    /// <summary>
    /// The pointer for an original's address (the classic adapter): the path whose bytes, or the page before them, hold
    /// it; otherwise no path.
    /// </summary>
    public static PathPointer FromClassic(int address, GameContent? content)
    {
        if (content != null)
            foreach (var p in content.Paths)
                if (p != null && address >= (p.ClassicAddress & 0xFF00) - 0x100 && address <= p.ClassicAddress + p.Bytes.Length + 0x100)
                    return new PathPointer(p, address - p.ClassicAddress);
        return new PathPointer(null, address);
    }
}

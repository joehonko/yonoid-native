namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// One frame of a <c>tools/mesen/log-world.lua</c> capture. Events logged under frame n happen in the NMI of that
/// frame, and <see cref="Ram"/> is the RAM at the end of the same frame, i.e. after that NMI's game logic.
/// </summary>
public sealed class CaptureFrame
{
    public int Number { get; init; }
    public string Buttons { get; init; } = "";

    /// <summary>World captures: $0000-$00FF followed by $0600-$06FF. Player captures: all of $0000-$07FF.</summary>
    public byte[] RamBytes { get; init; } = [];

    /// <summary>Nametable reads (the collision probe readback): PPU address and the tile read (the second $2007 read).</summary>
    public List<(int Address, int Tile)> TileReads { get; } = [];

    /// <summary>Every $2007 write: PPU address and value.</summary>
    public List<(int Address, int Value)> VramWrites { get; } = [];

    /// <summary>
    /// Set on a full-state row (log-player.lua "v", written at the script start and after save-state loads): both
    /// nametables ($2000-$27FF) then the 32 palette bytes. Such a frame holds the RAM at that moment and stands just
    /// before the first frame of the new timeline, so a replay can start from it.
    /// </summary>
    public byte[]? FullVideo { get; init; }

    public bool HasFullRam => RamBytes.Length == 0x800;

    public byte Ram(int address) => address switch
    {
        _ when HasFullRam && address is >= 0 and < 0x800 => RamBytes[address],
        < 0x100 => RamBytes[address],
        >= 0x600 and < 0x700 => RamBytes[0x100 + address - 0x600],
        _ => throw new ArgumentOutOfRangeException(nameof(address), $"${address:X4} is not in the capture"),
    };
}

/// <summary>
/// Reads a world/player capture (git-ignored, in <c>Mesen/captures/</c>). Replays run over <see cref="Segments"/>:
/// runs of frames where the game's frame counter ($006F) advances by exactly one, so save-state reloads, deaths and
/// pauses split the capture.
/// </summary>
public sealed class Capture
{
    public const int FrameCounter = 0x6F;

    public List<CaptureFrame> Frames { get; } = [];

    public static Capture? Find(string relative)
    {
        string? path = Fixtures.Find(relative);
        return path == null ? null : Load(path);
    }

    /// <summary>Loads the capture, or the test is reported as skipped (never as passed) when the file is missing.</summary>
    public static Capture Require(string relative) => Load(Fixtures.Require(relative));

    public static Capture Load(string path)
    {
        var capture = new Capture();
        var events = new Dictionary<int, CaptureFrame>();
        int increment = 1, address = 0, pending = 0;
        bool latch = false, secondRead = false;
        var reads = new List<(int, int)>();
        var writes = new List<(int, int)>();

        foreach (var line in File.ReadLines(path))
        {
            var p = line.Split(',', 4);
            if (p[0] == "frame") continue;
            int frame = int.Parse(p[0]);
            switch (p[1])
            {
                case "w":
                {
                    int reg = Convert.ToInt32(p[2], 16), value = Convert.ToInt32(p[3], 16);
                    if (reg == 0x2000) increment = (value & 4) != 0 ? 32 : 1;
                    else if (reg == 0x2005) latch = !latch;
                    else if (reg == 0x2006)
                    {
                        if (!latch) pending = (value & 0x3F) << 8;
                        else { address = pending | value; secondRead = false; }
                        latch = !latch;
                    }
                    else if (reg == 0x2007) { writes.Add((address, value)); address = (address + increment) & 0x3FFF; }
                    break;
                }
                case "r":
                    // The first read after setting the address returns the PPU's stale buffer; the second is the tile.
                    if (secondRead) reads.Add((address - increment, Convert.ToInt32(p[3], 16)));
                    secondRead = !secondRead;
                    address = (address + increment) & 0x3FFF;
                    break;
                case "v":
                    // A new timeline (script start or save-state load): the register latches start afresh.
                    capture.Frames.Add(new CaptureFrame { Number = frame - 1, Buttons = "........", RamBytes = Convert.FromHexString(p[2]), FullVideo = Convert.FromHexString(p[3]) });
                    latch = false;
                    secondRead = false;
                    reads.Clear();
                    writes.Clear();
                    break;
                case "s":
                {
                    var f = new CaptureFrame { Number = frame, Buttons = p[2], RamBytes = Convert.FromHexString(p[3]) };
                    f.TileReads.AddRange(reads);
                    f.VramWrites.AddRange(writes);
                    reads.Clear();
                    writes.Clear();
                    capture.Frames.Add(f);
                    break;
                }
            }
        }
        return capture;
    }

    /// <summary>Index ranges [start, end] of frames whose frame counter advances by one from each to the next.</summary>
    public IEnumerable<(int Start, int End)> Segments()
    {
        int start = 0;
        for (int i = 1; i <= Frames.Count; i++)
        {
            bool breaks = i == Frames.Count
                || (byte)(Frames[i].Ram(FrameCounter) - Frames[i - 1].Ram(FrameCounter)) != 1
                || Frames[i].Number != Frames[i - 1].Number + 1;
            if (breaks)
            {
                yield return (start, i - 1);
                start = i;
            }
        }
    }
}

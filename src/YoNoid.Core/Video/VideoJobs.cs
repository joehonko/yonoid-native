using YoNoid.Core.Content;
using YoNoid.Core.Ppu;

namespace YoNoid.Core.Video;

/// <summary>
/// The original's screen-update jobs (fixed bank code, job lists in PRG bank 6). A job is a list of entries
/// (type, address high, address low, source); the source number picks a pointer to the data: a count, then the
/// bytes. Type 1 copies the bytes, type 2 repeats the first byte. Sources $2E-$33 (score and timer digits) blank
/// their leading zero digits. Data comes from the ROM or from RAM buffers (status bar, timer, palette), read through
/// <see cref="Ram"/>. Jobs are queued during play (<see cref="Queue"/>) or written straight to video memory while the
/// screen is off (<see cref="Draw"/>).
/// </summary>
public sealed class VideoJobs(ClassicData tables, Func<int, byte> ram)
{
    private const int Jobs = 0xA5F5, Sources = 0xA817;

    private byte Read(int address) => address >= 0x8000 ? tables.Screen(address) : ram(address);

    private int Word(int address) => tables.Screen(address) | tables.Screen(address + 1) << 8;

    private int JobAddress(int job) => Word(Jobs + (byte)(job * 2));

    private int SourceAddress(int source) => Word(Sources + (byte)(source * 2));

    private static bool SuppressesZeros(int source) => source is >= 0x2E and < 0x34;

    /// <summary>Queues a job for the next vblank (the play-time form).</summary>
    public void Queue(int job, VideoQueue queue)
    {
        int at = JobAddress(job), y = 0;
        while (true)
        {
            byte type = tables.Screen(at + y);
            if (type == 0) return;
            y++;
            byte hi = tables.Screen(at + y++);
            queue.Add(hi);
            if (hi == 0x7F) continue;
            queue.Add(tables.Screen(at + y++));
            int source = tables.Screen(at + y++);
            int data = SourceAddress(source);
            byte count = Read(data);
            queue.Add(count);
            if (type == 1)
            {
                bool blanking = SuppressesZeros(source);
                byte last = 0;
                for (int j = 1; j <= count; j++)
                {
                    byte a = Read(data + j);
                    if (blanking)
                    {
                        last = a;
                        if ((a & 0x0F) == 0) a = 0;
                        else blanking = false;
                    }
                    queue.Add(a);
                }
                if (blanking) queue.ReplaceLast(last);   // all zeros: the last digit stays
            }
            else if (type == 2)
            {
                byte value = Read(data + 1);
                for (int j = 0; j < count; j++) queue.Add(value);
            }
            else if (type is 3 or 4) throw new NotSupportedException("Screen job types 3 and 4 are not ported yet.");
        }
    }

    /// <summary>Writes a job straight to video memory (the form used while the screen is being set up).</summary>
    public void Draw(int job, NesPpu ppu)
    {
        int at = JobAddress(job), y = 0;
        while (true)
        {
            byte type = tables.Screen(at + y);
            if (type == 0) return;
            y++;
            byte hi = tables.Screen(at + y++);
            if ((hi & 0x7F) == 0x7F) continue;
            int step = (hi & 0x80) != 0 ? 32 : 1;
            int address = (hi & 0x7F) << 8 | tables.Screen(at + y++);
            int source = tables.Screen(at + y++);
            int data = SourceAddress(source);
            int count = Read(data);
            if (type == 1)
            {
                bool blanking = SuppressesZeros(source);
                for (int j = 1; j <= count; j++, address += step)
                {
                    byte a = Read(data + j);
                    if (blanking)
                    {
                        if (j == count || (a & 0x0F) != 0) blanking = false;   // the last digit is always drawn
                        else a = 0;
                    }
                    ppu.Write(address, a);
                }
            }
            else if (type == 2)
            {
                byte value = Read(data + 1);
                for (int j = 0; j < count; j++, address += step) ppu.Write(address, value);
            }
        }
    }

    /// <summary>The palette uploads (fixed bank): all 32 entries, the 16 background ones, or the 16 sprite ones, from the palette buffer at $0180.</summary>
    public void QueuePalette(VideoQueue queue, int first, int count)
    {
        queue.Add(0x3F);
        queue.Add((byte)first);
        queue.Add((byte)count);
        for (int i = 0; i < count; i++) queue.Add(ram(0x0180 + first + i));
        queue.Add(0x7F);
    }
}

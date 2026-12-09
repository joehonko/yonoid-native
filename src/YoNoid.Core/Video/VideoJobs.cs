using YoNoid.Core.Content;
using YoNoid.Core.Ppu;

namespace YoNoid.Core.Video;

/// <summary>
/// Runs the original's screen-update jobs (fixed bank code; the jobs are content, <see cref="ScreenJobs"/>): each entry
/// copies its source's tiles or repeats the first one. Sources $2E-$33 (score and timer digits) blank their leading
/// zero digits. Tiles come from the content or from the game's memory rows (status bar, timer, palette), read through
/// <paramref name="ram"/>. Jobs are queued during play (<see cref="Queue"/>) or written straight to video memory while
/// the screen is off (<see cref="Draw"/>).
/// </summary>
public sealed class VideoJobs(ScreenJobs jobs, Func<int, byte> ram)
{
    private byte Count(JobSource s) => s.Memory != 0 ? ram(s.Memory) : s.Count;

    private byte Tile(JobSource s, int index) => s.Memory != 0 ? ram(s.Memory + 1 + index) : s.Tiles[index];

    private static bool SuppressesZeros(int source) => source is >= 0x2E and < 0x34;

    /// <summary>Queues a job for the next vblank (the play-time form).</summary>
    public void Queue(int job, VideoQueue queue)
    {
        foreach (var w in jobs.Job(job).Writes)
        {
            queue.Add(w.High);
            if (w.Kind == JobWriteKind.Mark) continue;
            queue.Add(w.Low);
            var source = jobs.Source(w.Source);
            byte count = Count(source);
            queue.Add(count);
            if (w.Kind == JobWriteKind.Copy)
            {
                bool blanking = SuppressesZeros(w.Source);
                byte last = 0;
                for (int j = 0; j < count; j++)
                {
                    byte a = Tile(source, j);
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
            else
            {
                byte value = Tile(source, 0);
                for (int j = 0; j < count; j++) queue.Add(value);
            }
        }
    }

    /// <summary>Writes a job straight to video memory (the form used while the screen is being set up).</summary>
    public void Draw(int job, NesPpu ppu)
    {
        foreach (var w in jobs.Job(job).Writes)
        {
            if (w.Kind == JobWriteKind.Mark) continue;
            int step = (w.High & 0x80) != 0 ? 32 : 1;
            int address = (w.High & 0x7F) << 8 | w.Low;
            var source = jobs.Source(w.Source);
            int count = Count(source);
            if (w.Kind == JobWriteKind.Copy)
            {
                bool blanking = SuppressesZeros(w.Source);
                for (int j = 1; j <= count; j++, address += step)
                {
                    byte a = Tile(source, j - 1);
                    if (blanking)
                    {
                        if (j == count || (a & 0x0F) != 0) blanking = false;   // the last digit is always drawn
                        else a = 0;
                    }
                    ppu.Write(address, a);
                }
            }
            else
            {
                byte value = Tile(source, 0);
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

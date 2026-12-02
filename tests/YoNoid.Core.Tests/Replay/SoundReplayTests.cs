using YoNoid.Core.Tests.Content;
using Xunit.Abstractions;
using YoNoid.Core.Audio;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// M9: the sound engine, fed with the requests and updates logged by tools/mesen/log-sound.lua, must make the same
/// register writes, in the same order, and keep the same memory ($0100-$0172) as the original, frame by frame.
/// </summary>
[Trait("Category", "Rom")]
public class SoundReplayTests(ITestOutputHelper output)
{
    private static byte[] Hex(string s) => Convert.FromHexString(s);

    [SkippableTheory]
    [InlineData("Mesen/captures/sound-1.csv")]
    public void Engine_reproduces_the_original_register_writes(string file)
    {
        string path = Fixtures.Require(file);
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var engine = new SoundEngine(TestContent.ClassicFor(rom).Screen);
        var expected = new List<(int, int)>();
        int paused = 0, frames = 0, writes = 0;
        bool started = false;
        foreach (var line in File.ReadLines(path).Skip(1))
        {
            var p = line.Split(',');
            int frame = int.Parse(p[0]);
            switch (p[1])
            {
                case "v":
                case "s":
                {
                    var zp = Hex(p[2]);
                    var page = Hex(p[3]);
                    int now = zp[0x6A];
                    if (p[1] == "v" || !started)
                    {
                        for (int i = 0; i < 0x73; i++) engine.Ram[i] = page[i];
                        started = true;
                        engine.Writes.Clear();
                        expected.Clear();
                    }
                    else
                    {
                        // The fixed bank's unpause copies the pulse 1 slot back.
                        if (paused != 0 && now == 0) engine.PauseRestore();
                        var ours = engine.Writes.Select(w => (w.Address, (int)w.Value)).ToList();
                        string? diff = null;
                        if (!ours.SequenceEqual(expected))
                            diff = $"register writes differ: ours [{string.Join(" ", ours.Select(w => $"{w.Item1:X4}={w.Item2:X2}"))}] original [{string.Join(" ", expected.Select(w => $"{w.Item1:X4}={w.Item2:X2}"))}]";
                        else
                        {
                            var bad = Enumerable.Range(0, 0x73).Where(i => engine.Ram[i] != page[i]).ToList();
                            if (bad.Count > 0) diff = "memory differs: " + string.Join(", ", bad.Take(12).Select(i => $"${0x100 + i:X3} {engine.Ram[i]:X2}/{page[i]:X2}"));
                        }
                        Assert.True(diff == null, $"{file}: frame {frame} after {frames} frames ok: {diff}");
                        writes += ours.Count;
                        frames++;
                        engine.Writes.Clear();
                        expected.Clear();
                    }
                    paused = now;
                    break;
                }
                case "q":
                    engine.Paused = (byte)paused;
                    engine.Request(byte.Parse(p[2]));
                    if (p[3].StartsWith("E1E0")) engine.PauseSave();   // the pause routine copies the slot right after asking for sound 5
                    break;
                case "u":
                    engine.Paused = (byte)paused;
                    engine.Update();
                    break;
                case "w":
                    expected.Add((Convert.ToInt32(p[2], 16), Convert.ToInt32(p[3], 16)));
                    break;
            }
        }
        output.WriteLine($"{file}: {frames} frames, {writes} register writes identical");
        Assert.True(frames > 1000);
    }
}

using YoNoid.Core.Audio;
using YoNoid.Core.Content;
using YoNoid.Core.Tests.Content;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N20: every sound of the game played alone for a minute, compared with <c>SongTraces.txt</c>: a hash of the engine's
/// register writes and memory of every frame and one of the sound samples, recorded while the engine still read the
/// original's bytes (hashes only). To record again set <c>YONOID_RECORD_SONGS</c> to a file name.
/// </summary>
[Trait("Category", "Rom")]
public class SongTraceTests
{
    private static SoundEngine Engine(NesRom rom) => new(TestContent.For(rom).Sound);

    [SkippableFact]
    public void Every_sound_plays_as_recorded()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var lines = new List<string>();
        for (int sound = 0; sound < 0x37; sound++)
        {
            var engine = Engine(rom);
            var apu = new Apu(44100);
            apu.Write(0x4015, 0x0F);
            apu.Write(0x4017, 0xC0);
            ulong engineHash = 14695981039346656037, sampleHash = engineHash;
            var samples = new float[735];
            long writes = 0;
            for (int frame = 0; frame < 3600; frame++)
            {
                if (frame == 1) engine.Request(0);
                if (frame == 1) engine.Request((byte)sound);
                if (frame > 0) engine.Update();
                foreach (var w in engine.Writes)
                {
                    apu.Write(w.Address, w.Value);
                    Add(ref engineHash, w.Address);
                    Add(ref engineHash, w.Value);
                }
                writes += engine.Writes.Count;
                engine.Writes.Clear();
                for (int i = 0; i < 0x73; i++) Add(ref engineHash, engine.Ram[i]);
                apu.Render(samples);
                foreach (float s in samples) Add(ref sampleHash, (int)(s * 32767f));
            }
            lines.Add($"{sound:X2} {writes} {engineHash:X16} {sampleHash:X16}");
        }
        if (Environment.GetEnvironmentVariable("YONOID_RECORD_SONGS") is { Length: > 0 } record)
        {
            File.WriteAllLines(record, lines);
            return;
        }
        Assert.Equal(File.ReadAllLines(Fixtures.Require("tests/YoNoid.Core.Tests/Replay/SongTraces.txt")), lines);
    }

    private static void Add(ref ulong hash, int value) => hash = (hash ^ (uint)value) * 1099511628211;
}

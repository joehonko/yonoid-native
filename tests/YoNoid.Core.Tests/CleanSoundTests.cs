using System.Security.Cryptography;
using YoNoid.Core.Audio;

namespace YoNoid.Core.Tests;

/// <summary>N10c: the clean sound path (Apu.RenderVoices and CleanMixer) beside the hardware one.</summary>
public class CleanSoundTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>A short passage on every voice: pulse notes with a sweep and envelopes, a triangle bass line, noise drums and a sample-level step.</summary>
    private static readonly (int Sample, int Address, byte Value)[] Passage =
    [
        (0, 0x4015, 0x0F), (0, 0x4017, 0xC0),
        (0, 0x4000, 0xBF), (0, 0x4002, 0xFD), (0, 0x4003, 0x08),
        (0, 0x4004, 0x7A), (0, 0x4006, 0x52), (0, 0x4007, 0x09),
        (0, 0x4008, 0xFF), (0, 0x400A, 0xA0), (0, 0x400B, 0x0A),
        (3000, 0x400C, 0x04), (3000, 0x400E, 0x03), (3000, 0x400F, 0x18),
        (6000, 0x4001, 0x9A), (6000, 0x4002, 0x40), (6000, 0x4003, 0x09),
        (9000, 0x400E, 0x8A), (9000, 0x400F, 0x18), (9000, 0x4011, 0x30),
        (12000, 0x4000, 0x8F), (12000, 0x4002, 0x1C), (12000, 0x4003, 0x08),
        (15000, 0x4008, 0x80), (15000, 0x400A, 0x30), (15000, 0x400B, 0x08),
        (18000, 0x4015, 0x00),
    ];

    private static void Play(Apu apu, int samples, Action<Apu, int, int> render)
    {
        int at = 0, w = 0;
        while (at < samples)
        {
            while (w < Passage.Length && Passage[w].Sample <= at)
            {
                apu.Write(Passage[w].Address, Passage[w].Value);
                w++;
            }
            int next = w < Passage.Length ? Math.Min(Passage[w].Sample, samples) : samples;
            int n = Math.Min(next - at, 735);
            render(apu, at, n);
            at += n;
        }
    }

    private static float[] Hardware(int samples = 22050)
    {
        var s = new float[samples];
        Play(new Apu(), samples, (apu, at, n) => apu.Render(s.AsSpan(at, n)));
        return s;
    }

    [Fact]
    public void Hardware_sound_is_unchanged()
    {
        var s = Hardware();
        var bytes = new byte[s.Length * 4];
        Buffer.BlockCopy(s, 0, bytes, 0, bytes.Length);
        Assert.Equal("45A7EB94A54C98089E2B14BD5A8F8D5C", Convert.ToHexString(SHA256.HashData(bytes))[..32]);
    }

    /// <summary>The passage on the clean path, interleaved stereo.</summary>
    private static float[] Clean(CleanMixer mixer, int samples = 22050)
    {
        var s = new float[2 * samples];
        var trace = new VoiceTrace();
        Play(new Apu(), samples, (apu, at, n) =>
        {
            apu.RenderVoices(n, trace);
            mixer.Mix(trace, s.AsSpan(2 * at, 2 * n));
        });
        return s;
    }

    private static float[] Side(float[] stereo, int side) => Enumerable.Range(0, stereo.Length / 2).Select(i => stereo[2 * i + side]).ToArray();

    /// <summary>N21: the clean stereo sound as it was before the volumes of music and effects (both at 100% by default).</summary>
    [Fact]
    public void Clean_sound_is_unchanged()
    {
        var s = Clean(new CleanMixer());
        var bytes = new byte[s.Length * 4];
        Buffer.BlockCopy(s, 0, bytes, 0, bytes.Length);
        Assert.Equal("F1AEB52DFF65D5397A4F47091DA55303", Convert.ToHexString(SHA256.HashData(bytes))[..32]);
    }

    private static (float[] Hardware, float[] Clean) Note(int period, int silence = 0, int samples = 44100)
    {
        var hw = new float[samples];
        var clean = new float[2 * samples];
        var trace = new VoiceTrace();
        var mixer = new CleanMixer { Width = 0 };
        foreach (var (apu, isClean) in new[] { (new Apu(), false), (new Apu(), true) })
        {
            apu.Write(0x4015, 0x01);
            apu.Write(0x4017, 0xC0);
            void Render(int at, int n)
            {
                if (!isClean) apu.Render(hw.AsSpan(at, n));
                else
                {
                    apu.RenderVoices(n, trace);
                    mixer.Mix(trace, clean.AsSpan(2 * at, 2 * n));
                }
            }
            if (silence > 0) Render(0, silence);
            apu.Write(0x4000, 0xBF);
            apu.Write(0x4002, (byte)period);
            apu.Write(0x4003, (byte)(0x08 | period >> 8));
            for (int at = silence; at < samples; at += 735) Render(at, Math.Min(735, samples - at));
        }
        return (hw, Side(clean, 0));
    }

    private static int Rises(float[] s, int from) => Enumerable.Range(from, s.Length - from - 1).Count(i => s[i] <= 0 && s[i + 1] > 0);

    [Theory]
    [InlineData(253)]   // 440 Hz
    [InlineData(60)]    // 1.8 kHz
    [InlineData(20)]    // 5.3 kHz
    public void Clean_notes_keep_the_hardware_pitch(int period)
    {
        var (hw, clean) = Note(period);
        double hz = 1789772.7272727 / (16.0 * (period + 1));
        double cleanHz = Rises(clean, 4410) / ((clean.Length - 4411) / 44100.0);
        Assert.InRange(cleanHz, hz * 0.995, hz * 1.005);
        Assert.InRange(Rises(clean, 4410), Rises(hw, 4410) - 2, Rises(hw, 4410) + 2);
    }

    [Fact]
    public void Clean_notes_start_when_the_hardware_ones_do()
    {
        var (hw, clean) = Note(253, silence: 2000, samples: 6000);
        int hwStart = Array.FindIndex(hw, v => Math.Abs(v) > 0.01f);
        int cleanStart = Array.FindIndex(clean, v => Math.Abs(v) > 0.01f) - CleanMixer.Latency;
        Assert.InRange(hwStart, 2000, 2003);
        Assert.InRange(cleanStart, hwStart - 2, hwStart + 2);
    }

    [Fact]
    public void Clean_sound_is_deterministic() => Assert.Equal(Clean(new CleanMixer { ReverbMix = 0.2f }), Clean(new CleanMixer { ReverbMix = 0.2f }));

    [Fact]
    public void Clean_loudness_is_near_the_hardware_mix()
    {
        static double Rms(IEnumerable<float> s) => Math.Sqrt(s.Average(v => (double)v * v));
        double hw = Rms(Hardware()), clean = Rms(Side(Clean(new CleanMixer { Width = 0 }), 0));
        Assert.InRange(clean / hw, 0.7, 1.4);
    }

    [Fact]
    public void Mono_width_gives_both_sides_the_same_and_stereo_does_not()
    {
        var mono = Clean(new CleanMixer { Width = 0 });
        Assert.Equal(Side(mono, 0), Side(mono, 1));
        var stereo = Clean(new CleanMixer());
        Assert.NotEqual(Side(stereo, 0), Side(stereo, 1));
    }

    [Fact]
    public void Clean_path_is_silent_until_a_channel_is_enabled_and_starts_without_a_step()
    {
        var apu = new Apu();
        apu.Write(0x4000, 0xBF);
        apu.Write(0x4002, 100);
        apu.Write(0x4003, 0x08);
        var trace = new VoiceTrace();
        var s = new float[2 * 4410];
        apu.RenderVoices(4410, trace);
        new CleanMixer().Mix(trace, s);
        Assert.All(s, v => Assert.True(Math.Abs(v) < 1e-6f));

        // Joining in the middle of the passage (the triangle resting at a level): the mixer starts from there.
        var hw = new Apu();
        Play(hw, 5000, (a, at, n) => a.Render(new float[n]));
        hw.RenderVoices(735, trace);
        var joined = new float[2 * 735];
        new CleanMixer().Mix(trace, joined);
        Assert.True(Math.Abs(joined[0]) < 1e-3f && Math.Abs(joined[1]) < 1e-3f);
    }

    [Fact]
    public void Both_paths_move_the_hardware_alike()
    {
        var a = new Apu();
        var b = new Apu();
        var trace = new VoiceTrace();
        Play(a, 9000, (apu, at, n) => apu.Render(new float[n]));
        Play(b, 9000, (apu, at, n) => apu.RenderVoices(n, trace));
        var ta = new VoiceTrace();
        var tb = new VoiceTrace();
        a.RenderVoices(2000, ta);
        b.RenderVoices(2000, tb);
        Assert.Equal(ta.Start.ToArray(), tb.Start.ToArray());
        Assert.Equal(ta.At.ToArray(), tb.At.ToArray());
        Assert.Equal(ta.Change.ToArray(), tb.Change.ToArray());
        Assert.True(ta.Count > 10);
    }

    private static float LargestJump(float[] s, int stride = 1, int side = 0)
    {
        float largest = 0;
        for (int i = side + stride; i < s.Length; i += stride) largest = Math.Max(largest, Math.Abs(s[i] - s[i - stride]));
        return largest;
    }

    [Fact]
    public void Clean_sound_never_jumps_more_than_the_hardware_sound()
    {
        // The passage starts notes, changes them, and cuts every channel at once ($4015 = 0). The clean edges are
        // band-limited near 20 kHz, the console's rounded off by its 14 kHz filter: a little sharper, never a click.
        float hw = 1.25f * LargestJump(Hardware());
        var clean = Clean(new CleanMixer());
        Assert.True(LargestJump(clean, 2, 0) <= hw && LargestJump(clean, 2, 1) <= hw, $"clean {LargestJump(clean, 2, 0)}/{LargestJump(clean, 2, 1)}, hardware {hw}");
    }

    [Fact]
    public void A_state_jump_or_a_switch_of_path_gives_no_hard_step()
    {
        // A loaded save state or the end of rewind hands the mixer another hardware model (other levels): a band-limited
        // step; switching Original -> Clean -> Original -> Clean on one model does the same. The window also fades in over 50 ms then.
        float hw = 1.25f * LargestJump(Hardware());
        var mixer = new CleanMixer();
        var trace = new VoiceTrace();
        var played = new List<float>();
        var batch = new float[2 * 735];
        var a = new Apu();
        var b = new Apu();
        Play(b, 12000, (apu, at, n) => apu.Render(new float[n]));   // b is further on: other notes playing
        Play(a, 6000, (apu, at, n) =>
        {
            apu.RenderVoices(n, trace);
            mixer.Mix(trace, batch.AsSpan(0, 2 * n));
            played.AddRange(batch.Take(2 * n));
        });
        foreach (var apu in new[] { b, a, b })
        {
            apu.Render(new float[2000]);   // the original path in between
            for (int k = 0; k < 4; k++)
            {
                apu.RenderVoices(735, trace);
                mixer.Mix(trace, batch);
                played.AddRange(batch);
            }
        }
        var s = played.ToArray();
        Assert.True(LargestJump(s, 2, 0) <= hw && LargestJump(s, 2, 1) <= hw, $"clean {LargestJump(s, 2, 0)}, hardware {hw}");
        Assert.All(s, v => Assert.InRange(v, -1f, 1f));
    }

    [Fact]
    public void Clean_path_costs_little_per_step()
    {
        var apu = new Apu();
        var mixer = new CleanMixer();
        var trace = new VoiceTrace();
        var batch = new float[2 * 735];
        Play(apu, 2000, (a, at, n) => a.Render(new float[n]));
        apu.Write(0x400E, 0x00);   // the busiest case: noise at its shortest period, every voice sounding
        apu.Write(0x400F, 0x18);
        for (int k = 0; k < 30; k++) { apu.RenderVoices(735, trace); mixer.Mix(trace, batch); }
        // The best round of at least ten and at least one second: other tests running at the same time slow single rounds
        // down, and in a fresh process the optimised code arrives only after a while (N22: a full run right after a build
        // failed here at the old ten rounds, while the path takes about 1.5 ms).
        double ms = double.MaxValue;
        var total = System.Diagnostics.Stopwatch.StartNew();
        for (int round = 0; round < 10 || (total.Elapsed.TotalSeconds < 1 && round < 1000); round++)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            const int steps = 30;
            for (int k = 0; k < steps; k++) { apu.RenderVoices(735, trace); mixer.Mix(trace, batch); }
            ms = Math.Min(ms, watch.Elapsed.TotalMilliseconds / steps);
        }
        output.WriteLine($"clean path: {ms:F3} ms per step of 735 samples");
        Assert.True(ms < 4, $"{ms:F2} ms per step");
    }
}

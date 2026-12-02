using YoNoid.Core.Audio;
using YoNoid.Core.Content;

namespace YoNoid.Converter;

/// <summary>
/// N10c step 2: the listening sample. Plays a few of the original's songs through the ported engine (requested by
/// number, as the game does) and writes each as WAV files in four versions: A the hardware sound as the game plays it
/// today, B clean in mono, C clean in stereo, D clean in stereo with a light reverb. Derived from the ROM's music, so
/// the files stay in packs/generated/ (never committed).
/// </summary>
public static class SoundSample
{
    private const int Rate = 44100;
    private const double StepRate = 60.0988;

    /// <summary>A song by number (screen descriptors in the base pack: title $35, map $33, levels $20-$2B (level 9 $2B), contest $2C, game over $2F).</summary>
    private sealed record Piece(string Name, byte Song, double Seconds, bool Effects = false);

    private static readonly Piece[] Pieces =
    [
        new("1-title", 0x35, 30),
        new("2-level1", 0x20, 30),
        new("3-level1-effects", 0x20, 20, Effects: true),
        new("4-level3", 0x22, 30),
        new("5-level9", 0x2B, 30),
        new("6-contest", 0x2C, 30),
        new("7-map", 0x33, 20),
        new("8-gameover", 0x2F, 10),
    ];

    private sealed record Version(string Name, Func<CleanMixer?> Mixer);

    private static readonly Version[] Versions =
    [
        new("A-original", () => null),
        new("B-clean-mono", () => new CleanMixer { Width = 0 }),
        new("C-clean-stereo", () => new CleanMixer()),
        new("D-clean-stereo-reverb", () => new CleanMixer { ReverbMix = 0.25f }),
    ];

    /// <summary>Writes the files into <paramref name="outDir"/> and returns their paths with a loudness line each.</summary>
    public static List<string> Write(ClassicData classic, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var lines = new List<string>();
        foreach (var piece in Pieces)
        {
            double reference = 0;
            foreach (var version in Versions)
            {
                var samples = Render(classic, piece, version.Mixer());
                double rms = Math.Sqrt(samples.Average(v => (double)v * v));
                if (reference == 0) reference = rms;
                string path = Path.Combine(outDir, $"{piece.Name}-{version.Name}.wav");
                WriteWav(path, samples);
                lines.Add($"{path}  ({samples.Length / 2 / (double)Rate:F0} s, loudness {20 * Math.Log10(rms / reference):+0.0;-0.0} dB, peak {samples.Max(Math.Abs):F2})");
            }
        }
        return lines;
    }

    /// <summary>Interleaved stereo; the hardware version (no mixer) has its mono samples on both sides.</summary>
    private static float[] Render(ClassicData classic, Piece piece, CleanMixer? mixer)
    {
        var engine = new SoundEngine(classic.Screen);
        var apu = new Apu(Rate);
        apu.Write(0x4015, 0x0F);
        apu.Write(0x4017, 0xC0);
        var trace = new VoiceTrace();
        int frames = (int)(piece.Seconds * StepRate);
        var output = new float[2 * (int)(frames * Rate / StepRate + 2)];
        var mono = new float[800];
        double owed = 0;
        int at = 0;
        for (int frame = 0; frame < frames; frame++)
        {
            engine.Update();
            if (frame == 0)
            {
                engine.Request(0);
                engine.Request(piece.Song);
            }
            if (piece.Effects && frame > 60)
            {
                if (frame % 150 == 0) engine.Request(0x0C);   // jump
                if (frame % 150 == 75) engine.Request(9);     // yo-yo throw
            }
            foreach (var w in engine.Writes) apu.Write(w.Address, w.Value);
            engine.Writes.Clear();
            owed += Rate / StepRate;
            int n = (int)owed;
            owed -= n;
            if (mixer == null)
            {
                apu.Render(mono.AsSpan(0, n));
                for (int i = 0; i < n; i++) output[2 * (at + i)] = output[2 * (at + i) + 1] = mono[i];
            }
            else
            {
                apu.RenderVoices(n, trace);
                mixer.Mix(trace, output.AsSpan(2 * at, 2 * n));
            }
            at += n;
        }
        return output.AsSpan(0, 2 * at).ToArray();
    }

    /// <summary>16-bit stereo PCM at the game's level (its default volume, 70%).</summary>
    private static void WriteWav(string path, float[] stereo)
    {
        using var w = new BinaryWriter(File.Create(path));
        int bytes = stereo.Length * 2;
        w.Write("RIFF"u8);
        w.Write(36 + bytes);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)2);
        w.Write(Rate);
        w.Write(Rate * 4);
        w.Write((short)4);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(bytes);
        foreach (float v in stereo) w.Write((short)Math.Clamp(v * 0.7f * 32767f, -32768f, 32767f));
    }
}

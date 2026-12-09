using YoNoid.Core.Audio;
using YoNoid.Core.Content;

namespace YoNoid.Core.Tests;

/// <summary>N21 (decision 0015): separate volumes for music and effects, on the original sound and the clean one. Made-up songs, no ROM.</summary>
public class SoundVolumeTests
{
    private const byte Song = 0x20, Effect = 0x0C;

    /// <summary>A song holding notes on pulse 1, pulse 2, the triangle and the noise; an effect on pulse 1 alone.</summary>
    private static SoundData Songs(bool songPlays = true)
    {
        string song = songPlays
            ? "sound $20\n  track pulse1 notes a\n  track pulse2 notes b\n  track triangle notes c\n  track noise plain d\nat $9000 room 99\n"
              + "a:\n  voice 9 $B8 0 $00\n  o4  c x4  e x4\n  repeat forever a\n"
              + "b:\n  voice 9 $B8 0 $00\n  o3  g x4  c x4\n  repeat forever b\n"
              + "c:\n  voice 9 $FF 0 $00\n  o4  c x8\n  repeat forever c\n"
              + "d:\n  voice 9 $30\n  noise $41 $03  noise $01 $03\n  repeat forever d\n"
            : "sound $20\n  track pulse1 notes a\nat $9000 room 99\na:\n  voice 9 $B8 0 $00\n  rest x8\n  repeat forever a\n";
        int[] periods = [1710, 1614, 1524, 1438, 1358, 1281, 1209, 1142, 1078, 1017, 960, 906];
        return new SoundData(periods,
        [
            SongText.Read("song", song),
            SongText.Read("effect", "sound $0C\n  track pulse1 plain a\nat $9100 room 99\na:\n  voice 12 $B0\n  tone $F0 $60  tone $F0 $80  tone $F0 $A0\n  end\n"),
        ]);
    }

    private sealed record Played(float[] Samples, List<ApuWrite> Writes, byte[] Ram);

    /// <summary>120 steps (left side of the output): the song from the start, the effect at the given step.</summary>
    private static Played Play(SoundData songs, bool clean, float music = 1, float effects = 1, bool volumes = true, bool song = true, int effectAt = 60, Func<int, float>? musicAt = null)
    {
        const int n = 735;
        var engine = new SoundEngine(songs);
        var apu = new Apu();
        apu.Write(0x4015, 0x0F);
        apu.Write(0x4017, 0xC0);
        var mixer = new CleanMixer();
        var trace = new VoiceTrace();
        var all = new List<float>();
        var writes = new List<ApuWrite>();
        var mono = new float[n];
        var stereo = new float[2 * n];
        var gains = new float[VoiceTrace.Voices];
        for (int step = 0; step < 120; step++)
        {
            engine.Update();
            if (step == 0 && song) engine.Request(Song);
            if (step == effectAt) engine.Request(Effect);
            foreach (var w in engine.Writes) apu.Write(w.Address, w.Value);
            writes.AddRange(engine.Writes);
            engine.Writes.Clear();
            VoiceVolumes.Gains(engine, musicAt?.Invoke(step) ?? music, effects, gains);
            if (clean)
            {
                if (volumes) gains.CopyTo(mixer.Gain, 0);
                apu.RenderVoices(n, trace);
                mixer.Mix(trace, stereo);
                all.AddRange(Enumerable.Range(0, n).Select(i => stereo[2 * i]));
            }
            else
            {
                if (volumes) apu.Render(mono, gains);
                else apu.Render(mono);
                all.AddRange(mono);
            }
        }
        return new Played([.. all], writes, [.. engine.Ram]);
    }

    private static float Difference(float[] a, float[] b) => a.Zip(b, (x, y) => Math.Abs(x - y)).Max();

    private static double Rms(float[] s, int fromStep, int toStep) => Math.Sqrt(s.Skip(fromStep * 735).Take((toStep - fromStep) * 735).Average(v => (double)v * v));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Full_volumes_sound_as_without_them(bool clean)
    {
        var songs = Songs();
        var plain = Play(songs, clean, volumes: false).Samples;
        Assert.True(Rms(plain, 10, 50) > 0.01);
        var full = Play(songs, clean).Samples;
        if (clean) Assert.Equal(plain, full);
        else Assert.True(Difference(plain, full) < 1e-5f);   // the mix's formula instead of its table (the game uses the table at 100%)
    }

    /// <summary>Music at 0: exactly the effect alone, at full strength. The song is there but resting, or not there at all.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Music_off_leaves_the_effect_alone(bool clean)
    {
        var off = Play(Songs(), clean, music: 0).Samples;
        Assert.True(Rms(off, 2, 59) < 1e-5);
        Assert.True(Rms(off, 62, 90) > 0.01);
        Assert.True(Rms(off, 102, 119) < 1e-3);
        var alone = Play(Songs(songPlays: false), clean).Samples;
        Assert.InRange(Rms(off, 62, 90) / Rms(alone, 62, 90), 0.98, 1.02);
    }

    /// <summary>Effects at 0: the song is untouched before the effect; while it plays, pulse 1 is silent and the other voices go on.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Effects_off_leaves_the_music_alone(bool clean)
    {
        var songs = Songs();
        var normal = Play(songs, clean).Samples;
        var off = Play(songs, clean, effects: 0).Samples;
        Assert.Equal(normal.Take(60 * 735), off.Take(60 * 735));
        Assert.True(Rms(off, 62, 90) > 0.01 && Rms(off, 62, 90) < Rms(normal, 62, 90));
        Assert.True(Rms(Play(songs, clean, effects: 0, song: false).Samples, 0, 120) < 1e-5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Half_volume_is_about_half_as_strong(bool clean)
    {
        var songs = Songs();
        Assert.InRange(Rms(Play(songs, clean, music: 0.5f).Samples, 10, 50) / Rms(Play(songs, clean).Samples, 10, 50), 0.45, 0.6);
    }

    /// <summary>The volume changing in the middle of the music adds no jump larger than the music's own edges.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_volume_change_gives_no_hard_step(bool clean)
    {
        static float Jump(float[] s) => s.Zip(s.Skip(1), (a, b) => Math.Abs(b - a)).Max();
        var songs = Songs();
        float normal = Jump(Play(songs, clean, effectAt: -1).Samples);
        float changed = Jump(Play(songs, clean, effectAt: -1, musicAt: step => step / 7 % 2 == 0 ? 1f : 0.3f).Samples);
        Assert.True(changed <= 1.25f * normal, $"{changed} against {normal}");
    }

    [Fact]
    public void The_engine_does_not_know_the_volumes()
    {
        var songs = Songs();
        var a = Play(songs, clean: false);
        var b = Play(songs, clean: true, music: 0.2f, effects: 0);
        Assert.Equal(a.Writes, b.Writes);
        Assert.Equal(a.Ram, b.Ram);
    }
}

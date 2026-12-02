using YoNoid.Core.Audio;

namespace YoNoid.Core.Tests;

public class ApuTests
{
    private static float[] PulseNote(int period)
    {
        var apu = new Apu();
        apu.Write(0x4015, 0x01);
        apu.Write(0x4017, 0xC0);
        apu.Write(0x4000, 0xBF);   // duty 50%-ish, halt length, constant volume 15
        apu.Write(0x4002, (byte)period);
        apu.Write(0x4003, (byte)(0x08 | period >> 8));
        var samples = new float[44100];
        apu.Render(samples);
        return samples;
    }

    [Fact]
    public void A_pulse_note_sounds_at_the_pitch_its_period_gives()
    {
        // 1789773 Hz / (16 * (253 + 1)) = 440.4 Hz
        var s = PulseNote(253);
        int rises = 0;
        for (int i = 4410; i < s.Length - 1; i++)
            if (s[i] <= 0 && s[i + 1] > 0) rises++;
        double hz = rises / 0.9;
        Assert.InRange(hz, 436, 445);
        Assert.True(s.Skip(4410).Max() > 0.05f);
    }

    [Fact]
    public void Rendering_is_deterministic()
    {
        Assert.Equal(PulseNote(120), PulseNote(120));
    }

    [Fact]
    public void Channels_stay_silent_until_enabled()
    {
        var apu = new Apu();
        apu.Write(0x4000, 0xBF);
        apu.Write(0x4002, 100);
        apu.Write(0x4003, 0x08);
        var s = new float[4410];
        apu.Render(s);
        Assert.All(s, v => Assert.True(Math.Abs(v) < 1e-6f));
    }
}

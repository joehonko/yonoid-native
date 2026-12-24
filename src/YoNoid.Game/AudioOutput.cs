using Microsoft.Xna.Framework.Audio;

namespace YoNoid.Game;

/// <summary>
/// Plays the stereo samples (interleaved) the scene renders, one batch per logic frame, through a streaming sound instance. Keeps the
/// queue short (a few frames, about 50 ms): when it is full the batch is dropped, when it runs dry there is silence.
/// Mute and volume are kept in a small options file outside the repo.
/// </summary>
public sealed class AudioOutput : IDisposable
{
    public const int SampleRate = 44100;
    private const int MaxQueuedBuffers = 4;

    private readonly DynamicSoundEffectInstance _sound = new(SampleRate, AudioChannels.Stereo);
    private readonly string _optionsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "YoNoid", "audio.txt");
    private double _samplesOwed;
    /// <summary>Samples of the fade-in after <see cref="Restart"/> (50 ms) and how far it got.</summary>
    private const int FadeSamples = SampleRate / 20;
    private int _faded = FadeSamples;

    public bool Muted { get; private set; }
    public float Volume { get; private set; } = 0.7f;

    public AudioOutput() => LoadOptions();

    /// <summary>
    /// Sample frames (one left and one right sample each) for the next logic step at <paramref name="stepRate"/> steps per second (44100 / 60.0988 = 733.8 on
    /// average; 735 when locked to a 60 Hz screen, decision 0005). The synth's pitch is per sample, so this only keeps
    /// the music in time with the game. A queue running low or high nudges the size by 0.5% so it neither runs dry nor
    /// drops batches when the screen's real rate differs a little from the measured one.
    /// </summary>
    public int NextBatchSize(double stepRate)
    {
        int pending = _sound.PendingBufferCount;
        double nudge = pending <= 1 ? 1.005 : pending >= MaxQueuedBuffers - 1 ? 0.995 : 1;
        _samplesOwed += SampleRate / stepRate * nudge;
        int n = (int)_samplesOwed;
        _samplesOwed -= n;
        return n;
    }

    /// <summary>True when the queue is full and a batch would only add delay.</summary>
    public bool Backlogged => _sound.PendingBufferCount >= MaxQueuedBuffers;

    public void Submit(ReadOnlySpan<float> samples)
    {
        if (Backlogged) return;
        var bytes = new byte[samples.Length * 2];   // interleaved left, right
        float gain = Muted ? 0f : Volume;
        for (int i = 0; i < samples.Length; i++)
        {
            float fade = _faded < FadeSamples ? _faded / (float)FadeSamples : 1f;
            if ((i & 1) == 1 && _faded < FadeSamples) _faded++;
            int v = (int)Math.Clamp(samples[i] * gain * fade * 32767f, -32768f, 32767f);
            bytes[i * 2] = (byte)v;
            bytes[i * 2 + 1] = (byte)(v >> 8);
        }
        _sound.SubmitBuffer(bytes);
        if (_sound.State != SoundState.Playing && _sound.PendingBufferCount >= 2) _sound.Play();
    }

    /// <summary>After a save state is loaded: the queued sound is dropped and the loaded game's sound fades in (no click from the jump).</summary>
    public void Restart()
    {
        _sound.Stop();
        _faded = 0;
    }

    public void ToggleMute() { Muted = !Muted; SaveOptions(); }

    public void ChangeVolume(float delta)
    {
        Volume = Math.Clamp(Volume + delta, 0f, 1f);
        SaveOptions();
    }

    private void LoadOptions()
    {
        try
        {
            var lines = File.ReadAllLines(_optionsPath);
            Muted = lines[0] == "muted";
            float volume = float.Parse(lines[1], System.Globalization.CultureInfo.InvariantCulture);
            if (!float.IsNaN(volume)) Volume = Math.Clamp(volume, 0f, 1f);   // ("NaN" is a number to Parse and stays one through Clamp and the volume keys: silence for good)
        }
        catch (Exception) { }
    }

    private void SaveOptions()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_optionsPath)!);
            File.WriteAllLines(_optionsPath, [Muted ? "muted" : "on", Volume.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        }
        catch (Exception) { }
    }

    public void Dispose() => _sound.Dispose();
}

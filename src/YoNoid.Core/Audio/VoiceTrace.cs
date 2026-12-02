namespace YoNoid.Core.Audio;

/// <summary>
/// N10c: what <see cref="Apu.RenderVoices"/> records for one batch of samples: each voice's level at the start and
/// every change after it (voice, time in samples from the batch start with the fraction of the sample, change). Voices:
/// 0 pulse 1, 1 pulse 2, 2 triangle, 3 noise, 4 sample level. Reused from batch to batch.
/// </summary>
public sealed class VoiceTrace
{
    public const int Voices = 5;

    private readonly int[] _start = new int[Voices];
    private byte[] _voice = new byte[4096];
    private float[] _at = new float[4096];
    private short[] _change = new short[4096];

    /// <summary>Samples the batch covers.</summary>
    public int Samples { get; private set; }

    /// <summary>Changes recorded in the batch.</summary>
    public int Count { get; private set; }

    public ReadOnlySpan<int> Start => _start;
    public ReadOnlySpan<byte> Voice => _voice.AsSpan(0, Count);
    public ReadOnlySpan<float> At => _at.AsSpan(0, Count);
    public ReadOnlySpan<short> Change => _change.AsSpan(0, Count);

    public void Begin(int samples, ReadOnlySpan<int> levels)
    {
        Samples = samples;
        Count = 0;
        levels.CopyTo(_start);
    }

    public void Add(int voice, float at, int change)
    {
        if (Count == _voice.Length)
        {
            Array.Resize(ref _voice, Count * 2);
            Array.Resize(ref _at, Count * 2);
            Array.Resize(ref _change, Count * 2);
        }
        _voice[Count] = (byte)voice;
        _at[Count] = at;
        _change[Count] = (short)change;
        Count++;
    }
}

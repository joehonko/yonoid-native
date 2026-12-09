namespace YoNoid.Core.Audio;

/// <summary>
/// N10c: the clean sound path. Turns a <see cref="VoiceTrace"/> into interleaved stereo samples: every level change
/// becomes a band-limited step (a windowed-sinc impulse, summed), so high notes lose the aliasing of per-cycle
/// averaging; the voices are mixed linearly (one gain each, so they can be panned), then a gentle high-pass removes
/// the constant offset, an optional low-pass softens the top and an optional small reverb adds room. Deterministic and
/// framework-free. It is presentation only: the window owns it, not the running game, so save states and rewind never
/// copy it. The band-limited steps delay the sound by <see cref="Latency"/> samples (0.4 ms).
/// </summary>
public sealed class CleanMixer
{
    /// <summary>Kernel half width in samples (also the delay).</summary>
    private const int Half = 16;
    private const int Taps = 2 * Half;
    private const int Phases = 64;

    public const int Latency = Half;

    // The usual linear approximation of the console's mix, per level step of each voice (full scale about 0..1).
    private static readonly float[] VoiceGain = [0.00752f, 0.00752f, 0.00851f, 0.00494f, 0.00335f];

    private static readonly float[][] Kernel = BuildKernel(0.45);

    private static float[][] BuildKernel(double cutoff)
    {
        var k = new float[Phases + 1][];
        for (int p = 0; p <= Phases; p++)
        {
            double frac = p / (double)Phases;
            var taps = new double[Taps];
            double sum = 0;
            for (int i = 0; i < Taps; i++)
            {
                double x = i - Half + 1 - frac;   // tap i lands on sample floor(t) - Half + 1 + i
                double sinc = x == 0 ? 1 : Math.Sin(Math.PI * 2 * cutoff * x) / (Math.PI * 2 * cutoff * x);
                double w = (x + Half) / (2.0 * Half);   // Blackman window over -Half..Half
                double window = w <= 0 || w >= 1 ? 0 : 0.42 - 0.5 * Math.Cos(2 * Math.PI * w) + 0.08 * Math.Cos(4 * Math.PI * w);
                taps[i] = sinc * window;
                sum += taps[i];
            }
            k[p] = taps.Select(t => (float)(t / sum)).ToArray();   // each step adds exactly its change
        }
        return k;
    }

    private readonly int _sampleRate;
    private float[] _left = new float[1024 + Taps + 2], _right = new float[1024 + Taps + 2];
    private double _sumL, _sumR;
    private readonly int[] _levels = new int[VoiceTrace.Voices];
    private bool _started;
    private double _hpL, _hpR, _hpInL, _hpInR, _lpL, _lpR;
    private double _hpAlpha = 1, _lpAlpha = 1;
    private readonly float[] _gainL = new float[VoiceTrace.Voices], _gainR = new float[VoiceTrace.Voices];
    private Reverb? _reverb;

    /// <summary>Pan of each voice (-1 left .. 1 right) at full width.</summary>
    public float[] Pan { get; } = [-0.5f, 0.5f, 0f, 0f, 0f];

    /// <summary>Volume of each voice (N21, <see cref="VoiceVolumes"/>); 1 = as the hardware plays it.</summary>
    public float[] Gain { get; } = [1f, 1f, 1f, 1f, 1f];

    /// <summary>Stereo width: 0 = mono (both sides the same), 1 = the pans as set.</summary>
    public float Width { get; set; } = 1f;

    /// <summary>High-pass cut-off in Hz (removes the constant offset; the console's own were 90 and 440 Hz).</summary>
    public double HighPassHz { get; set; } = 20;

    /// <summary>Low-pass cut-off in Hz, 0 = none (the band-limited steps already stop at about 20 kHz).</summary>
    public double LowPassHz { get; set; }

    /// <summary>Reverb share of the output, 0 = off.</summary>
    public float ReverbMix { get; set; }

    /// <summary>Overall gain (1 = loudness of the hardware path, measured on the sample songs).</summary>
    public float Volume { get; set; } = 1f;

    public CleanMixer(int sampleRate = 44100) => _sampleRate = sampleRate;

    /// <summary>
    /// Mixes one batch into <paramref name="stereo"/> (left, right, left, ...: 2 x <see cref="VoiceTrace.Samples"/>
    /// values, about -0.5 to 0.5 at full volume).
    /// </summary>
    public void Mix(VoiceTrace trace, Span<float> stereo)
    {
        int n = trace.Samples;
        if (stereo.Length < 2 * n) throw new ArgumentException("the output holds fewer samples than the trace", nameof(stereo));
        Prepare(n);
        if (!_started)
        {
            // Start from the voices' levels as they are: no step from silence.
            trace.Start.CopyTo(_levels);
            for (int v = 0; v < VoiceTrace.Voices; v++)
            {
                _sumL += _levels[v] * VoiceGain[v] * _gainL[v];
                _sumR += _levels[v] * VoiceGain[v] * _gainR[v];
            }
            _hpInL = _sumL;
            _hpInR = _sumR;
            _started = true;
        }
        else
            for (int v = 0; v < VoiceTrace.Voices; v++)
                if (trace.Start[v] != _levels[v]) AddStep(v, 0, trace.Start[v] - _levels[v]);   // the hardware path ran in between
        var voice = trace.Voice;
        var at = trace.At;
        var change = trace.Change;
        for (int e = 0; e < voice.Length; e++) AddStep(voice[e], at[e], change[e]);
        for (int i = 0; i < n; i++)
        {
            _sumL += _left[i];
            _sumR += _right[i];
            double l = HighPass(_sumL, ref _hpInL, ref _hpL), r = HighPass(_sumR, ref _hpInR, ref _hpR);
            if (_lpAlpha < 1)
            {
                _lpL += _lpAlpha * (l - _lpL);
                _lpR += _lpAlpha * (r - _lpR);
                l = _lpL;
                r = _lpR;
            }
            if (_reverb != null)
            {
                var (wl, wr) = _reverb.Process((float)(l + r) * 0.5f);
                l = l * (1 - ReverbMix * 0.5) + wl * ReverbMix;
                r = r * (1 - ReverbMix * 0.5) + wr * ReverbMix;
            }
            stereo[2 * i] = (float)l * Volume;
            stereo[2 * i + 1] = (float)r * Volume;
        }
        // Keep the tails of the steps near the batch end for the next batch.
        _left.AsSpan(n, Taps + 2).CopyTo(_left);
        _right.AsSpan(n, Taps + 2).CopyTo(_right);
        _left.AsSpan(Taps + 2, n).Clear();
        _right.AsSpan(Taps + 2, n).Clear();
    }

    private double HighPass(double input, ref double previousIn, ref double state)
    {
        state = _hpAlpha * (state + input - previousIn);
        previousIn = input;
        return state;
    }

    private void Prepare(int n)
    {
        if (_left.Length < n + Taps + 2)
        {
            Array.Resize(ref _left, n + Taps + 2);
            Array.Resize(ref _right, n + Taps + 2);
        }
        double dt = 1.0 / _sampleRate;
        double rc = 1.0 / (2 * Math.PI * HighPassHz);
        _hpAlpha = HighPassHz > 0 ? rc / (rc + dt) : 1;
        rc = 1.0 / (2 * Math.PI * Math.Max(LowPassHz, 1));
        _lpAlpha = LowPassHz > 0 ? dt / (rc + dt) : 1;
        float width = Math.Clamp(Width, 0f, 1f);
        for (int v = 0; v < VoiceTrace.Voices; v++)
        {
            // Equal-power pan; centre = 1 on both sides.
            double angle = (Math.Clamp(Pan[v] * width, -1f, 1f) + 1) * Math.PI / 4;
            float l = (float)(Math.Cos(angle) * Math.Sqrt(2)) * Gain[v], r = (float)(Math.Sin(angle) * Math.Sqrt(2)) * Gain[v];
            if (_started && (l != _gainL[v] || r != _gainR[v]))
            {
                // A change of pan or volume moves the voice's present level: a band-limited step, like any other.
                float level = _levels[v] * VoiceGain[v];
                AddStep(0, level * (l - _gainL[v]), level * (r - _gainR[v]));
            }
            _gainL[v] = l;
            _gainR[v] = r;
        }
        if (ReverbMix > 0) _reverb ??= new Reverb(_sampleRate);
        else _reverb = null;
    }

    private void AddStep(int voice, float at, int change)
    {
        _levels[voice] += change;
        float d = change * VoiceGain[voice];
        AddStep(at, d * _gainL[voice], d * _gainR[voice]);
    }

    private void AddStep(float at, float dl, float dr)
    {
        int whole = (int)at;
        float frac = at - whole;
        var taps = Kernel[(int)(frac * Phases + 0.5f)];
        int b = whole + 1;   // buffer index of tap 0: sample whole - Half + 1, delayed by Half
        for (int k = 0; k < Taps; k++)
        {
            _left[b + k] += dl * taps[k];
            _right[b + k] += dr * taps[k];
        }
    }

    /// <summary>A small room: four damped comb filters and two all-pass filters per side (after Freeverb), short tail.</summary>
    private sealed class Reverb
    {
        private readonly Comb[] _combsL, _combsR;
        private readonly AllPass[] _passL, _passR;

        public Reverb(int sampleRate)
        {
            double s = sampleRate / 44100.0;
            int[] combs = [1116, 1188, 1277, 1356];
            int[] passes = [556, 441];
            const int spread = 23;
            _combsL = combs.Select(c => new Comb((int)(c * s))).ToArray();
            _combsR = combs.Select(c => new Comb((int)((c + spread) * s))).ToArray();
            _passL = passes.Select(p => new AllPass((int)(p * s))).ToArray();
            _passR = passes.Select(p => new AllPass((int)((p + spread) * s))).ToArray();
        }

        public (float, float) Process(float input)
        {
            float x = input * 0.25f, l = 0, r = 0;
            foreach (var c in _combsL) l += c.Process(x);
            foreach (var c in _combsR) r += c.Process(x);
            foreach (var p in _passL) l = p.Process(l);
            foreach (var p in _passR) r = p.Process(r);
            return (l, r);
        }

        private sealed class Comb(int length)
        {
            private readonly float[] _buffer = new float[length];
            private int _at;
            private float _store;

            public float Process(float input)
            {
                float output = _buffer[_at];
                _store = output * 0.7f + _store * 0.3f;   // damping
                _buffer[_at] = input + _store * 0.72f;    // room size (feedback)
                if (++_at == _buffer.Length) _at = 0;
                return output;
            }
        }

        private sealed class AllPass(int length)
        {
            private readonly float[] _buffer = new float[length];
            private int _at;

            public float Process(float input)
            {
                float stored = _buffer[_at];
                _buffer[_at] = input + stored * 0.5f;
                if (++_at == _buffer.Length) _at = 0;
                return stored - input;
            }
        }
    }
}

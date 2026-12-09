namespace YoNoid.Core.Audio;

/// <summary>
/// A model of the console's sound hardware (two pulse channels, triangle, noise, and the sample channel's output level),
/// fed with register writes and rendering mono samples. Written from the published behaviour of the 2A03; no framework
/// dependency and fully deterministic. The clock is the NTSC CPU clock; <see cref="Render"/> advances it as many cycles
/// as the requested samples take, so a caller that renders about 44100 / 60.0988 samples per game frame stays in step.
/// <see cref="RenderVoices"/> (N10c) advances it the same way for the clean path.
/// </summary>
public sealed class Apu
{
    /// <summary>NTSC CPU clock in Hz.</summary>
    public const double CpuClock = 1789772.7272727;

    private static readonly byte[] LengthTable =
    [
        10, 254, 20, 2, 40, 4, 80, 6, 160, 8, 60, 10, 14, 12, 26, 14,
        12, 16, 24, 18, 48, 20, 96, 22, 192, 24, 72, 26, 16, 28, 32, 30,
    ];

    private static readonly ushort[] NoisePeriods = [4, 8, 16, 32, 64, 96, 128, 160, 202, 254, 380, 508, 762, 1016, 2034, 4068];

    private static readonly byte[][] DutySequences =
    [
        [0, 1, 0, 0, 0, 0, 0, 0],
        [0, 1, 1, 0, 0, 0, 0, 0],
        [0, 1, 1, 1, 1, 0, 0, 0],
        [1, 0, 0, 1, 1, 1, 1, 1],
    ];

    private static readonly byte[] TriangleSequence =
    [
        15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0,
        0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
    ];

    // The console's non-linear mixer: one table for the two pulse channels, one for triangle, noise and sample level.
    private static readonly float[] PulseMix = BuildPulseMix();
    private static readonly float[] TndMix = BuildTndMix();

    private static float[] BuildPulseMix()
    {
        var t = new float[31];
        for (int i = 1; i < t.Length; i++) t[i] = (float)(95.52 / (8128.0 / i + 100));
        return t;
    }

    private static float[] BuildTndMix()
    {
        var t = new float[3 * 15 + 2 * 15 + 127 + 1];
        for (int i = 1; i < t.Length; i++) t[i] = (float)(163.67 / (24329.0 / i + 100));
        return t;
    }

    private sealed class Envelope
    {
        public bool Start, Loop, Constant;
        public int Period, Divider, Decay;

        public void Clock()
        {
            if (Start)
            {
                Start = false;
                Decay = 15;
                Divider = Period;
            }
            else if (Divider == 0)
            {
                Divider = Period;
                if (Decay > 0) Decay--;
                else if (Loop) Decay = 15;
            }
            else Divider--;
        }

        public int Volume => Constant ? Period : Decay;
    }

    private sealed class Pulse(bool firstChannel)
    {
        public bool Enabled;
        public readonly Envelope Env = new();
        public int Duty, Timer, TimerPeriod, Phase, Length;
        public bool Halt;
        public bool SweepEnabled, SweepNegate, SweepReload;
        public int SweepPeriod, SweepShift, SweepDivider;

        public void WriteControl(int v)
        {
            Duty = v >> 6;
            Halt = (v & 0x20) != 0;
            Env.Loop = Halt;
            Env.Constant = (v & 0x10) != 0;
            Env.Period = v & 0x0F;
        }

        public void WriteSweep(int v)
        {
            SweepEnabled = (v & 0x80) != 0;
            SweepPeriod = (v >> 4) & 7;
            SweepNegate = (v & 8) != 0;
            SweepShift = v & 7;
            SweepReload = true;
        }

        public void WriteLow(int v) => TimerPeriod = (TimerPeriod & 0x700) | v;

        public void WriteHigh(int v)
        {
            TimerPeriod = (TimerPeriod & 0xFF) | (v & 7) << 8;
            if (Enabled) Length = LengthTable[v >> 3];
            Phase = 0;
            Env.Start = true;
        }

        private int Target()
        {
            int change = TimerPeriod >> SweepShift;
            if (SweepNegate) return TimerPeriod - change - (firstChannel ? 1 : 0);
            return TimerPeriod + change;
        }

        private bool Muted => TimerPeriod < 8 || Target() > 0x7FF;

        public void ClockTimer()
        {
            if (Timer == 0)
            {
                Timer = TimerPeriod;
                Phase = (Phase + 1) & 7;
            }
            else Timer--;
        }

        public void ClockHalf()
        {
            if (!Halt && Length > 0) Length--;
            if (SweepDivider == 0 && SweepEnabled && SweepShift != 0 && !Muted) TimerPeriod = Target();
            if (SweepDivider == 0 || SweepReload)
            {
                SweepDivider = SweepPeriod;
                SweepReload = false;
            }
            else SweepDivider--;
        }

        public int Output => Length == 0 || Muted || DutySequences[Duty][Phase] == 0 ? 0 : Env.Volume;
    }

    private readonly Pulse _pulse1 = new(true), _pulse2 = new(false);

    // Triangle.
    private bool _triEnabled, _triControl, _triReload;
    private int _triReloadValue, _triLinear, _triTimer, _triPeriod, _triPhase, _triLength;

    // Noise.
    private bool _noiseEnabled, _noiseHalt, _noiseShort;
    private readonly Envelope _noiseEnv = new();
    private int _noiseTimer, _noisePeriod = 4, _noiseLength, _noiseShift = 1;

    // Sample channel: only its output level (direct load) matters here.
    private int _dmcLevel;

    // Frame counter.
    private bool _fiveStep = true;
    private int _frameCycle;
    private bool _oddCycle;

    // Output.
    private double _cycleFraction;
    private readonly double _cyclesPerSample;
    private double _hp1, _hp2, _lp, _prevIn, _prevHp1;
    private readonly double _hp1Alpha, _hp2Alpha, _lpAlpha;

    /// <summary>Volume of the whole mix (1 = the hardware level).</summary>
    public float Volume { get; set; } = 1f;

    public Apu(int sampleRate = 44100)
    {
        _cyclesPerSample = CpuClock / sampleRate;
        // The console's output stage: two high-pass filters (about 90 Hz and 440 Hz) and a low-pass filter (about 14 kHz).
        _hp1Alpha = HighPassAlpha(90, sampleRate);
        _hp2Alpha = HighPassAlpha(440, sampleRate);
        _lpAlpha = LowPassAlpha(14000, sampleRate);
    }

    private static double HighPassAlpha(double cutoff, int rate)
    {
        double rc = 1.0 / (2 * Math.PI * cutoff), dt = 1.0 / rate;
        return rc / (rc + dt);
    }

    private static double LowPassAlpha(double cutoff, int rate)
    {
        double rc = 1.0 / (2 * Math.PI * cutoff), dt = 1.0 / rate;
        return dt / (rc + dt);
    }

    /// <summary>A write to $4000-$4017 (other addresses are ignored).</summary>
    public void Write(int address, byte value)
    {
        switch (address)
        {
            case 0x4000: _pulse1.WriteControl(value); break;
            case 0x4001: _pulse1.WriteSweep(value); break;
            case 0x4002: _pulse1.WriteLow(value); break;
            case 0x4003: _pulse1.WriteHigh(value); break;
            case 0x4004: _pulse2.WriteControl(value); break;
            case 0x4005: _pulse2.WriteSweep(value); break;
            case 0x4006: _pulse2.WriteLow(value); break;
            case 0x4007: _pulse2.WriteHigh(value); break;
            case 0x4008:
                _triControl = (value & 0x80) != 0;
                _triReloadValue = value & 0x7F;
                break;
            case 0x400A: _triPeriod = (_triPeriod & 0x700) | value; break;
            case 0x400B:
                _triPeriod = (_triPeriod & 0xFF) | (value & 7) << 8;
                if (_triEnabled) _triLength = LengthTable[value >> 3];
                _triReload = true;
                break;
            case 0x400C:
                _noiseHalt = (value & 0x20) != 0;
                _noiseEnv.Loop = _noiseHalt;
                _noiseEnv.Constant = (value & 0x10) != 0;
                _noiseEnv.Period = value & 0x0F;
                break;
            case 0x400E:
                _noiseShort = (value & 0x80) != 0;
                _noisePeriod = NoisePeriods[value & 0x0F];
                break;
            case 0x400F:
                if (_noiseEnabled) _noiseLength = LengthTable[value >> 3];
                _noiseEnv.Start = true;
                break;
            case 0x4011: _dmcLevel = value & 0x7F; break;
            case 0x4015:
                _pulse1.Enabled = (value & 1) != 0;
                _pulse2.Enabled = (value & 2) != 0;
                _triEnabled = (value & 4) != 0;
                _noiseEnabled = (value & 8) != 0;
                if (!_pulse1.Enabled) _pulse1.Length = 0;
                if (!_pulse2.Enabled) _pulse2.Length = 0;
                if (!_triEnabled) _triLength = 0;
                if (!_noiseEnabled) _noiseLength = 0;
                break;
            case 0x4017:
                _fiveStep = (value & 0x80) != 0;
                _frameCycle = 0;
                if (_fiveStep)
                {
                    ClockQuarter();
                    ClockHalf();
                }
                break;
        }
    }

    private void ClockQuarter()
    {
        _pulse1.Env.Clock();
        _pulse2.Env.Clock();
        _noiseEnv.Clock();
        if (_triReload) _triLinear = _triReloadValue;
        else if (_triLinear > 0) _triLinear--;
        if (!_triControl) _triReload = false;
    }

    private void ClockHalf()
    {
        _pulse1.ClockHalf();
        _pulse2.ClockHalf();
        if (!_triControl && _triLength > 0) _triLength--;
        if (!_noiseHalt && _noiseLength > 0) _noiseLength--;
    }

    private void TickFrameCounter()
    {
        _frameCycle++;
        if (_fiveStep)
        {
            switch (_frameCycle)
            {
                case 7457: ClockQuarter(); break;
                case 14913: ClockQuarter(); ClockHalf(); break;
                case 22371: ClockQuarter(); break;
                case 37281: ClockQuarter(); ClockHalf(); _frameCycle = 0; break;
            }
        }
        else
        {
            switch (_frameCycle)
            {
                case 7457: ClockQuarter(); break;
                case 14913: ClockQuarter(); ClockHalf(); break;
                case 22371: ClockQuarter(); break;
                case 29829: ClockQuarter(); ClockHalf(); _frameCycle = 0; break;
            }
        }
    }

    private void TickCpuCycle()
    {
        TickFrameCounter();
        if (_oddCycle)
        {
            _pulse1.ClockTimer();
            _pulse2.ClockTimer();
        }
        _oddCycle = !_oddCycle;
        if (_triTimer == 0)
        {
            _triTimer = _triPeriod;
            if (_triLength > 0 && _triLinear > 0) _triPhase = (_triPhase + 1) & 31;
        }
        else _triTimer--;
        if (_noiseTimer == 0)
        {
            _noiseTimer = _noisePeriod - 1;
            int feedback = (_noiseShift & 1) ^ ((_noiseShift >> (_noiseShort ? 6 : 1)) & 1);
            _noiseShift = (_noiseShift >> 1) | feedback << 14;
        }
        else _noiseTimer--;
    }

    private int TriangleLevel => _triPeriod < 2 ? 0 : TriangleSequence[_triPhase];   // periods 0 and 1 are ultrasonic: silent

    private int NoiseLevel => _noiseLength == 0 || (_noiseShift & 1) != 0 ? 0 : _noiseEnv.Volume;

    private float Mix() => PulseMix[_pulse1.Output + _pulse2.Output] + TndMix[3 * TriangleLevel + 2 * NoiseLevel + _dmcLevel];

    /// <summary>
    /// N10c: advances the hardware exactly as <see cref="Render"/> would for <paramref name="samples"/> samples, but
    /// records each voice's level and where it changes (in samples, with the fraction of the sample) in
    /// <paramref name="trace"/> instead of mixing, for <see cref="CleanMixer"/>.
    /// </summary>
    public void RenderVoices(int samples, VoiceTrace trace)
    {
        Span<int> levels = stackalloc int[VoiceTrace.Voices];
        ReadLevels(levels);
        trace.Begin(samples, levels);
        for (int i = 0; i < samples; i++)
        {
            _cycleFraction += _cyclesPerSample;
            int cycles = (int)_cycleFraction;
            _cycleFraction -= cycles;
            float step = 1f / cycles;
            for (int c = 0; c < cycles; c++)
            {
                TickCpuCycle();
                int p1 = _pulse1.Output, p2 = _pulse2.Output, tri = TriangleLevel, noise = NoiseLevel;
                float at = i + (c + 1) * step;
                if (p1 != levels[0]) { trace.Add(0, at, p1 - levels[0]); levels[0] = p1; }
                if (p2 != levels[1]) { trace.Add(1, at, p2 - levels[1]); levels[1] = p2; }
                if (tri != levels[2]) { trace.Add(2, at, tri - levels[2]); levels[2] = tri; }
                if (noise != levels[3]) { trace.Add(3, at, noise - levels[3]); levels[3] = noise; }
                if (_dmcLevel != levels[4]) { trace.Add(4, at, _dmcLevel - levels[4]); levels[4] = _dmcLevel; }
            }
        }
    }

    private void ReadLevels(Span<int> levels)
    {
        levels[0] = _pulse1.Output;
        levels[1] = _pulse2.Output;
        levels[2] = TriangleLevel;
        levels[3] = NoiseLevel;
        levels[4] = _dmcLevel;
    }

    /// <summary>Renders mono samples (about -0.5 to 0.5 at full volume), advancing the hardware clock to match.</summary>
    public void Render(Span<float> samples)
    {
        for (int i = 0; i < samples.Length; i++)
        {
            _cycleFraction += _cyclesPerSample;
            int cycles = (int)_cycleFraction;
            _cycleFraction -= cycles;
            double sum = 0;
            for (int c = 0; c < cycles; c++)
            {
                TickCpuCycle();
                sum += Mix();
            }
            samples[i] = Filter(sum / cycles) * Volume;
        }
    }

    /// <summary>
    /// N21: as <see cref="Render(Span{float})"/>, with each voice's level scaled by its gain (<see cref="VoiceVolumes"/>)
    /// before the console's mix. The mix is the formula the tables are made from, so levels between the steps work.
    /// </summary>
    public void Render(Span<float> samples, ReadOnlySpan<float> gains)
    {
        float g1 = gains[0], g2 = gains[1], triangle = 3 * gains[2], noise = 2 * gains[3], dmc = gains[4];
        for (int i = 0; i < samples.Length; i++)
        {
            _cycleFraction += _cyclesPerSample;
            int cycles = (int)_cycleFraction;
            _cycleFraction -= cycles;
            double sum = 0;
            for (int c = 0; c < cycles; c++)
            {
                TickCpuCycle();
                double pulse = g1 * _pulse1.Output + g2 * _pulse2.Output;
                double rest = triangle * TriangleLevel + noise * NoiseLevel + dmc * _dmcLevel;
                // 95.52 / (8128 / n + 100) and 163.67 / (24329 / n + 100), written so that 0 needs no special case
                sum += 95.52 * pulse / (8128.0 + 100 * pulse) + 163.67 * rest / (24329.0 + 100 * rest);
            }
            samples[i] = Filter(sum / cycles) * Volume;
        }
    }

    private float Filter(double input)
    {
        double hp1 = _hp1Alpha * (_hp1 + input - _prevIn);
        _prevIn = input;
        double hp2 = _hp2Alpha * (_hp2 + hp1 - _prevHp1);
        _prevHp1 = hp1;
        _hp1 = hp1;
        _hp2 = hp2;
        _lp += _lpAlpha * (hp2 - _lp);
        return (float)_lp;
    }
}

namespace LedBeat.Audio;

public sealed class SimulationSettings
{
    public int ModeIndex { get; set; } // 0 = Blink, 1 = Pulse
    public int IdleDuty { get; set; }
    public int MaxDuty { get; set; } = BrightnessModel.DefaultDutyLimit;
    public int FadeMs { get; set; } = 250;
    public int MinIntervalMs { get; set; } = 120;
    public int SensitivityX10 { get; set; } = 18;
    public int DutyLimit { get; set; } = BrightnessModel.DefaultDutyLimit;
}

/// <summary>
/// Hardware-free synthetic beat source. Generates 120 BPM bass kicks in memory and feeds
/// them through the same BeatDetector and brightness math as real audio. It never opens an
/// audio device, records system audio, or touches the EC/service.
/// </summary>
public sealed class SimulationEngine
{
    public const int SampleRate = 48000;
    public const int Bpm = 120;
    public const int BeatPeriodMs = 500;
    public const int BeatsPerPhrase = 8;
    public const int LeadInMs = 500;
    public const int BurstMs = BeatsPerPhrase * BeatPeriodMs; // 4000 ms
    public const int SilenceMs = 2000;
    public const int PhraseMs = BurstMs + SilenceMs; // 6000 ms
    public const int StepMs = 20;

    private readonly BeatDetector _detector;
    private readonly float[] _buffer = new float[SampleRate / 1000 * StepMs + 16];
    private readonly List<long> _beatTimes = new();
    private long _sampleIndex;
    private long _timeMs;
    private long _beatStartMs = long.MinValue;
    private long _lastPulseMs;
    private double _pulseEnv;
    private float _level;
    private int _minDutySeen = int.MaxValue;
    private int _maxDutySeen;

    public SimulationSettings Settings { get; } = new();
    public int Duty { get; private set; }
    public int BeatCount { get; private set; }
    public long TimeMs => _timeMs;
    public long LastBeatTimeMs => _beatStartMs;
    public float Level => _level;
    public double PulseEnvelope => _pulseEnv;
    public int MinDutySeen => _minDutySeen == int.MaxValue ? 0 : _minDutySeen;
    public int MaxDutySeen => _maxDutySeen;
    public IReadOnlyList<long> BeatTimesMs => _beatTimes;

    public event Action<long> BeatDetected;

    public SimulationEngine(int dutyLimit = BrightnessModel.DefaultDutyLimit)
    {
        Settings.DutyLimit = Math.Clamp(dutyLimit, 0, BrightnessModel.DefaultDutyLimit);
        Settings.MaxDuty = Math.Min(Settings.MaxDuty, Settings.DutyLimit);
        _detector = new BeatDetector(SampleRate)
        {
            Sensitivity = Settings.SensitivityX10 / 10.0,
            MinIntervalMs = Settings.MinIntervalMs
        };
    }

    public void Reset()
    {
        _detector.Reset();
        _sampleIndex = 0;
        _timeMs = 0;
        _beatStartMs = long.MinValue;
        _lastPulseMs = 0;
        _pulseEnv = 0;
        _level = 0;
        Duty = 0;
        BeatCount = 0;
        _minDutySeen = int.MaxValue;
        _maxDutySeen = 0;
        _beatTimes.Clear();
    }

    public void Advance(int elapsedMs)
    {
        if (elapsedMs <= 0) return;
        elapsedMs = Math.Min(elapsedMs, 250);
        while (elapsedMs > 0)
        {
            int step = Math.Min(elapsedMs, StepMs);
            AdvanceStep(step);
            elapsedMs -= step;
        }
    }

    private void AdvanceStep(int stepMs)
    {
        long nextTime = _timeMs + stepMs;
        long targetSample = nextTime * SampleRate / 1000;
        int count = (int)(targetSample - _sampleIndex);
        if (count <= 0) { _timeMs = nextTime; return; }
        if (count > _buffer.Length) count = _buffer.Length;

        GenerateSamples(_buffer, count, _sampleIndex);
        _sampleIndex += count;
        _timeMs = nextTime;

        _detector.Sensitivity = Settings.SensitivityX10 / 10.0;
        _detector.MinIntervalMs = Math.Clamp(Settings.MinIntervalMs, 1, 2000);
        var beats = _detector.Process(_buffer, count);
        if (beats.Count > 0)
        {
            _beatStartMs = _timeMs;
            BeatCount++;
            _beatTimes.Add(_timeMs);
            if (_beatTimes.Count > 128) _beatTimes.RemoveAt(0);
            BeatDetected?.Invoke(_timeMs);
        }

        _level = _detector.Level;
        int limit = Math.Clamp(Settings.DutyLimit, 0, BrightnessModel.DefaultDutyLimit);
        if (Settings.ModeIndex == 1)
        {
            double dt = _lastPulseMs == 0 ? 0.01 : Math.Clamp((_timeMs - _lastPulseMs) / 1000.0, 0.002, 0.1);
            _lastPulseMs = _timeMs;
            Duty = BrightnessModel.PulseDuty(ref _pulseEnv, _level, dt, Settings.MaxDuty, limit);
        }
        else
        {
            _lastPulseMs = _timeMs;
            Duty = BrightnessModel.BlinkDuty(_timeMs, _beatStartMs, Settings.IdleDuty, Settings.MaxDuty, Settings.FadeMs, limit);
        }

        if (Duty < _minDutySeen) _minDutySeen = Duty;
        if (Duty > _maxDutySeen) _maxDutySeen = Duty;
    }

    private static void GenerateSamples(float[] buffer, int count, long startSample)
    {
        const int sr = SampleRate;
        const long leadInSamples = sr * LeadInMs / 1000;
        const long beatPeriodSamples = sr * BeatPeriodMs / 1000;
        const long burstSamples = beatPeriodSamples * BeatsPerPhrase;
        const long phraseSamples = sr * PhraseMs / 1000;

        for (int i = 0; i < count; i++)
        {
            long sample = startSample + i;
            long phaseInPhrase = sample % phraseSamples;
            if (phaseInPhrase < leadInSamples || phaseInPhrase >= leadInSamples + burstSamples)
            {
                buffer[i] = 0f;
                continue;
            }

            long relativeSample = phaseInPhrase - leadInSamples;
            long phaseSamples = relativeSample % beatPeriodSamples;
            double phase = phaseSamples / (double)sr;
            double sampleTime = sample / (double)sr;
            double kick = 0;
            if (phase < 0.12)
            {
                double env = Math.Exp(-phase / 0.035);
                double freq = 55.0 + 60.0 * Math.Exp(-phase / 0.025);
                kick = 0.65 * env * Math.Sin(2.0 * Math.PI * freq * phase);
            }
            double tailFade = Math.Clamp((burstSamples - 1 - relativeSample) / (0.08 * sr), 0.0, 1.0);
            double bassBed = 0.45 * tailFade * Math.Sin(2.0 * Math.PI * 70.0 * sampleTime);
            buffer[i] = (float)(kick + bassBed);
        }
    }
}

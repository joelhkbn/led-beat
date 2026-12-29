namespace LedBeat.Audio;

/// <summary>
/// Low-latency bass onset detector using FFT spectral flux in the 35-170 Hz band.
/// Fires beat events on sharp bass attacks and provides a smoothed bass level for pulse mode.
/// </summary>
public sealed class BeatDetector
{
    private readonly int _sampleRate;
    private readonly int _fftSize;
    private readonly int _hopSize;
    private readonly double _hopSeconds;
    private readonly double[] _hann;
    private readonly double[] _window;
    private int _windowCount;
    private readonly double[] _re;
    private readonly double[] _im;
    private readonly int[] _bitRev;
    private readonly double[] _rootsRe;
    private readonly double[] _rootsIm;
    private readonly int _binLow;
    private readonly int _binHigh;
    private readonly int _binCount;
    private readonly double[] _prevMag;
    private readonly List<float> _beats = new();

    private bool _initialized;
    private double _time;
    private double _fluxAvg;
    private double _prevFlux;
    private bool _armed = true;
    private double _lastBeatTime = -10;
    private double _peakEnergy = 1e-7;
    private double _smoothLevel;
    private float _level;

    public double Sensitivity { get; set; } = 1.8;
    public double MinIntervalMs { get; set; } = 120;
    public double MinFlux { get; set; } = 0.08;
    public float Level => _level;
    public double CurrentFlux { get; private set; }

    public BeatDetector(int sampleRate)
    {
        if (sampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        _sampleRate = sampleRate;

        _fftSize = 1;
        while (_fftSize < sampleRate * 0.021) _fftSize <<= 1;
        _hopSize = Math.Max(1, sampleRate / 200);
        _hopSeconds = (double)_hopSize / sampleRate;

        _hann = new double[_fftSize];
        for (int i = 0; i < _fftSize; i++)
            _hann[i] = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / _fftSize));

        _window = new double[_fftSize];
        _re = new double[_fftSize];
        _im = new double[_fftSize];

        int levels = 0;
        while ((1 << levels) < _fftSize) levels++;
        _bitRev = new int[_fftSize];
        for (int i = 0; i < _fftSize; i++)
        {
            int x = i, r = 0;
            for (int b = 0; b < levels; b++)
            {
                r = (r << 1) | (x & 1);
                x >>= 1;
            }
            _bitRev[i] = r;
        }

        _rootsRe = new double[_fftSize / 2];
        _rootsIm = new double[_fftSize / 2];
        for (int k = 0; k < _fftSize / 2; k++)
        {
            double ang = -2.0 * Math.PI * k / _fftSize;
            _rootsRe[k] = Math.Cos(ang);
            _rootsIm[k] = Math.Sin(ang);
        }

        _binLow = Math.Max(1, (int)Math.Ceiling(35.0 * _fftSize / sampleRate));
        _binHigh = Math.Min(_fftSize / 2 - 1, (int)Math.Floor(170.0 * _fftSize / sampleRate));
        if (_binHigh < _binLow) _binHigh = _binLow;
        _binCount = _binHigh - _binLow + 1;
        _prevMag = new double[_binCount];
    }

    public void Reset()
    {
        _windowCount = 0;
        Array.Clear(_window, 0, _window.Length);
        Array.Clear(_prevMag, 0, _prevMag.Length);
        _beats.Clear();
        _initialized = false;
        _time = 0;
        _fluxAvg = 0;
        _prevFlux = 0;
        _armed = true;
        _lastBeatTime = -10;
        _peakEnergy = 1e-7;
        _smoothLevel = 0;
        _level = 0;
        CurrentFlux = 0;
    }

    public IReadOnlyList<float> Process(float[] samples, int count)
    {
        _beats.Clear();
        int offset = 0;
        while (offset < count)
        {
            int need = _fftSize - _windowCount;
            int take = Math.Min(need, count - offset);
            for (int i = 0; i < take; i++)
                _window[_windowCount + i] = samples[offset + i];
            _windowCount += take;
            offset += take;

            if (_windowCount == _fftSize)
            {
                AnalyzeFrame();
                int keep = _fftSize - _hopSize;
                Array.Copy(_window, _hopSize, _window, 0, keep);
                _windowCount = keep;
            }
        }
        return _beats;
    }

    private void AnalyzeFrame()
    {
        for (int i = 0; i < _fftSize; i++)
        {
            _re[i] = _window[i] * _hann[i];
            _im[i] = 0;
        }

        Fft();

        double scale = 2.0 / _fftSize;
        double flux = 0;
        double energy = 0;
        for (int k = 0; k < _binCount; k++)
        {
            int bin = _binLow + k;
            double mag = Math.Sqrt(_re[bin] * _re[bin] + _im[bin] * _im[bin]) * scale;
            double m = Math.Log(1.0 + 20.0 * mag);
            double d = m - _prevMag[k];
            if (d > 0) flux += d;
            _prevMag[k] = m;
            energy += mag * mag;
        }

        _time += _hopSeconds;
        CurrentFlux = flux;

        if (!_initialized)
        {
            _initialized = true;
            _fluxAvg = flux;
            _prevFlux = flux;
            _peakEnergy = Math.Max(energy, 1e-7);
            return;
        }

        double baseline = Math.Max(_fluxAvg, 0.02);
        double threshold = baseline * Sensitivity;
        bool rising = flux > _prevFlux * 1.05;
        bool loud = flux > threshold && flux > MinFlux;
        bool intervalOk = (_time - _lastBeatTime) * 1000.0 >= MinIntervalMs;

        if (_armed && loud && rising && intervalOk)
        {
            double ratio = flux / Math.Max(threshold, 1e-6);
            float strength = (float)Math.Clamp(0.4 + (ratio - 1.0) * 0.6, 0.3, 1.0);
            _beats.Add(strength);
            _armed = false;
            _lastBeatTime = _time;
        }
        else if (!_armed)
        {
            bool dropped = flux < baseline * 1.05;
            bool cooled = (_time - _lastBeatTime) > 0.16 && flux < _prevFlux * 0.92;
            if (dropped || cooled) _armed = true;
        }

        double alphaSlow = 1.0 - Math.Exp(-_hopSeconds / 0.7);
        _fluxAvg += (flux - _fluxAvg) * alphaSlow;
        _prevFlux = flux;

        double decay = Math.Exp(-_hopSeconds / 1.0);
        _peakEnergy = Math.Max(energy, _peakEnergy * decay);
        if (_peakEnergy < 1e-7) _peakEnergy = 1e-7;
        double norm = Math.Clamp(energy / _peakEnergy, 0.0, 1.0);
        double alphaLevel = 1.0 - Math.Exp(-_hopSeconds / 0.04);
        _smoothLevel += (norm - _smoothLevel) * alphaLevel;
        _level = (float)Math.Clamp(_smoothLevel, 0.0, 1.0);
    }

    private void Fft()
    {
        int n = _fftSize;
        for (int i = 0; i < n; i++)
        {
            int j = _bitRev[i];
            if (j > i)
            {
                (_re[i], _re[j]) = (_re[j], _re[i]);
                (_im[i], _im[j]) = (_im[j], _im[i]);
            }
        }

        for (int len = 2; len <= n; len <<= 1)
        {
            int half = len >> 1;
            int step = n / len;
            for (int i = 0; i < n; i += len)
            {
                for (int j = 0; j < half; j++)
                {
                    double wr = _rootsRe[j * step];
                    double wi = _rootsIm[j * step];
                    int u = i + j;
                    int v = u + half;
                    double tr = _re[v] * wr - _im[v] * wi;
                    double ti = _re[v] * wi + _im[v] * wr;
                    _re[v] = _re[u] - tr;
                    _im[v] = _im[u] - ti;
                    _re[u] += tr;
                    _im[u] += ti;
                }
            }
        }
    }
}

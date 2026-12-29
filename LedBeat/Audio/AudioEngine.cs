using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace LedBeat.Audio;

public sealed class AudioDeviceItem
{
    public MMDevice Device { get; init; }
    public bool Loopback { get; init; }
    public string DisplayName { get; init; }

    public override string ToString() => DisplayName;
}

public sealed class AudioEngine : IDisposable
{
    private readonly IWaveIn _capture;
    private readonly WaveFormat _format;
    private readonly int _bytesPerSample;
    private readonly int _channels;
    private readonly bool _isFloat;
    private float[] _mono = Array.Empty<float>();
    private bool _running;
    private bool _disposed;

    public event Action<float[], int> MonoSamples;
    public event Action<string> Error;

    public int SampleRate => _format.SampleRate;
    public int Channels => _format.Channels;

    private const int BufferMilliseconds = 20;

    private sealed class LowLatencyWasapiCapture : WasapiCapture
    {
        private readonly bool _loopback;

        public LowLatencyWasapiCapture(MMDevice device, bool loopback, int bufferMs)
            : base(device, false, bufferMs)
        {
            _loopback = loopback;
        }

        protected override AudioClientStreamFlags GetAudioClientStreamFlags()
        {
            var flags = base.GetAudioClientStreamFlags();
            if (_loopback) flags |= AudioClientStreamFlags.Loopback;
            return flags;
        }
    }

    public AudioEngine(MMDevice device, bool loopback)
    {
        _capture = new LowLatencyWasapiCapture(device, loopback, BufferMilliseconds);
        _format = _capture.WaveFormat;
        _bytesPerSample = _format.BitsPerSample / 8;
        _channels = _format.Channels;
        _isFloat = _format.Encoding == WaveFormatEncoding.IeeeFloat ||
                   (_format.Encoding == WaveFormatEncoding.Extensible && _format.BitsPerSample == 32);
        _capture.DataAvailable += OnDataAvailable;
        _capture.RecordingStopped += OnRecordingStopped;
    }

    public static List<AudioDeviceItem> EnumerateDevices()
    {
        var result = new List<AudioDeviceItem>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            foreach (var dev in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                result.Add(new AudioDeviceItem
                {
                    Device = dev,
                    Loopback = true,
                    DisplayName = $"Audio Sistem (Loopback) — {dev.FriendlyName}"
                });
            }
            foreach (var dev in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                result.Add(new AudioDeviceItem
                {
                    Device = dev,
                    Loopback = false,
                    DisplayName = $"Mikrofon — {dev.FriendlyName}"
                });
            }
        }
        catch
        {
            // no audio endpoints or audio service unavailable
        }
        return result;
    }

    public void Start()
    {
        if (_running || _disposed) return;
        _running = true;
        _capture.StartRecording();
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        try { _capture.StopRecording(); } catch { }
    }

    private void OnDataAvailable(object sender, WaveInEventArgs e)
    {
        if (!_running || e.BytesRecorded <= 0) return;
        try
        {
            int frameSize = _bytesPerSample * _channels;
            if (frameSize <= 0) return;
            int frames = e.BytesRecorded / frameSize;
            if (frames <= 0) return;
            if (_mono.Length < frames) _mono = new float[frames];

            var buffer = e.Buffer;
            for (int i = 0; i < frames; i++)
            {
                float sum = 0;
                int baseOffset = i * frameSize;
                for (int ch = 0; ch < _channels; ch++)
                {
                    int off = baseOffset + ch * _bytesPerSample;
                    sum += ReadSample(buffer, off);
                }
                _mono[i] = sum / _channels;
            }
            MonoSamples?.Invoke(_mono, frames);
        }
        catch (Exception ex)
        {
            Error?.Invoke(ex.Message);
        }
    }

    private float ReadSample(byte[] buffer, int offset)
    {
        if (_isFloat)
        {
            return BitConverter.ToSingle(buffer, offset);
        }
        switch (_bytesPerSample)
        {
            case 2:
                return BitConverter.ToInt16(buffer, offset) / 32768f;
            case 3:
                int v = buffer[offset] | (buffer[offset + 1] << 8) | ((sbyte)buffer[offset + 2] << 16);
                return v / 8388608f;
            case 4:
                return BitConverter.ToInt32(buffer, offset) / 2147483648f;
            default:
                return 0f;
        }
    }

    private void OnRecordingStopped(object sender, StoppedEventArgs e)
    {
        if (e.Exception != null)
            Error?.Invoke(e.Exception.Message);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _running = false;
        try
        {
            _capture.DataAvailable -= OnDataAvailable;
            _capture.RecordingStopped -= OnRecordingStopped;
            _capture.StopRecording();
            _capture.Dispose();
        }
        catch { }
    }
}

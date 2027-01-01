using System.IO.Pipes;
using System.Security.Principal;
using System.Text;

namespace LedBeat.Ec;

/// <summary>
/// Facade over the EC backlight controller. Prefers the always-on Windows service
/// (no UAC needed), falling back to direct PawnIO access when running elevated.
/// </summary>
public sealed class EcClient : IDisposable
{
    private readonly LedController _direct;
    private readonly PipeEcClient _pipe;
    private readonly string _info;
    private readonly byte _chipId1;
    private readonly byte _chipId2;
    private readonly byte _chipRevision;
    private bool _disposed;

    public bool IsServiceBacked => _pipe != null;
    public string Info => _direct != null ? _direct.Info : _info;
    public byte ChipId1 => _direct != null ? _direct.ChipId1 : _chipId1;
    public byte ChipId2 => _direct != null ? _direct.ChipId2 : _chipId2;
    public byte ChipRevision => _direct != null ? _direct.ChipRevision : _chipRevision;
    public bool Controlling { get; private set; }

    private EcClient(LedController direct, PipeEcClient pipe)
    {
        _direct = direct;
        _pipe = pipe;
        if (pipe != null)
        {
            var info = pipe.QueryInfo();
            _chipId1 = info.ChipId1;
            _chipId2 = info.ChipId2;
            _chipRevision = info.ChipRevision;
            _info = info.Info;
        }
    }

    public static EcClient Open()
    {
        if (TryOpenService(out var client)) return client;
        var direct = LedController.Open();
        return new EcClient(direct, null);
    }

    public static bool TryOpenService(out EcClient client)
    {
        client = null;
        try
        {
            var pipe = PipeEcClient.Connect(700);
            if (pipe == null) return false;
            var c = new EcClient(null, pipe);
            client = c;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public LedSnapshot ReadSnapshot()
    {
        return _direct != null ? _direct.ReadSnapshot() : _pipe.QuerySnapshot();
    }

    public void BeginControl()
    {
        if (_direct != null) _direct.BeginControl();
        else _pipe.BeginControl();
        Controlling = true;
    }

    public void SetDutyPwm(byte duty)
    {
        if (_direct != null) _direct.SetDutyPwm(duty);
        else _pipe.SetDutyPwm(duty);
    }

    public void ForceDuty(byte duty)
    {
        if (_direct != null) _direct.ForceDuty(duty);
        else _pipe.ForceDuty(duty);
    }

    public void SetOff()
    {
        if (_direct != null) _direct.SetOff();
        else _pipe.SetOff();
    }

    public void EndControl()
    {
        if (_direct != null) _direct.EndControl();
        else _pipe.EndControl();
        Controlling = false;
    }

    public void RunTestPattern(Action<string> log)
    {
        if (_direct != null) _direct.RunTestPattern(log);
        else _pipe.RunTestPattern(log);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (Controlling)
            {
                if (_direct != null) _direct.EndControl();
                else _pipe.EndControl();
            }
        }
        catch { }
        try
        {
            _direct?.Dispose();
            _pipe?.Dispose();
        }
        catch { }
    }
}

internal readonly struct ServiceInfo
{
    public byte ChipId1 { get; init; }
    public byte ChipId2 { get; init; }
    public byte ChipRevision { get; init; }
    public string Info { get; init; }
}

internal sealed class PipeEcClient : IDisposable
{
    private readonly NamedPipeClientStream _pipe;
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;
    private readonly object _sync = new();
    private bool _disposed;
    private bool _controlling;

    private PipeEcClient(NamedPipeClientStream pipe)
    {
        _pipe = pipe;
        _reader = new StreamReader(pipe, new UTF8Encoding(false), false, 1024, true);
        _writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, true) { AutoFlush = true, NewLine = "\n" };
    }

    public static PipeEcClient Connect(int timeoutMs)
        => ConnectToPipe(EcProtocol.PipeName, timeoutMs);

    internal static PipeEcClient ConnectToPipe(string pipeName, int timeoutMs)
    {
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
            PipeOptions.None, TokenImpersonationLevel.Identification);
        try
        {
            pipe.Connect(timeoutMs);
            return new PipeEcClient(pipe);
        }
        catch
        {
            pipe.Dispose();
            return null;
        }
    }

    public bool Ping()
    {
        try
        {
            return Send("PING") == "PONG";
        }
        catch
        {
            return false;
        }
    }

    public ServiceInfo QueryInfo()
    {
        string resp = Send("INFO");
        if (!resp.StartsWith("OK|")) throw new EcException("Respons INFO layanan tidak valid: " + resp);
        var parts = resp.Split('|');
        if (parts.Length < 6) throw new EcException("Respons INFO layanan tidak lengkap.");
        return new ServiceInfo
        {
            ChipId1 = byte.Parse(parts[1]),
            ChipId2 = byte.Parse(parts[2]),
            ChipRevision = byte.Parse(parts[3]),
            Info = parts[5]
        };
    }

    public LedSnapshot QuerySnapshot()
    {
        string resp = Send("SNAP");
        if (!resp.StartsWith("OK|")) throw new EcException("Respons SNAP layanan tidak valid: " + resp);
        var parts = resp.Split('|');
        if (parts.Length < 6) throw new EcException("Respons SNAP layanan tidak lengkap.");
        return new LedSnapshot
        {
            Kblt = byte.Parse(parts[1]),
            Gpcra1 = byte.Parse(parts[2]),
            Dcr1 = byte.Parse(parts[3]),
            Ctr0 = byte.Parse(parts[4]),
            Ztier = byte.Parse(parts[5])
        };
    }

    public void BeginControl()
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            if (_controlling) return;
            ExpectOk(Send("BEGIN"));
            _controlling = true;
        }
    }

    public void SetDutyPwm(byte duty)
    {
        lock (_sync)
        {
            EnsureControl();
            ExpectOk(Send("DUTY|" + duty));
        }
    }

    public void ForceDuty(byte duty)
    {
        lock (_sync)
        {
            EnsureControl();
            ExpectOk(Send("FORCE|" + duty));
        }
    }

    public void SetOff()
    {
        lock (_sync)
        {
            EnsureControl();
            ExpectOk(Send("OFF"));
        }
    }

    public void EndControl()
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            if (!_controlling) return;
            try
            {
                ExpectOk(Send("END"));
            }
            finally
            {
                _controlling = false;
            }
        }
    }

    private void EnsureControl()
    {
        if (!_controlling) BeginControl();
    }

    public void RunTestPattern(Action<string> log)
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            bool autoBegan = !_controlling;
            if (autoBegan) BeginControl();
            try
            {
                try
                {
                    _writer.WriteLine("TEST");
                    _writer.Flush();
                    while (true)
                    {
                        string line = _reader.ReadLine();
                        if (line == null) throw new EcException("Layanan EC terputus saat tes lampu.");
                        if (line == "DONE") return;
                        if (line.StartsWith("LOG|")) log?.Invoke(line.Substring(4));
                        else if (line.StartsWith("ERR|")) throw new EcException(line.Substring(4));
                    }
                }
                catch (IOException ex)
                {
                    throw new EcException("Koneksi layanan EC terputus: " + ex.Message);
                }
            }
            finally
            {
                if (autoBegan && _controlling)
                {
                    try { EndControl(); } catch { }
                }
            }
        }
    }

    private string Send(string command)
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            try
            {
                _writer.WriteLine(command);
                _writer.Flush();
                string line = _reader.ReadLine();
                if (line == null) throw new EcException("Layanan EC terputus.");
                return line;
            }
            catch (IOException ex)
            {
                throw new EcException("Koneksi layanan EC terputus: " + ex.Message);
            }
        }
    }

    private static void ExpectOk(string response)
    {
        if (response == "OK") return;
        if (response.StartsWith("ERR|")) throw new EcException(response.Substring(4));
        throw new EcException("Respons layanan EC tidak dikenal: " + response);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new EcException("Koneksi layanan EC sudah ditutup.");
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            if (_controlling)
            {
                try { ExpectOk(Send("END")); } catch { }
                _controlling = false;
            }
            _disposed = true;
            try { _writer.Dispose(); } catch { }
            try { _reader.Dispose(); } catch { }
            try { _pipe.Dispose(); } catch { }
        }
    }
}

using System.IO.Pipes;
using System.Security.Principal;
using System.Text;

namespace LedBeat.Ec;

/// <summary>
/// Facade over the EC backlight controller. Prefers the always-on Windows service
/// (no UAC needed). Direct PawnIO access is used only when SCM confirms the service
/// is not installed; any service trust/verification failure fails closed without fallback.
/// </summary>
public interface IEcClient : IDisposable
{
    bool IsServiceBacked { get; }
    string Info { get; }
    byte ChipId1 { get; }
    byte ChipId2 { get; }
    byte ChipRevision { get; }
    bool Controlling { get; }
    LedSnapshot ReadSnapshot();
    void BeginControl();
    void SetDutyPwm(byte duty);
    void ForceDuty(byte duty);
    void SetOff();
    void EndControl();
    void RunTestPattern(Action<string> log);
    void KeepAlive();
}

public sealed class EcClient : IEcClient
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
        => OpenCore(
            () => PipeEcClient.Connect(700),
            () =>
            {
                var presence = WindowsServiceControl.QueryServicePresence(EcProtocol.ServiceName, out string error);
                return (presence, error);
            },
            () => LedController.Open());

    internal static EcClient OpenWithDependenciesForTests(
        Func<PipeEcClient> serviceConnector,
        Func<(ServicePresence Presence, string Error)> presenceProbe,
        Func<LedController> directOpener)
        => OpenCore(serviceConnector, presenceProbe, directOpener);

    private static EcClient OpenCore(
        Func<PipeEcClient> serviceConnector,
        Func<(ServicePresence Presence, string Error)> presenceProbe,
        Func<LedController> directOpener)
    {
        if (serviceConnector == null) throw new ArgumentNullException(nameof(serviceConnector));

        PipeEcClient pipe;
        try
        {
            pipe = serviceConnector();
        }
        catch (PipeServerTrustException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new PipeServerTrustException("pipe-connect-failed",
                "Koneksi ke layanan EC gagal diverifikasi: " + ex.Message, ex);
        }

        if (pipe != null)
        {
            try
            {
                return new EcClient(null, pipe);
            }
            catch (PipeServerTrustException)
            {
                try { pipe.Dispose(); } catch { }
                throw;
            }
            catch (Exception ex)
            {
                try { pipe.Dispose(); } catch { }
                throw new PipeServerTrustException("service-info-failed",
                    "Layanan EC tidak dapat diverifikasi: " + ex.Message, ex);
            }
        }

        // No pipe server answered. Standalone direct mode is allowed only when SCM proves
        // the service is not installed. Any installed/unavailable/uncertain state fails closed.
        (ServicePresence Presence, string Error) presence;
        try
        {
            presence = presenceProbe != null
                ? presenceProbe()
                : (ServicePresence.Unavailable, "SCM probe tidak tersedia");
        }
        catch (Exception ex)
        {
            throw new PipeServerTrustException("scm-probe-failed",
                "Layanan EC tidak dapat diverifikasi karena Service Control Manager gagal diperiksa.", ex);
        }
        if (presence.Presence == ServicePresence.Installed)
            throw new PipeServerTrustException("service-pipe-unavailable",
                "Layanan EC terpasang tetapi pipa layanan tidak dapat diverifikasi/dihubungi.");
        if (presence.Presence == ServicePresence.Unavailable)
            throw new PipeServerTrustException("scm-unavailable",
                "Layanan EC tidak dapat diverifikasi karena Service Control Manager tidak tersedia atau akses ditolak.");
        if (directOpener == null)
            throw new PipeServerTrustException("standalone-unavailable",
                "Layanan EC tidak terpasang dan mode langsung tidak tersedia.");
        var direct = directOpener();
        return new EcClient(direct, null);
    }

    public static bool TryOpenService(out EcClient client)
        => TryOpenService(out client, out _);

    public static bool TryOpenService(out EcClient client, out string error)
    {
        client = null;
        error = null;
        try
        {
            var pipe = PipeEcClient.Connect(700);
            if (pipe == null)
            {
                error = "Layanan EC tidak merespons.";
                return false;
            }
            var c = new EcClient(null, pipe);
            client = c;
            return true;
        }
        catch (PipeServerTrustException ex)
        {
            error = ex.Message;
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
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
        try
        {
            if (_direct != null) _direct.EndControl();
            else _pipe.EndControl();
        }
        finally
        {
            Controlling = false;
        }
    }

    public void RunTestPattern(Action<string> log)
    {
        if (_direct != null) _direct.RunTestPattern(log);
        else _pipe.RunTestPattern(log);
    }

    public void KeepAlive()
    {
        if (_disposed) return;
        if (_pipe != null) _pipe.KeepAlive();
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
    private const int ReconnectThrottleMs = 300;
    private const int MaxReconnectConnectTimeoutMs = 300;
    private NamedPipeClientStream _pipe;
    private StreamReader _reader;
    private StreamWriter _writer;
    private readonly object _sync = new();
    private readonly string _pipeName;
    private readonly int _connectTimeoutMs;
    private readonly IPipeServerTrustVerifier _trustVerifier;
    private readonly Func<long> _clockMs;
    private TrustedPipeServer _trustedServer;
    private long _nextReconnectAtMs;
    private bool _trustFaulted;
    private bool _disposed;
    private bool _controlling;

    private PipeEcClient(string pipeName, int connectTimeoutMs, NamedPipeClientStream pipe,
        IPipeServerTrustVerifier trustVerifier, TrustedPipeServer trustedServer, Func<long> clockMs)
    {
        _pipeName = pipeName;
        _connectTimeoutMs = connectTimeoutMs;
        _pipe = pipe;
        _trustVerifier = trustVerifier;
        _trustedServer = trustedServer;
        _clockMs = clockMs ?? (() => Environment.TickCount64);
        _reader = CreateReader(pipe);
        _writer = CreateWriter(pipe);
    }

    private static StreamReader CreateReader(NamedPipeClientStream pipe)
        => new StreamReader(pipe, new UTF8Encoding(false), false, 1024, true);

    private static StreamWriter CreateWriter(NamedPipeClientStream pipe)
        => new StreamWriter(pipe, new UTF8Encoding(false), 1024, true) { AutoFlush = true, NewLine = "\n" };

    public static PipeEcClient Connect(int timeoutMs)
    {
        var policy = PipeServerTrustPolicy.Production;
        var verifier = new ServicePipeServerTrustVerifier(policy, new WindowsPipeServerEvidenceSource());
        return ConnectCore(EcProtocol.PipeName, timeoutMs, verifier, policy.ClockMs);
    }

    internal static PipeEcClient ConnectToPipeForTests(string pipeName, int timeoutMs,
        IPipeServerTrustVerifier verifier, Func<long> clockMs = null)
    {
        if (verifier == null) throw new ArgumentNullException(nameof(verifier));
        return ConnectCore(pipeName, timeoutMs, verifier, clockMs);
    }

    private static PipeEcClient ConnectCore(string pipeName, int timeoutMs,
        IPipeServerTrustVerifier verifier, Func<long> clockMs)
    {
        if (verifier == null) throw new ArgumentNullException(nameof(verifier));
        if (string.IsNullOrWhiteSpace(pipeName)) throw new ArgumentException("Nama pipa layanan EC tidak valid.", nameof(pipeName));
        var pipe = ConnectRaw(pipeName, timeoutMs);
        if (pipe == null) return null;
        try
        {
            TrustedPipeServer trusted = VerifyNewConnection(pipe, verifier);
            return new PipeEcClient(pipeName, timeoutMs, pipe, verifier, trusted, clockMs);
        }
        catch
        {
            try { pipe.Dispose(); } catch { }
            throw;
        }
    }

    private static NamedPipeClientStream ConnectRaw(string pipeName, int timeoutMs)
    {
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
            PipeOptions.None, TokenImpersonationLevel.Identification);
        try
        {
            pipe.Connect(timeoutMs);
            return pipe;
        }
        catch (TimeoutException)
        {
            pipe.Dispose();
            return null;
        }
        catch (IOException)
        {
            pipe.Dispose();
            return null;
        }
        catch (UnauthorizedAccessException ex)
        {
            pipe.Dispose();
            throw new PipeServerTrustException("pipe-access-denied",
                "Akses ke pipa layanan EC ditolak; identitas server tidak dapat diverifikasi.", ex);
        }
        catch (Exception ex)
        {
            pipe.Dispose();
            throw new PipeServerTrustException("pipe-connect-failed",
                "Koneksi ke pipa layanan EC gagal diverifikasi.", ex);
        }
    }

    private static TrustedPipeServer VerifyNewConnection(NamedPipeClientStream pipe, IPipeServerTrustVerifier verifier)
    {
        TrustedPipeServer trusted;
        try
        {
            trusted = verifier.VerifyConnected(pipe.SafePipeHandle);
        }
        catch (PipeServerTrustException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new PipeServerTrustException("trust-verification-failed",
                "Identitas layanan EC tidak dapat diverifikasi.", ex);
        }
        if (trusted == null || trusted.ProcessId <= 0 || trusted.ProcessCreationTime <= 0)
            throw new PipeServerTrustException("trust-missing",
                "Identitas layanan EC tidak dapat diverifikasi.");
        return trusted;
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

    public void KeepAlive()
    {
        string response = Send("PING");
        if (response != "PONG")
            throw new EcException("Respons keepalive layanan EC tidak valid: " + response);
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
            EnsureConnected();
            bool autoBegan = !_controlling;
            if (autoBegan) BeginControl();
            try
            {
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        EnsureTrusted();
                        _writer.WriteLine("TEST");
                        _writer.Flush();
                        while (true)
                        {
                            EnsureTrusted();
                            string line = _reader.ReadLine();
                            if (line == null) throw new IOException("Layanan EC memutus koneksi saat tes lampu.");
                            if (line == "DONE")
                            {
                                EnsureTrusted();
                                return;
                            }
                            if (line.StartsWith("LOG|")) log?.Invoke(line.Substring(4));
                            else if (line.StartsWith("ERR|")) throw new EcException(line.Substring(4));
                        }
                    }
                    catch (PipeServerTrustException)
                    {
                        throw;
                    }
                    catch (IOException) when (attempt == 0)
                    {
                        DisconnectPipe();
                        Reconnect();
                    }
                    catch (ObjectDisposedException) when (attempt == 0)
                    {
                        DisconnectPipe();
                        Reconnect();
                    }
                    catch (IOException ex)
                    {
                        DisconnectPipe();
                        throw new EcException("Koneksi layanan EC terputus: " + ex.Message);
                    }
                    catch (ObjectDisposedException ex)
                    {
                        DisconnectPipe();
                        throw new EcException("Koneksi layanan EC terputus: " + ex.Message);
                    }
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
            if (_trustFaulted)
                throw new PipeServerTrustException("trust-faulted", "Identitas layanan EC tidak lagi tepercaya; koneksi ditolak.");
            if (_pipe == null)
                Reconnect();
            try
            {
                return SendOnce(command);
            }
            catch (PipeServerTrustException)
            {
                throw;
            }
            catch (IOException)
            {
                return ReconnectAndRetry(command);
            }
            catch (ObjectDisposedException)
            {
                return ReconnectAndRetry(command);
            }
        }
    }

    private string ReconnectAndRetry(string command)
    {
        DisconnectPipe();
        Reconnect();
        try
        {
            return SendOnce(command);
        }
        catch (PipeServerTrustException)
        {
            throw;
        }
        catch (IOException ex)
        {
            DisconnectPipe();
            throw new EcException("Koneksi layanan EC terputus: " + ex.Message);
        }
        catch (ObjectDisposedException ex)
        {
            DisconnectPipe();
            throw new EcException("Koneksi layanan EC terputus: " + ex.Message);
        }
    }

    private string SendOnce(string command)
    {
        EnsureTrusted();
        _writer.WriteLine(command);
        _writer.Flush();
        string line = _reader.ReadLine();
        if (line == null) throw new IOException("Layanan EC memutus koneksi.");
        if (IsConnectionClosedResponse(line)) throw new IOException(line);
        EnsureTrusted();
        return line;
    }

    private static bool IsConnectionClosedResponse(string line)
    {
        if (string.IsNullOrEmpty(line) || !line.StartsWith("ERR|", StringComparison.Ordinal)) return false;
        string message = line.Substring(4);
        return message.Contains("Waktu tunggu perintah habis", StringComparison.OrdinalIgnoreCase) ||
               message.Contains("Koneksi terputus di tengah perintah", StringComparison.OrdinalIgnoreCase);
    }

    private void EnsureConnected()
    {
        if (_disposed) throw new EcException("Koneksi layanan EC sudah ditutup.");
        if (_trustFaulted)
            throw new PipeServerTrustException("trust-faulted", "Identitas layanan EC tidak lagi tepercaya; koneksi ditolak.");
        if (_pipe == null)
            Reconnect();
    }

    private void Reconnect()
    {
        if (_disposed) throw new EcException("Koneksi layanan EC sudah ditutup.");
        if (_trustFaulted)
            throw new PipeServerTrustException("trust-faulted", "Identitas layanan EC tidak lagi tepercaya; koneksi ditolak.");
        long now = Environment.TickCount64;
        if (now < _nextReconnectAtMs)
            throw new EcException("Koneksi layanan EC terputus; menunggu sambungan ulang.");
        NamedPipeClientStream pipe = null;
        try
        {
            int timeout = Math.Clamp(_connectTimeoutMs, 50, MaxReconnectConnectTimeoutMs);
            pipe = ConnectRaw(_pipeName, timeout);
            if (pipe == null)
            {
                _nextReconnectAtMs = now + ReconnectThrottleMs;
                throw new EcException("Layanan EC tidak tersedia saat menyambung ulang.");
            }
            TrustedPipeServer trusted;
            try
            {
                trusted = VerifyNewConnection(pipe, _trustVerifier);
            }
            catch (PipeServerTrustException)
            {
                try { pipe.Dispose(); } catch { }
                pipe = null;
                MarkTrustFaulted();
                throw;
            }
            _pipe = pipe;
            _reader = CreateReader(pipe);
            _writer = CreateWriter(pipe);
            _trustedServer = trusted;
            pipe = null;
            _nextReconnectAtMs = 0;
            if (_controlling)
            {
                try
                {
                    string begin = SendOnce("BEGIN");
                    if (begin != "OK")
                    {
                        DisconnectPipe();
                        _nextReconnectAtMs = Environment.TickCount64 + ReconnectThrottleMs;
                        throw new EcException(begin.StartsWith("ERR|", StringComparison.Ordinal)
                            ? begin.Substring(4) : "Respons BEGIN layanan EC tidak valid.");
                    }
                }
                catch (IOException)
                {
                    DisconnectPipe();
                    _nextReconnectAtMs = Environment.TickCount64 + ReconnectThrottleMs;
                    throw new EcException("Koneksi layanan EC terputus saat memulihkan kontrol.");
                }
                catch (ObjectDisposedException)
                {
                    DisconnectPipe();
                    _nextReconnectAtMs = Environment.TickCount64 + ReconnectThrottleMs;
                    throw new EcException("Koneksi layanan EC terputus saat memulihkan kontrol.");
                }
            }
        }
        catch (PipeServerTrustException)
        {
            MarkTrustFaulted();
            throw;
        }
        catch (EcException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _nextReconnectAtMs = Environment.TickCount64 + ReconnectThrottleMs;
            throw new EcException("Gagal menyambung ulang ke layanan EC: " + ex.Message);
        }
        finally
        {
            try { pipe?.Dispose(); } catch { }
        }
    }

    private void EnsureTrusted()
    {
        if (_disposed) throw new EcException("Koneksi layanan EC sudah ditutup.");
        if (_trustFaulted)
            throw new PipeServerTrustException("trust-faulted", "Identitas layanan EC tidak lagi tepercaya; koneksi ditolak.");
        if (_pipe == null)
            throw new IOException("Koneksi layanan EC terputus.");
        if (_trustedServer == null)
        {
            MarkTrustFaulted();
            throw new PipeServerTrustException("trust-missing", "Identitas layanan EC belum diverifikasi.");
        }

        try
        {
            var previous = _trustedServer;
            var next = _trustVerifier.Revalidate(_pipe.SafePipeHandle, previous);
            long now = _clockMs();
            if (next == null || next.ProcessId <= 0 || next.ProcessCreationTime <= 0 ||
                next.ProcessId != previous.ProcessId ||
                next.ProcessCreationTime != previous.ProcessCreationTime ||
                !ServicePipeServerTrustVerifier.PathsEqual(next.ExecutablePath, previous.ExecutablePath))
            {
                throw new PipeServerTrustException("trust-changed",
                    "Identitas layanan EC berubah; koneksi ditolak.");
            }
            if (next.LeaseExpiresAtMs < next.VerifiedAtMs ||
                now < next.VerifiedAtMs || now > next.LeaseExpiresAtMs)
            {
                throw new PipeServerTrustException("trust-expired",
                    "Verifikasi identitas layanan EC kedaluwarsa atau tidak konsisten; koneksi ditolak.");
            }
            _trustedServer = next;
        }
        catch (PipeServerTrustException ex)
        {
            if (ex.ReasonCode == "pipe-pid-unavailable" || ex.ReasonCode == "pipe-handle-invalid")
            {
                DisconnectPipe();
                throw new IOException("Koneksi layanan EC terputus.", ex);
            }
            MarkTrustFaulted();
            throw;
        }
        catch (Exception ex)
        {
            MarkTrustFaulted();
            throw new PipeServerTrustException("trust-revalidation-failed",
                "Identitas layanan EC tidak dapat diverifikasi ulang; koneksi ditolak.", ex);
        }
    }

    private void MarkTrustFaulted()
    {
        _trustFaulted = true;
        DisconnectPipe();
    }

    private void DisconnectPipe()
    {
        try { _writer?.Dispose(); } catch { }
        try { _reader?.Dispose(); } catch { }
        try { _pipe?.Dispose(); } catch { }
        _writer = null;
        _reader = null;
        _pipe = null;
        _trustedServer = null;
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
            if (_controlling && !_trustFaulted && _pipe != null)
            {
                try { ExpectOk(SendOnce("END")); } catch { }
                _controlling = false;
            }
            _disposed = true;
            DisconnectPipe();
        }
    }
}

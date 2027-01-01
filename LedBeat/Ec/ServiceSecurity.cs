using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace LedBeat.Ec;

public sealed class PipeAuthorizationResult
{
    public bool Allowed { get; init; }
    public SecurityIdentifier Sid { get; init; }
    public string Reason { get; init; } = "";
}

public interface IPipeClientAuthorizer
{
    PipeAuthorizationResult Authorize(NamedPipeServerStream server);
}

/// <summary>
/// Verifies each pipe connection comes from the local operator user or SYSTEM.
/// Remote/unknown/wrong-principal connections are rejected before any command is read.
/// </summary>
public sealed class LocalOperatorPipeAuthorizer : IPipeClientAuthorizer
{
    private readonly SecurityIdentifier _operatorSid;
    private readonly SecurityIdentifier _systemSid = new(WellKnownSidType.LocalSystemSid, null);

    public LocalOperatorPipeAuthorizer(SecurityIdentifier operatorSid)
    {
        OperatorIdentityStore.ValidateOperatorSid(operatorSid);
        _operatorSid = operatorSid;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(IntPtr pipe, out uint clientProcessId);

    public static bool IsAllowedPrincipal(SecurityIdentifier sid, SecurityIdentifier operatorSid)
    {
        if (sid == null || operatorSid == null) return false;
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        return sid.Equals(operatorSid) || sid.Equals(system);
    }

    public PipeAuthorizationResult Authorize(NamedPipeServerStream server)
    {
        if (server == null || !server.IsConnected)
            return new PipeAuthorizationResult { Allowed = false, Reason = "koneksi pipe tidak aktif" };
        try
        {
            if (!GetNamedPipeClientProcessId(server.SafePipeHandle.DangerousGetHandle(), out uint pid) || pid == 0)
                return new PipeAuthorizationResult { Allowed = false, Reason = "identitas proses klien tidak tersedia (remote/tidak dikenal)" };

            string userName = server.GetImpersonationUserName();
            if (string.IsNullOrWhiteSpace(userName))
                return new PipeAuthorizationResult { Allowed = false, Reason = "nama pengguna klien tidak tersedia" };

            var nt = new NTAccount(userName);
            var sid = (SecurityIdentifier)nt.Translate(typeof(SecurityIdentifier));
            if (IsAllowedPrincipal(sid, _operatorSid))
                return new PipeAuthorizationResult { Allowed = true, Sid = sid };
            return new PipeAuthorizationResult { Allowed = false, Sid = sid, Reason = "principal klien bukan operator yang diizinkan" };
        }
        catch (Exception ex)
        {
            return new PipeAuthorizationResult { Allowed = false, Reason = "otorisasi klien gagal: " + ex.Message };
        }
    }
}

public static class OperatorIdentityStore
{
    public const string FileName = "operator.sid";

    public static string GetPath(string dataDir)
    {
        if (string.IsNullOrWhiteSpace(dataDir)) throw new ArgumentException("DataDir tidak valid.", nameof(dataDir));
        return Path.Combine(dataDir, FileName);
    }

    public static void ValidateOperatorSid(SecurityIdentifier sid)
    {
        if (sid == null) throw new EcException("SID operator belum dikonfigurasi.");
        if (sid.IsWellKnown(WellKnownSidType.WorldSid) ||
            sid.IsWellKnown(WellKnownSidType.AuthenticatedUserSid) ||
            sid.IsWellKnown(WellKnownSidType.BuiltinUsersSid) ||
            sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) ||
            sid.IsWellKnown(WellKnownSidType.LocalSystemSid) ||
            sid.IsWellKnown(WellKnownSidType.LocalServiceSid) ||
            sid.IsWellKnown(WellKnownSidType.NetworkServiceSid) ||
            sid.IsWellKnown(WellKnownSidType.AnonymousSid))
        {
            throw new EcException("SID operator tidak boleh berupa grup/akun well-known.");
        }
        if (!sid.IsAccountSid())
            throw new EcException("SID operator harus SID akun pengguna.");
    }

    public static SecurityIdentifier GetCurrentUserSid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User ?? throw new EcException("SID pengguna saat ini tidak tersedia.");
        ValidateOperatorSid(sid);
        return sid;
    }

    public static void Save(string dataDir, SecurityIdentifier sid)
    {
        ValidateOperatorSid(sid);
        Directory.CreateDirectory(dataDir);
        string path = GetPath(dataDir);
        string temp = path + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, sid.Value, new UTF8Encoding(false));
            File.Move(temp, path, true);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }

    public static SecurityIdentifier Load(string dataDir)
    {
        string path = GetPath(dataDir);
        if (!File.Exists(path)) return null;
        try
        {
            string value = File.ReadAllText(path).Trim();
            if (string.IsNullOrWhiteSpace(value)) throw new EcException("File SID operator kosong.");
            var sid = new SecurityIdentifier(value);
            ValidateOperatorSid(sid);
            return sid;
        }
        catch (EcException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new EcException("File SID operator tidak valid: " + ex.Message);
        }
    }
}

public static class ServicePipeSecurity
{
    public static PipeSecurity Build(SecurityIdentifier operatorSid)
    {
        OperatorIdentityStore.ValidateOperatorSid(operatorSid);
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            operatorSid,
            PipeAccessRights.ReadWrite, AccessControlType.Allow));
        return security;
    }
}

public sealed class CommandRateLimiter
{
    private readonly int _maxPerSecond;
    private readonly double _burst;
    private readonly Func<long> _clockMs;
    private long _lastMs;
    private double _tokens;

    public CommandRateLimiter(int maxPerSecond, int burst, Func<long> clockMs)
    {
        if (maxPerSecond < 1) throw new ArgumentOutOfRangeException(nameof(maxPerSecond));
        if (burst < 1) throw new ArgumentOutOfRangeException(nameof(burst));
        _maxPerSecond = maxPerSecond;
        _burst = burst;
        _clockMs = clockMs ?? (() => Environment.TickCount64);
        _lastMs = _clockMs();
        _tokens = burst;
    }

    public bool TryAcquire()
    {
        long now = _clockMs();
        long elapsed = now - _lastMs;
        if (elapsed > 0)
        {
            _tokens = Math.Min(_burst, _tokens + elapsed * _maxPerSecond / 1000.0);
            _lastMs = now;
        }
        else if (elapsed < 0)
        {
            _lastMs = now;
        }
        if (_tokens < 1.0) return false;
        _tokens -= 1.0;
        return true;
    }
}

public sealed class PipeProtocolException : Exception
{
    public PipeProtocolException(string message) : base(message) { }
}

public static class PipeProtocolIo
{
    public static async Task<string> ReadLineAsync(Stream stream, int maxBytes, TimeSpan timeout, CancellationToken ct)
    {
        if (maxBytes < 1) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        var buffer = new byte[maxBytes + 1];
        int length = 0;
        bool pendingCr = false;
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        try
        {
            var one = new byte[1];
            while (true)
            {
                int read = await stream.ReadAsync(one.AsMemory(0, 1), timeoutCts.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    if (length == 0 && !pendingCr) return null;
                    throw new PipeProtocolException("Koneksi terputus di tengah perintah.");
                }
                byte b = one[0];
                if (b == (byte)'\n')
                {
                    return Encoding.ASCII.GetString(buffer, 0, length);
                }
                if (b == (byte)'\r')
                {
                    if (pendingCr) throw new PipeProtocolException("Format baris tidak valid.");
                    pendingCr = true;
                    continue;
                }
                if (pendingCr) throw new PipeProtocolException("Format baris tidak valid.");
                if (b < 0x20 || b > 0x7E)
                    throw new PipeProtocolException("Karakter perintah tidak valid.");
                if (length >= maxBytes)
                    throw new PipeProtocolException("Baris perintah terlalu panjang.");
                buffer[length++] = b;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new PipeProtocolException("Waktu tunggu perintah habis.");
        }
    }

    public static async Task WriteLineAsync(Stream stream, string line, int maxBytes, TimeSpan timeout, CancellationToken ct)
    {
        if (line == null) return;
        line = line.Replace("\r", " ").Replace("\n", " ");
        byte[] payload = Encoding.UTF8.GetBytes(line + "\n");
        if (payload.Length > maxBytes) throw new PipeProtocolException("Respons layanan terlalu panjang.");
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        try
        {
            await stream.WriteAsync(payload, timeoutCts.Token).ConfigureAwait(false);
            await stream.FlushAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new PipeProtocolException("Waktu tunggu tulis habis.");
        }
    }
}

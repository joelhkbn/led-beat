using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace LedBeat.Ec;

public sealed class PipeServerTrustException : EcException
{
    public string ReasonCode { get; }

    public PipeServerTrustException(string reasonCode, string message, Exception inner = null)
        : base(message, inner)
    {
        ReasonCode = reasonCode;
    }
}

internal enum ServicePresence
{
    NotInstalled,
    Installed,
    Unavailable
}

internal sealed class PipeServerTrustPolicy
{
    public string ServiceName { get; init; } = EcProtocol.ServiceName;
    public string ExpectedExecutablePath { get; init; } = EcProtocol.ServiceExePath;
    public string ExpectedServiceArguments { get; init; } = "--service";
    public TimeSpan VerificationLease { get; init; } = TimeSpan.FromSeconds(5);
    public Func<long> ClockMs { get; init; } = () => Environment.TickCount64;

    public static PipeServerTrustPolicy Production { get; } = new();
}

internal sealed class PipeServerEvidence
{
    public string ErrorCode { get; init; } = "";
    public string ErrorMessage { get; init; } = "";

    public bool PipePidAvailable { get; init; }
    public int PipeServerPid { get; init; }

    public string ServiceErrorCode { get; init; } = "";
    public string ServiceErrorMessage { get; init; } = "";
    public uint ServiceState { get; init; }
    public uint ServiceType { get; init; }
    public int ServicePid { get; init; }
    public string ServiceBinaryPath { get; init; } = "";
    public string ServiceStartName { get; init; } = "";

    public string ProcessErrorCode { get; init; } = "";
    public string ProcessErrorMessage { get; init; } = "";
    public bool ProcessQueryAvailable { get; init; }
    public bool ProcessIdMatches { get; init; }
    public bool ProcessAlive { get; init; }
    public long ProcessCreationTime { get; init; }
    public uint ProcessSessionId { get; init; }
    public string ProcessImagePath { get; init; } = "";
}

internal sealed class TrustedPipeServer
{
    public int ProcessId { get; init; }
    public long ProcessCreationTime { get; init; }
    public string ExecutablePath { get; init; } = "";
    public long VerifiedAtMs { get; init; }
    public long LeaseExpiresAtMs { get; init; }
}

internal interface IPipeServerEvidenceSource
{
    PipeServerEvidence Capture(SafePipeHandle pipeHandle, PipeServerTrustPolicy policy);
}

internal interface IPipeServerTrustVerifier
{
    TrustedPipeServer VerifyConnected(SafePipeHandle pipeHandle);
    TrustedPipeServer Revalidate(SafePipeHandle pipeHandle, TrustedPipeServer previous);
}

internal sealed class ServicePipeServerTrustVerifier : IPipeServerTrustVerifier
{
    internal const uint ServiceRunning = 0x00000004;
    internal const uint ServiceWin32OwnProcess = 0x00000010;

    private readonly PipeServerTrustPolicy _policy;
    private readonly IPipeServerEvidenceSource _evidenceSource;

    public ServicePipeServerTrustVerifier(PipeServerTrustPolicy policy = null, IPipeServerEvidenceSource evidenceSource = null)
    {
        _policy = policy ?? PipeServerTrustPolicy.Production;
        _evidenceSource = evidenceSource ?? new WindowsPipeServerEvidenceSource();
        if (string.IsNullOrWhiteSpace(_policy.ServiceName))
            throw new ArgumentException("Nama layanan trust tidak valid.");
        if (!IsRootedFullPath(_policy.ExpectedExecutablePath))
            throw new ArgumentException("Path executable layanan tepercaya tidak valid.");
        if (string.IsNullOrWhiteSpace(_policy.ExpectedServiceArguments))
            throw new ArgumentException("Argumen layanan tepercaya tidak valid.");
        if (_policy.VerificationLease <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(policy.VerificationLease));
    }

    public TrustedPipeServer VerifyConnected(SafePipeHandle pipeHandle)
        => CaptureAndValidate(pipeHandle, null);

    public TrustedPipeServer Revalidate(SafePipeHandle pipeHandle, TrustedPipeServer previous)
    {
        if (previous == null)
            throw Reject("trust-missing", "Identitas layanan EC belum diverifikasi.");
        long now = _policy.ClockMs();
        if (now < previous.VerifiedAtMs)
            throw Reject("trust-clock-anomaly", "Waktu verifikasi layanan EC tidak konsisten; koneksi ditolak.");
        // Lease expiry never extends trust by itself: fresh evidence is always captured and validated.
        // If the lease expired and fresh proof fails, this throws and the pipe client closes without sending bytes.
        return CaptureAndValidate(pipeHandle, previous);
    }

    private TrustedPipeServer CaptureAndValidate(SafePipeHandle pipeHandle, TrustedPipeServer previous)
    {
        if (pipeHandle == null || pipeHandle.IsInvalid || pipeHandle.IsClosed)
            throw Reject("pipe-handle-invalid", "Koneksi pipa layanan EC tidak valid.");

        PipeServerEvidence ev;
        try
        {
            ev = _evidenceSource.Capture(pipeHandle, _policy);
        }
        catch (PipeServerTrustException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw Reject("evidence-unavailable", "Identitas layanan EC tidak dapat diperiksa.", ex);
        }
        if (ev == null)
            throw Reject("evidence-unavailable", "Identitas layanan EC tidak tersedia.");
        if (!string.IsNullOrEmpty(ev.ErrorCode))
            throw MapEvidenceError(ev);
        if (!ev.PipePidAvailable || ev.PipeServerPid <= 0)
            throw Reject("pipe-pid-unavailable", "PID server tidak dapat diambil dari pipa yang terhubung.");
        if (!string.IsNullOrEmpty(ev.ServiceErrorCode))
            throw MapServiceError(ev);
        if (ev.ServiceState != ServiceRunning)
            throw Reject("service-not-running", "Layanan EC tidak berjalan; identitas server ditolak.");
        if (ev.ServiceType != ServiceWin32OwnProcess)
            throw Reject("service-type-untrusted", "Tipe layanan EC tidak sesuai (harus proses tunggal non-interaktif).");
        if (ev.ServicePid <= 0 || ev.ServicePid != ev.PipeServerPid)
            throw Reject("service-pid-mismatch", "PID server pipa tidak cocok dengan PID layanan EC resmi.");
        if (!IsLocalSystemStartName(ev.ServiceStartName))
            throw Reject("service-principal-untrusted", "Akun layanan EC bukan LocalSystem yang diharapkan.");
        if (!TryParseServiceBinaryPath(ev.ServiceBinaryPath, out string serviceExe, out string serviceArgs) ||
            !string.Equals(serviceArgs.Trim(), _policy.ExpectedServiceArguments, StringComparison.Ordinal) ||
            !PathsEqual(serviceExe, _policy.ExpectedExecutablePath))
            throw Reject("service-binary-untrusted", "Executable layanan EC tidak berada di lokasi/argumen tepercaya.");

        if (!string.IsNullOrEmpty(ev.ProcessErrorCode))
            throw MapProcessError(ev);
        if (!ev.ProcessQueryAvailable || !ev.ProcessIdMatches)
            throw Reject("process-identity-mismatch", "Identitas proses server pipa tidak cocok dengan layanan EC.");
        if (!ev.ProcessAlive)
            throw Reject("process-not-alive", "Proses layanan EC sudah berhenti.");
        if (ev.ProcessCreationTime <= 0)
            throw Reject("process-creation-missing", "Waktu pembuatan proses layanan EC tidak tersedia.");
        if (ev.ProcessSessionId != 0)
            throw Reject("process-session-untrusted", "Proses layanan EC tidak berjalan di session 0 layanan.");
        if (!PathsEqual(ev.ProcessImagePath, _policy.ExpectedExecutablePath) ||
            !PathsEqual(ev.ProcessImagePath, serviceExe))
            throw Reject("process-image-untrusted", "Image proses layanan EC tidak cocok dengan executable tepercaya.");

        if (previous != null)
        {
            if (ev.PipeServerPid != previous.ProcessId ||
                ev.ProcessCreationTime != previous.ProcessCreationTime ||
                !PathsEqual(ev.ProcessImagePath, previous.ExecutablePath))
                throw Reject("server-identity-changed", "Identitas layanan EC berubah atau PID dipakai ulang; koneksi ditolak.");
        }

        long now = _policy.ClockMs();
        if (previous != null && now < previous.VerifiedAtMs)
            throw Reject("trust-clock-anomaly", "Waktu verifikasi layanan EC tidak konsisten; koneksi ditolak.");
        long leaseMs = Math.Max(1L, (long)_policy.VerificationLease.TotalMilliseconds);
        if (now > long.MaxValue - leaseMs)
            throw Reject("trust-clock-invalid", "Waktu verifikasi layanan EC tidak valid.");

        return new TrustedPipeServer
        {
            ProcessId = ev.PipeServerPid,
            ProcessCreationTime = ev.ProcessCreationTime,
            ExecutablePath = NormalizePath(ev.ProcessImagePath),
            VerifiedAtMs = now,
            LeaseExpiresAtMs = now + leaseMs
        };
    }

    private static PipeServerTrustException Reject(string code, string message, Exception inner = null)
        => new(code, message, inner);

    private static PipeServerTrustException MapEvidenceError(PipeServerEvidence ev)
    {
        string code = ev.ErrorCode ?? "";
        string message = code switch
        {
            "pipe-pid-unavailable" or "pipe-pid-failed" =>
                "PID server tidak dapat diverifikasi dari pipa yang terhubung.",
            _ => "Identitas layanan EC tidak dapat diverifikasi."
        };
        return Reject(code, message);
    }

    private static PipeServerTrustException MapServiceError(PipeServerEvidence ev)
    {
        string code = ev.ServiceErrorCode ?? "";
        string message = code switch
        {
            "scm-unavailable" => "Service Control Manager tidak tersedia untuk memverifikasi layanan EC.",
            "scm-access-denied" => "Akses query layanan EC ditolak oleh Service Control Manager.",
            "service-not-found" => "Layanan EC resmi tidak terpasang.",
            "service-status-failed" => "Status layanan EC tidak dapat diverifikasi.",
            "service-config-failed" => "Konfigurasi layanan EC tidak dapat diverifikasi.",
            _ => "Layanan EC tidak dapat diverifikasi melalui Service Control Manager."
        };
        return Reject(code, message);
    }

    private static PipeServerTrustException MapProcessError(PipeServerEvidence ev)
    {
        string code = ev.ProcessErrorCode ?? "";
        string message = code switch
        {
            "process-access-denied" => "Proses layanan EC tidak dapat diverifikasi (akses proses ditolak).",
            "process-missing" => "Proses layanan EC sudah tidak ada.",
            _ => "Identitas proses layanan EC tidak dapat diverifikasi."
        };
        return Reject(code, message);
    }

    internal static bool IsLocalSystemStartName(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true; // documented NULL/empty = LocalSystem
        string s = value.Trim();
        return s.Equals("LocalSystem", StringComparison.OrdinalIgnoreCase) ||
               s.Equals(@"NT AUTHORITY\LocalSystem", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool TryParseServiceBinaryPath(string commandLine, out string exePath, out string arguments)
    {
        exePath = "";
        arguments = "";
        if (string.IsNullOrWhiteSpace(commandLine)) return false;
        string s = commandLine.TrimStart();
        if (s.Length < 3 || s[0] != '"') return false;
        int end = s.IndexOf('"', 1);
        if (end <= 1) return false;
        exePath = s.Substring(1, end - 1);
        if (exePath.IndexOf('"') >= 0) return false;
        arguments = s.Substring(end + 1).Trim();
        return exePath.Length > 0;
    }

    internal static bool IsRootedFullPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (path.IndexOfAny(new[] { '"', '\r', '\n', '\0' }) >= 0) return false;
        try
        {
            string full = Path.GetFullPath(path);
            return Path.IsPathRooted(path) && !string.IsNullOrWhiteSpace(full);
        }
        catch
        {
            return false;
        }
    }

    internal static bool PathsEqual(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        try
        {
            string fa = Path.GetFullPath(a);
            string fb = Path.GetFullPath(b);
            return string.Equals(fa, fb, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    internal static string NormalizePath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch
        {
            return path ?? "";
        }
    }
}

internal sealed class WindowsPipeServerEvidenceSource : IPipeServerEvidenceSource
{
    public PipeServerEvidence Capture(SafePipeHandle pipeHandle, PipeServerTrustPolicy policy)
    {
        if (pipeHandle == null || pipeHandle.IsInvalid || pipeHandle.IsClosed)
            return new PipeServerEvidence { ErrorCode = "pipe-handle-invalid" };

        if (!WindowsNative.GetNamedPipeServerProcessId(pipeHandle.DangerousGetHandle(), out uint pipePid) || pipePid == 0 || pipePid > int.MaxValue)
        {
            return new PipeServerEvidence
            {
                ErrorCode = "pipe-pid-unavailable",
                ErrorMessage = new Win32Exception(Marshal.GetLastWin32Error()).Message
            };
        }
        int pid = (int)pipePid;

        ServiceEvidence service = QueryService(policy.ServiceName);
        if (!string.IsNullOrEmpty(service.ErrorCode))
        {
            return new PipeServerEvidence
            {
                PipePidAvailable = true,
                PipeServerPid = pid,
                ServiceErrorCode = service.ErrorCode,
                ServiceErrorMessage = service.ErrorMessage
            };
        }

        ProcessEvidence proc = QueryProcess(pid);
        return new PipeServerEvidence
        {
            PipePidAvailable = true,
            PipeServerPid = pid,
            ServiceState = service.State,
            ServiceType = service.Type,
            ServicePid = service.ProcessId,
            ServiceBinaryPath = service.BinaryPath,
            ServiceStartName = service.StartName,
            ProcessQueryAvailable = proc.QueryAvailable,
            ProcessErrorCode = proc.ErrorCode,
            ProcessErrorMessage = proc.ErrorMessage,
            ProcessIdMatches = proc.IdMatches,
            ProcessAlive = proc.Alive,
            ProcessCreationTime = proc.CreationTime,
            ProcessSessionId = proc.SessionId,
            ProcessImagePath = proc.ImagePath
        };
    }

    private sealed class ServiceEvidence
    {
        public string ErrorCode = "";
        public string ErrorMessage = "";
        public uint State;
        public uint Type;
        public int ProcessId;
        public string BinaryPath = "";
        public string StartName = "";
    }

    private sealed class ProcessEvidence
    {
        public bool QueryAvailable;
        public string ErrorCode = "";
        public string ErrorMessage = "";
        public bool IdMatches;
        public bool Alive;
        public long CreationTime;
        public uint SessionId;
        public string ImagePath = "";
    }

    private static ServiceEvidence QueryService(string serviceName)
    {
        IntPtr scm = WindowsNative.OpenSCManagerW(null, null, WindowsNative.SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero)
        {
            int err = Marshal.GetLastWin32Error();
            return new ServiceEvidence
            {
                ErrorCode = err == WindowsNative.ERROR_ACCESS_DENIED ? "scm-access-denied" : "scm-unavailable",
                ErrorMessage = new Win32Exception(err).Message
            };
        }
        try
        {
            IntPtr svc = WindowsNative.OpenServiceW(scm, serviceName,
                WindowsNative.SERVICE_QUERY_STATUS | WindowsNative.SERVICE_QUERY_CONFIG);
            if (svc == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                string code = err switch
                {
                    WindowsNative.ERROR_ACCESS_DENIED => "scm-access-denied",
                    WindowsNative.ERROR_SERVICE_DOES_NOT_EXIST => "service-not-found",
                    _ => "service-open-failed"
                };
                return new ServiceEvidence { ErrorCode = code, ErrorMessage = new Win32Exception(err).Message };
            }
            try
            {
                int statusSize = Marshal.SizeOf<WindowsNative.SERVICE_STATUS_PROCESS>();
                IntPtr statusBuf = Marshal.AllocHGlobal(statusSize);
                try
                {
                    if (!WindowsNative.QueryServiceStatusEx(svc, WindowsNative.SC_STATUS_PROCESS_INFO,
                            statusBuf, (uint)statusSize, out _))
                    {
                        int err = Marshal.GetLastWin32Error();
                        return new ServiceEvidence { ErrorCode = "service-status-failed", ErrorMessage = new Win32Exception(err).Message };
                    }
                    var status = Marshal.PtrToStructure<WindowsNative.SERVICE_STATUS_PROCESS>(statusBuf);

                    uint needed = 0;
                    WindowsNative.QueryServiceConfigW(svc, IntPtr.Zero, 0, out needed);
                    int cfgErr = Marshal.GetLastWin32Error();
                    if (needed == 0)
                    {
                        return new ServiceEvidence { ErrorCode = "service-config-failed", ErrorMessage = new Win32Exception(cfgErr).Message };
                    }
                    IntPtr cfgBuf = Marshal.AllocHGlobal((int)needed);
                    try
                    {
                        if (!WindowsNative.QueryServiceConfigW(svc, cfgBuf, needed, out needed))
                        {
                            int err = Marshal.GetLastWin32Error();
                            return new ServiceEvidence { ErrorCode = "service-config-failed", ErrorMessage = new Win32Exception(err).Message };
                        }
                        var cfg = Marshal.PtrToStructure<WindowsNative.QUERY_SERVICE_CONFIG>(cfgBuf);
                        return new ServiceEvidence
                        {
                            State = status.dwCurrentState,
                            Type = status.dwServiceType,
                            ProcessId = status.dwProcessId > int.MaxValue ? 0 : (int)status.dwProcessId,
                            BinaryPath = Marshal.PtrToStringUni(cfg.lpBinaryPathName) ?? "",
                            StartName = Marshal.PtrToStringUni(cfg.lpServiceStartName) ?? ""
                        };
                    }
                    finally { Marshal.FreeHGlobal(cfgBuf); }
                }
                finally { Marshal.FreeHGlobal(statusBuf); }
            }
            finally { WindowsNative.CloseServiceHandle(svc); }
        }
        finally { WindowsNative.CloseServiceHandle(scm); }
    }

    private static ProcessEvidence QueryProcess(int pid)
    {
        using SafeProcessHandle h = WindowsNative.OpenProcess(WindowsNative.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h.IsInvalid || h.IsClosed)
        {
            int err = Marshal.GetLastWin32Error();
            string code = err switch
            {
                WindowsNative.ERROR_ACCESS_DENIED => "process-access-denied",
                WindowsNative.ERROR_INVALID_PARAMETER => "process-missing",
                _ => "process-open-failed"
            };
            return new ProcessEvidence { ErrorCode = code, ErrorMessage = new Win32Exception(err).Message };
        }

        uint actualPid = WindowsNative.GetProcessId(h);
        if (actualPid == 0)
        {
            int err = Marshal.GetLastWin32Error();
            return new ProcessEvidence { ErrorCode = "process-id-failed", ErrorMessage = new Win32Exception(err).Message };
        }

        var sb = new StringBuilder(32768);
        uint len = (uint)sb.Capacity;
        if (!WindowsNative.QueryFullProcessImageNameW(h, 0, sb, ref len))
        {
            int err = Marshal.GetLastWin32Error();
            return new ProcessEvidence
            {
                QueryAvailable = false,
                IdMatches = actualPid == (uint)pid,
                ErrorCode = err == WindowsNative.ERROR_ACCESS_DENIED ? "process-access-denied" : "process-image-failed",
                ErrorMessage = new Win32Exception(err).Message
            };
        }

        if (!WindowsNative.GetProcessTimes(h, out var creation, out _, out _, out _))
        {
            int err = Marshal.GetLastWin32Error();
            return new ProcessEvidence
            {
                QueryAvailable = false,
                IdMatches = actualPid == (uint)pid,
                ErrorCode = err == WindowsNative.ERROR_ACCESS_DENIED ? "process-access-denied" : "process-times-failed",
                ErrorMessage = new Win32Exception(err).Message
            };
        }

        if (!WindowsNative.GetExitCodeProcess(h, out uint exitCode))
        {
            int err = Marshal.GetLastWin32Error();
            return new ProcessEvidence
            {
                QueryAvailable = false,
                IdMatches = actualPid == (uint)pid,
                ErrorCode = err == WindowsNative.ERROR_ACCESS_DENIED ? "process-access-denied" : "process-exit-failed",
                ErrorMessage = new Win32Exception(err).Message
            };
        }

        if (!WindowsNative.ProcessIdToSessionId((uint)pid, out uint sessionId))
        {
            int err = Marshal.GetLastWin32Error();
            return new ProcessEvidence
            {
                QueryAvailable = false,
                IdMatches = actualPid == (uint)pid,
                ErrorCode = "process-session-failed",
                ErrorMessage = new Win32Exception(err).Message
            };
        }

        return new ProcessEvidence
        {
            QueryAvailable = true,
            IdMatches = actualPid == (uint)pid,
            Alive = exitCode == WindowsNative.STILL_ACTIVE,
            CreationTime = FileTimeToLong(creation),
            SessionId = sessionId,
            ImagePath = sb.ToString()
        };
    }

    private static long FileTimeToLong(WindowsNative.FILETIME ft)
        => ((long)ft.dwHighDateTime << 32) | ft.dwLowDateTime;
}

internal static class WindowsServiceControl
{
    public static ServicePresence QueryServicePresence(string serviceName, out string error)
    {
        error = "";
        IntPtr scm = WindowsNative.OpenSCManagerW(null, null, WindowsNative.SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero)
        {
            int err = Marshal.GetLastWin32Error();
            error = err == WindowsNative.ERROR_ACCESS_DENIED
                ? "Akses ke Service Control Manager ditolak."
                : "Service Control Manager tidak tersedia: " + new Win32Exception(err).Message;
            return ServicePresence.Unavailable;
        }
        try
        {
            IntPtr svc = WindowsNative.OpenServiceW(scm, serviceName, WindowsNative.SERVICE_QUERY_STATUS);
            if (svc == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                if (err == WindowsNative.ERROR_SERVICE_DOES_NOT_EXIST)
                    return ServicePresence.NotInstalled;
                error = err == WindowsNative.ERROR_ACCESS_DENIED
                    ? "Akses query status layanan EC ditolak."
                    : "Status layanan EC tidak dapat diverifikasi: " + new Win32Exception(err).Message;
                return ServicePresence.Unavailable;
            }
            WindowsNative.CloseServiceHandle(svc);
            return ServicePresence.Installed;
        }
        finally
        {
            WindowsNative.CloseServiceHandle(scm);
        }
    }
}

internal static class WindowsNative
{
    public const uint SC_MANAGER_CONNECT = 0x0001;
    public const uint SERVICE_QUERY_CONFIG = 0x0001;
    public const uint SERVICE_QUERY_STATUS = 0x0004;
    public const int SC_STATUS_PROCESS_INFO = 0;
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    public const uint STILL_ACTIVE = 259;
    public const int ERROR_ACCESS_DENIED = 5;
    public const int ERROR_INVALID_PARAMETER = 87;
    public const int ERROR_INSUFFICIENT_BUFFER = 122;
    public const int ERROR_SERVICE_DOES_NOT_EXIST = 1060;

    [StructLayout(LayoutKind.Sequential)]
    public struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SERVICE_STATUS_PROCESS
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
        public uint dwProcessId;
        public uint dwServiceFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct QUERY_SERVICE_CONFIG
    {
        public uint dwServiceType;
        public uint dwStartType;
        public uint dwErrorControl;
        public IntPtr lpBinaryPathName;
        public IntPtr lpLoadOrderGroup;
        public uint dwTagId;
        public IntPtr lpDependencies;
        public IntPtr lpServiceStartName;
        public IntPtr lpDisplayName;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint serverProcessId);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr OpenSCManagerW(string machineName, string databaseName, uint desiredAccess);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr OpenServiceW(IntPtr scManager, string serviceName, uint desiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseServiceHandle(IntPtr serviceHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool QueryServiceStatusEx(IntPtr service, int infoLevel, IntPtr buffer, uint bufferSize, out uint bytesNeeded);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool QueryServiceConfigW(IntPtr service, IntPtr serviceConfig, uint bufferSize, out uint bytesNeeded);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern SafeProcessHandle OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern uint GetProcessId(SafeProcessHandle process);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags, StringBuilder exeName, ref uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetProcessTimes(SafeProcessHandle process, out FILETIME creationTime, out FILETIME exitTime,
        out FILETIME kernelTime, out FILETIME userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);
}

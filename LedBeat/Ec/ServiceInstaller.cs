using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;

namespace LedBeat.Ec;

public static class ServiceInstaller
{
    public static bool IsAdmin()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static bool IsServiceInstalled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + EcProtocol.ServiceName);
            return key != null;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsServiceRunning()
    {
        try
        {
            using var sc = new ServiceController(EcProtocol.ServiceName);
            return sc.Status == ServiceControllerStatus.Running;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsServiceAvailable(int timeoutMs = 500)
    {
        var presence = WindowsServiceControl.QueryServicePresence(EcProtocol.ServiceName, out _);
        if (presence == ServicePresence.NotInstalled) return false;
        if (presence == ServicePresence.Unavailable)
            throw new PipeServerTrustException("scm-unavailable",
                "Layanan EC tidak dapat diverifikasi karena Service Control Manager tidak tersedia atau akses ditolak.");
        try
        {
            using var pipe = PipeEcClient.Connect(timeoutMs);
            if (pipe == null)
                throw new PipeServerTrustException("service-pipe-unavailable",
                    "Layanan EC terpasang tetapi pipa layanan belum tersedia/tidak dapat diverifikasi.");
            if (!pipe.Ping())
                throw new PipeServerTrustException("service-ping-failed",
                    "Layanan EC terpasang tetapi tidak merespons dengan benar.");
            return true;
        }
        catch (PipeServerTrustException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new PipeServerTrustException("service-unavailable",
                "Layanan EC terpasang tetapi tidak dapat diverifikasi: " + ex.Message, ex);
        }
    }

    public static DirectorySecurity BuildSecureDataDirectorySecurity()
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        return security;
    }

    public static void EnsureSecureDataDirectory(string dataDir)
    {
        if (string.IsNullOrWhiteSpace(dataDir)) throw new EcException("Direktori data layanan tidak valid.");
        string full = Path.GetFullPath(dataDir);
        if (Directory.Exists(full))
        {
            var info = new DirectoryInfo(full);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new EcException("Direktori data layanan tidak boleh berupa reparse point.");
        }
        else
        {
            Directory.CreateDirectory(full);
        }
        var dir = new DirectoryInfo(full);
        dir.SetAccessControl(BuildSecureDataDirectorySecurity());
    }

    public static string ValidateServiceTargetPath(string target, string dataDir)
    {
        if (string.IsNullOrWhiteSpace(target)) throw new EcException("Path executable layanan tidak valid.");
        if (string.IsNullOrWhiteSpace(dataDir)) throw new EcException("Direktori data layanan tidak valid.");
        string fullDir = Path.GetFullPath(dataDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string fullTarget = Path.GetFullPath(target);
        string prefix = fullDir + Path.DirectorySeparatorChar;
        if (!fullTarget.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new EcException("Target layanan harus berada di dalam direktori data layanan.");
        if (string.Equals(Path.GetFileName(fullTarget), "LedBeatService.exe", StringComparison.OrdinalIgnoreCase) == false)
            throw new EcException("Nama executable layanan tidak valid.");
        return fullTarget;
    }

    public static string BuildServiceBinPath(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) throw new EcException("Path executable layanan tidak valid.");
        if (target.IndexOf('"') >= 0 || target.IndexOf('\r') >= 0 || target.IndexOf('\n') >= 0)
            throw new EcException("Path executable layanan mengandung karakter tidak aman.");
        return $"\"{Path.GetFullPath(target)}\" --service";
    }

    public static void CopyFileAtomic(string source, string target)
    {
        if (string.IsNullOrWhiteSpace(source) || !File.Exists(source))
            throw new EcException("Sumber executable layanan tidak ditemukan.");
        if (string.IsNullOrWhiteSpace(target)) throw new EcException("Target executable layanan tidak valid.");
        string fullTarget = Path.GetFullPath(target);
        string dir = Path.GetDirectoryName(fullTarget);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string temp = fullTarget + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            File.Copy(source, temp, false);
            if (File.Exists(fullTarget))
            {
                string backup = fullTarget + ".bak";
                try { if (File.Exists(backup)) File.Delete(backup); } catch { }
                File.Replace(temp, fullTarget, backup, true);
                try { if (File.Exists(backup)) File.Delete(backup); } catch { }
            }
            else
            {
                File.Move(temp, fullTarget);
            }
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }

    /// <summary>Install (or update) the EC service from the currently running executable. Requires admin.</summary>
    public static void Install()
    {
        if (!IsAdmin())
            throw new EcException("Pemasangan layanan membutuhkan hak Administrator.");

        string source = Environment.ProcessPath;
        if (string.IsNullOrEmpty(source) || !File.Exists(source))
            throw new EcException("Lokasi LedBeat.exe tidak ditemukan.");

        EnsureSecureDataDirectory(EcProtocol.DataDir);
        OperatorIdentityStore.Save(EcProtocol.DataDir, OperatorIdentityStore.GetCurrentUserSid());

        RunSc("stop", EcProtocol.ServiceName);
        WaitForStopped(5000);

        string target = ValidateServiceTargetPath(EcProtocol.ServiceExePath, EcProtocol.DataDir);
        if (!string.Equals(Path.GetFullPath(source), target, StringComparison.OrdinalIgnoreCase))
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    CopyFileAtomic(source, target);
                    break;
                }
                catch (IOException) when (attempt < 9)
                {
                    Thread.Sleep(400);
                }
                catch (UnauthorizedAccessException) when (attempt < 9)
                {
                    Thread.Sleep(400);
                }
            }
        }

        string binPath = BuildServiceBinPath(target);
        if (IsServiceInstalled())
        {
            var cfg = RunSc("config", EcProtocol.ServiceName, "binPath=", binPath, "start=", "auto", "DisplayName=", EcProtocol.ServiceDisplayName);
            if (cfg.code != 0) throw new EcException("sc config gagal: " + cfg.output.Trim());
        }
        else
        {
            var create = RunSc("create", EcProtocol.ServiceName, "binPath=", binPath, "start=", "auto", "DisplayName=", EcProtocol.ServiceDisplayName);
            if (create.code != 0) throw new EcException("sc create gagal: " + create.output.Trim());
        }
        RunSc("description", EcProtocol.ServiceName, EcProtocol.ServiceDescription);

        var start = RunSc("start", EcProtocol.ServiceName);
        if (start.code != 0 && !IsServiceRunning())
            throw new EcException("sc start gagal: " + start.output.Trim());

        PipeServerTrustException lastTrust = null;
        for (int i = 0; i < 30; i++)
        {
            try
            {
                if (IsServiceAvailable(300)) return;
                lastTrust = null;
            }
            catch (PipeServerTrustException ex)
            {
                lastTrust = ex;
            }
            Thread.Sleep(200);
        }
        if (lastTrust != null) throw lastTrust;
        throw new EcException("Layanan terpasang tetapi belum merespons. Periksa " + EcProtocol.LogPath);
    }

    public static void Uninstall()
    {
        if (!IsAdmin())
            throw new EcException("Menghapus layanan membutuhkan hak Administrator.");
        RunSc("stop", EcProtocol.ServiceName);
        WaitForStopped(5000);
        RunSc("delete", EcProtocol.ServiceName);
        try
        {
            if (File.Exists(EcProtocol.ServiceExePath))
            {
                Thread.Sleep(500);
                File.Delete(EcProtocol.ServiceExePath);
            }
        }
        catch { }
    }

    /// <summary>Launch this executable elevated with --install-service and wait for it to finish.</summary>
    public static bool InstallWithElevation(out int exitCode)
    {
        exitCode = -1;
        try
        {
            string exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--install-service",
                UseShellExecute = true,
                Verb = "runas"
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            p.WaitForExit();
            exitCode = p.ExitCode;
            return exitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static void WaitForStopped(int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            try
            {
                using var sc = new ServiceController(EcProtocol.ServiceName);
                if (sc.Status == ServiceControllerStatus.Stopped) return;
            }
            catch
            {
                return;
            }
            Thread.Sleep(150);
        }
    }

    private static (int code, string output) RunSc(params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "sc.exe",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p == null) return (-1, "sc.exe gagal dijalankan");
            string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
            return (p.ExitCode, output);
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
    }
}

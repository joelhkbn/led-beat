using System.Diagnostics;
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
        if (!IsServiceInstalled()) return false;
        try
        {
            using var pipe = PipeEcClient.Connect(timeoutMs);
            return pipe != null && pipe.Ping();
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Install (or update) the EC service from the currently running executable. Requires admin.</summary>
    public static void Install()
    {
        if (!IsAdmin())
            throw new EcException("Pemasangan layanan membutuhkan hak Administrator.");

        Directory.CreateDirectory(EcProtocol.DataDir);
        string source = Environment.ProcessPath;
        if (string.IsNullOrEmpty(source) || !File.Exists(source))
            throw new EcException("Lokasi LedBeat.exe tidak ditemukan.");

        RunSc("stop", EcProtocol.ServiceName);
        WaitForStopped(5000);

        string target = EcProtocol.ServiceExePath;
        if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    File.Copy(source, target, true);
                    break;
                }
                catch (IOException) when (attempt < 9)
                {
                    Thread.Sleep(400);
                }
            }
        }

        string binPath = $"\"{target}\" --service";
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

        for (int i = 0; i < 30; i++)
        {
            if (IsServiceAvailable(300)) return;
            Thread.Sleep(200);
        }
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

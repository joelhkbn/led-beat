using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using LedBeat.Audio;
using LedBeat.Ec;
using LedBeat.Update;

namespace LedBeat;

internal static class Program
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegisterWindowMessage(string lpString);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool AllowSetForegroundWindow(uint dwProcessId);

    private static readonly IntPtr HwndBroadcast = new(0xFFFF);

    private static Mutex AcquireGuiMutex()
    {
        var mutex = new Mutex(false, @"Local\LedBeat.Gui.Instance");
        bool first;
        try
        {
            first = mutex.WaitOne(0, false);
        }
        catch (AbandonedMutexException)
        {
            first = true;
        }
        if (first) return mutex;
        mutex.Dispose();
        return null;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string cmd = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : "";

        if (cmd == "--service")
        {
            ServiceBase.Run(new LedBeatEcService());
            return 0;
        }

        if (cmd == "--service-console")
        {
            return RunServiceConsole();
        }

        if (cmd == "--install-service")
        {
            if (!IsAdmin())
            {
                RelaunchElevated(args);
                return 0;
            }
            try
            {
                ServiceInstaller.Install();
                return 0;
            }
            catch (Exception ex)
            {
                LogInstallError(ex);
                return 1;
            }
        }

        if (cmd == "--uninstall-service")
        {
            if (!IsAdmin())
            {
                RelaunchElevated(args);
                return 0;
            }
            try
            {
                ServiceInstaller.Uninstall();
                return 0;
            }
            catch (Exception ex)
            {
                LogInstallError(ex);
                return 1;
            }
        }

        bool simulation = args.Any(a => string.Equals(a, "--simulate", StringComparison.OrdinalIgnoreCase));
        bool preview = !simulation && args.Any(a => string.Equals(a, "--preview", StringComparison.OrdinalIgnoreCase));
        if (args.Length > 0 && !preview && !simulation)
        {
            if (cmd is "--selftest" or "--audio-test" or "--diag" or "--test-blink" or "--check-update" or "--help" or "-h" or "/?")
            {
                AttachConsole(-1);
                if (cmd is "--diag" or "--test-blink" && !IsAdmin())
                {
                    bool available;
                    try
                    {
                        available = ServiceInstaller.IsServiceAvailable(400);
                    }
                    catch (PipeServerTrustException ex)
                    {
                        Console.WriteLine("Layanan EC tidak dapat diverifikasi: " + ex.Message);
                        return 1;
                    }
                    if (!available)
                    {
                        if (RelaunchElevated(args)) return 0;
                        Console.WriteLine("Butuh layanan LED Beat (--install-service) atau hak Administrator.");
                        return 5;
                    }
                }
                return RunCli(args);
            }
        }

        Mutex guiMutex = null;
        if (!preview && !simulation)
        {
            guiMutex = AcquireGuiMutex();
            if (guiMutex == null)
            {
                AllowSetForegroundWindow(0xFFFFFFFF);
                int msg = RegisterWindowMessage("LedBeat.ShowExistingInstance");
                if (msg != 0) PostMessage(HwndBroadcast, (uint)msg, IntPtr.Zero, IntPtr.Zero);
                return 0;
            }
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            Application.Run(new MainForm(preview, simulation));
        }
        finally
        {
            if (guiMutex != null)
            {
                try { guiMutex.ReleaseMutex(); } catch { }
                guiMutex.Dispose();
            }
        }
        return 0;
    }

    private static int RunServiceConsole()
    {
        AttachConsole(-1);
        var host = new EcServiceHost();
        host.Start();
        Console.WriteLine("LED Beat EC service console berjalan. Tekan Ctrl+C untuk berhenti.");
        var wait = new ManualResetEventSlim(false);
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            wait.Set();
        };
        wait.Wait();
        host.Dispose();
        return 0;
    }

    private static void LogInstallError(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(EcProtocol.DataDir);
            File.AppendAllText(Path.Combine(EcProtocol.DataDir, "install.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {ex}{Environment.NewLine}");
        }
        catch { }
    }

    private static bool IsAdmin() => ServiceInstaller.IsAdmin();

    private static bool RelaunchElevated(string[] args)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = true,
                Verb = "runas",
                Arguments = string.Join(" ", args.Select(a => "\"" + a.Replace("\"", "\\\"") + "\""))
            };
            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static int RunCli(string[] args)
    {
        string cmd = args[0].Trim().ToLowerInvariant();
        try
        {
            switch (cmd)
            {
                case "--help":
                case "-h":
                case "/?":
                    Console.WriteLine("LED Beat — kontrol lampu keyboard ADVAN Work Plus 1701 (ITE IT5570E)");
                    Console.WriteLine("  LedBeat.exe                      Buka aplikasi GUI");
                    Console.WriteLine("  LedBeat.exe --install-service    Pasang/perbarui layanan EC (butuh admin sekali, GUI jadi tanpa UAC)");
                    Console.WriteLine("  LedBeat.exe --uninstall-service  Hapus layanan EC (butuh admin)");
                    Console.WriteLine("  LedBeat.exe --diag               Tampilkan info EC dan register");
                    Console.WriteLine("  LedBeat.exe --test-blink         Tes pola lampu (off/redup/terang/kedip) lalu pulihkan");
                    Console.WriteLine("  LedBeat.exe --selftest           Tes algoritma deteksi beat dengan sinyal sintetis");
                    Console.WriteLine("  LedBeat.exe --audio-test         Tes tangkap audio loopback low-latency 1,5 detik");
                    Console.WriteLine("  LedBeat.exe --check-update       Cek rilis terbaru di GitHub");
                    Console.WriteLine("  LedBeat.exe --preview            Buka UI tanpa akses EC (pratinjau tampilan)");
                    Console.WriteLine("  LedBeat.exe --simulate           Buka mode Coba tanpa lampu (simulasi beat sintetis, tanpa EC/audio)");
                    return 0;

                case "--diag":
                {
                    using var led = EcClient.Open();
                    var s = led.ReadSnapshot();
                    Console.WriteLine($"EC: {led.Info}" + (led.IsServiceBacked ? " [via layanan, tanpa UAC]" : ""));
                    Console.WriteLine($"KBLT(0x0409)   = 0x{s.Kblt:X2}");
                    Console.WriteLine($"GPCRA1(0x1611) = 0x{s.Gpcra1:X2} ({(s.PwmMuxActive ? "PWM1/AltFunc" : "GPIO/nonaktif")})");
                    Console.WriteLine($"DCR1(0x1803)   = 0x{s.Dcr1:X2} ({s.BrightnessPercent}% dari CTR0)");
                    Console.WriteLine($"CTR0(0x1801)   = 0x{s.Ctr0:X2}");
                    Console.WriteLine($"ZTIER(0x1823)  = 0x{s.Ztier:X2} (clock PWM {(((s.Ztier & 0x02) != 0) ? "ON" : "OFF")})");
                    return 0;
                }

                case "--test-blink":
                {
                    using var led = EcClient.Open();
                    Console.WriteLine($"EC: {led.Info}" + (led.IsServiceBacked ? " [via layanan, tanpa UAC]" : ""));
                    led.RunTestPattern(msg => Console.WriteLine(msg));
                    return 0;
                }

                case "--selftest":
                    return BeatSelfTest.Run(Console.WriteLine);

                case "--audio-test":
                    return RunAudioTest();

                case "--check-update":
                {
                    var info = UpdateChecker.CheckLatestAsync().GetAwaiter().GetResult();
                    if (info == null)
                        Console.WriteLine($"LED Beat v{UpdateChecker.CurrentVersionText} sudah versi terbaru.");
                    else
                        Console.WriteLine($"Update tersedia: v{info.VersionText} — {info.ReleaseUrl}");
                    return 0;
                }

                default:
                    Console.WriteLine("Perintah tidak dikenal. Pakai --help.");
                    return 2;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("ERROR: " + ex.Message);
            return 1;
        }
    }

    private static int RunAudioTest()
    {
        var devices = AudioEngine.EnumerateDevices();
        Console.WriteLine($"Perangkat audio terdeteksi: {devices.Count}");
        var loop = devices.FirstOrDefault(d => d.Loopback);
        if (loop == null)
        {
            Console.WriteLine("ERROR: tidak ada perangkat output untuk loopback.");
            return 1;
        }
        Console.WriteLine($"Loopback: {loop.DisplayName}");

        using var engine = new AudioEngine(loop.Device, true);
        int chunks = 0, totalBytes = 0;
        var times = new List<long>();
        var sw = Stopwatch.StartNew();
        long lastChunkMs = 0;
        engine.MonoSamples += (_, count) =>
        {
            chunks++;
            totalBytes += count * 4;
            long t = sw.ElapsedMilliseconds;
            times.Add(t - lastChunkMs);
            lastChunkMs = t;
        };
        engine.Error += msg => Console.WriteLine("Audio error: " + msg);
        engine.Start();
        Console.WriteLine($"Format: {engine.SampleRate} Hz, {engine.Channels} ch");
        Thread.Sleep(1500);
        engine.Stop();

        if (times.Count > 1) times.RemoveAt(0);
        double avgGap = times.Count > 0 ? times.Average() : 0;
        Console.WriteLine($"Chunk audio diterima: {chunks}, total {totalBytes / 1024.0:0.0} KB, rata-rata jarak callback {avgGap:0.0} ms");
        if (chunks < 5)
        {
            Console.WriteLine("FAIL: audio loopback tidak mengalir.");
            return 1;
        }
        Console.WriteLine("AUDIO TEST OK");
        return 0;
    }
}

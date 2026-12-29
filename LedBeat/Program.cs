using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using LedBeat.Audio;
using LedBeat.Ec;

namespace LedBeat;

internal static class Program
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    [STAThread]
    private static int Main(string[] args)
    {
        bool preview = args.Any(a => string.Equals(a, "--preview", StringComparison.OrdinalIgnoreCase));
        if (args.Length > 0 && !preview)
        {
            string cmd = args[0].Trim().ToLowerInvariant();
            if (cmd is "--selftest" or "--audio-test" or "--diag" or "--test-blink" or "--help" or "-h" or "/?")
            {
                AttachConsole(-1);
                if (cmd is "--diag" or "--test-blink" && !IsAdmin())
                {
                    if (RelaunchElevated(args)) return 0;
                    Console.WriteLine("Butuh hak Administrator. Jalankan dari terminal elevated.");
                    return 5;
                }
                return RunCli(args);
            }
        }

        if (!preview && !IsAdmin())
        {
            if (RelaunchElevated(args)) return 0;
            MessageBox.Show("LED Beat membutuhkan hak Administrator untuk mengakses EC.\nKlik kanan → Run as administrator.",
                "LED Beat", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 5;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm(preview));
        return 0;
    }

    private static bool IsAdmin()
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
                    Console.WriteLine("  LedBeat.exe                 Buka aplikasi GUI (UAC)");
                    Console.WriteLine("  LedBeat.exe --diag          Tampilkan info EC dan register");
                    Console.WriteLine("  LedBeat.exe --test-blink    Tes pola lampu (off/redup/terang/kedip) lalu pulihkan");
                    Console.WriteLine("  LedBeat.exe --selftest      Tes algoritma deteksi beat dengan sinyal sintetis");
                    Console.WriteLine("  LedBeat.exe --audio-test    Tes tangkap audio loopback low-latency 1,5 detik");
                    Console.WriteLine("  LedBeat.exe --preview       Buka UI tanpa akses EC (pratinjau tampilan)");
                    return 0;

                case "--diag":
                {
                    using var led = LedController.Open();
                    var s = led.ReadSnapshot();
                    Console.WriteLine($"EC: {led.Info}");
                    Console.WriteLine($"KBLT(0x0409)   = 0x{s.Kblt:X2}");
                    Console.WriteLine($"GPCRA1(0x1611) = 0x{s.Gpcra1:X2} ({(s.PwmMuxActive ? "PWM1/AltFunc" : "GPIO/nonaktif")})");
                    Console.WriteLine($"DCR1(0x1803)   = 0x{s.Dcr1:X2} ({s.BrightnessPercent}% dari CTR0)");
                    Console.WriteLine($"CTR0(0x1801)   = 0x{s.Ctr0:X2}");
                    Console.WriteLine($"ZTIER(0x1823)  = 0x{s.Ztier:X2} (clock PWM {(((s.Ztier & 0x02) != 0) ? "ON" : "OFF")})");
                    return 0;
                }

                case "--test-blink":
                {
                    using var led = LedController.Open();
                    Console.WriteLine($"EC: {led.Info}");
                    led.RunTestPattern(msg => Console.WriteLine(msg));
                    return 0;
                }

                case "--selftest":
                    return BeatSelfTest.Run(Console.WriteLine);

                case "--audio-test":
                    return RunAudioTest();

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

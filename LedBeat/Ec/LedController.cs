using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace LedBeat.Ec;

public sealed class EcException : Exception
{
    public EcException(string message) : base(message) { }
}

public sealed class LedSnapshot
{
    public byte Kblt;
    public byte Gpcra1;
    public byte Dcr1;
    public byte Ctr0;
    public byte Ztier;

    public bool PwmMuxActive => (Gpcra1 & 0xC0) == 0x00;
    public int BrightnessPercent => Ctr0 == 0 ? 0 : Math.Min(100, (int)Math.Round(Dcr1 * 100.0 / (Ctr0 + 1)));
}

/// <summary>
/// Controls the keyboard backlight on an ITE IT5570E embedded controller through
/// PawnIO's signed LpcIO module (Super I/O indirect access at 0x4E/0x4F or 0x2E/0x2F).
/// </summary>
public sealed class LedController : IDisposable
{
    public const ushort RegChipId1 = 0x2000;
    public const ushort RegChipId2 = 0x2001;
    public const ushort RegChipVer = 0x2002;

    public const ushort RegKblt = 0x0409;   // keyboard backlight level mirrored for ACPI
    public const ushort RegGpcra1 = 0x1611; // GPA1 pin control: 0x00 = PWM1 alt-func, 0x40 = GPIO
    public const ushort RegCtr0 = 0x1801;   // PWM cycle time for channels 0-3 (0xB8)
    public const ushort RegDcr1 = 0x1803;   // PWM channel 1 duty cycle (keyboard backlight)
    public const ushort RegZtier = 0x1823;  // PWM clock control (bit 1 = PCCE)

    public const byte DutyOff = 0x00;
    public const byte DutyDim = 0x5C;
    public const byte DutyMax = 0xB8;

    private const byte GpcraModeMask = 0xC0;
    private const byte GpcraGpioMode = 0x40;
    private const byte GpcraPwmMode = 0x00;

    private readonly object _sync = new();
    private readonly PawnIo _pawn;
    private readonly byte[] _blob;
    private IntPtr _handle;
    private bool _loaded;
    private bool _disposed;

    public int Slot { get; private set; } = -1;
    public byte ChipId1 { get; private set; }
    public byte ChipId2 { get; private set; }
    public byte ChipRevision { get; private set; }
    public string ChipName => $"ITE IT{ChipId1:X2}{ChipId2:X2}";
    public string Info => $"{ChipName} rev 0x{ChipRevision:X2} (port 0x{(Slot == 0 ? 0x2E : 0x4E):X2})";

    public bool Controlling { get; private set; }
    private byte _origGpcra1;
    private byte _origDcr1;
    private byte _lastDuty;
    private bool _pwmMuxSet;
    private long _lastMuxCheckMs;

    private LedController(PawnIo pawn, byte[] blob)
    {
        _pawn = pawn;
        _blob = blob;
    }

    public static LedController Open()
    {
        var dllPath = PawnIo.FindLibrary();
        if (dllPath == null)
            throw new EcException("PawnIOLib.dll tidak ditemukan. Pastikan PawnIO terpasang (https://pawnio.eu).");

        var pawn = PawnIo.Load(dllPath);
        var blob = LoadEmbeddedModule();
        var ctrl = new LedController(pawn, blob);
        ctrl.Initialize();
        return ctrl;
    }

    private static byte[] LoadEmbeddedModule()
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream("LedBeat.LpcIO.bin")
            ?? throw new EcException("Modul LpcIO.bin tidak ada di dalam aplikasi.");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    private void Initialize()
    {
        int hr = _pawn.Open(out _handle);
        if (hr < 0)
            throw new EcException($"pawnio_open gagal (0x{hr:X8}). Jalankan aplikasi sebagai Administrator.");

        hr = _pawn.Load(_handle, _blob);
        if (hr < 0)
            throw new EcException($"pawnio_load modul LpcIO gagal (0x{hr:X8}).");

        _loaded = true;

        for (int slot = 0; slot <= 1; slot++)
        {
            try
            {
                SelectSlot(slot);
                byte id1 = ReadAbsRaw(RegChipId1);
                byte id2 = ReadAbsRaw(RegChipId2);
                byte ver = ReadAbsRaw(RegChipVer);
                if (id1 is 0x55 or 0x81 or 0x85 or 0x89 or 0x90)
                {
                    Slot = slot;
                    ChipId1 = id1;
                    ChipId2 = id2;
                    ChipRevision = ver;
                    return;
                }
            }
            catch
            {
                // try the next slot
            }
        }

        throw new EcException("Chip EC ITE tidak terdeteksi di port 0x2E/0x2F maupun 0x4E/0x4F.");
    }

    public LedSnapshot ReadSnapshot()
    {
        lock (_sync)
        {
            return new LedSnapshot
            {
                Kblt = ReadAbsRaw(RegKblt),
                Gpcra1 = ReadAbsRaw(RegGpcra1),
                Dcr1 = ReadAbsRaw(RegDcr1),
                Ctr0 = ReadAbsRaw(RegCtr0),
                Ztier = ReadAbsRaw(RegZtier),
            };
        }
    }

    /// <summary>Take control of the PWM pin and start from the current brightness.</summary>
    public void BeginControl()
    {
        lock (_sync)
        {
            if (Controlling) return;
            _origGpcra1 = ReadAbsRaw(RegGpcra1);
            _origDcr1 = ReadAbsRaw(RegDcr1);
            _lastDuty = _origDcr1;
            WriteAbsRaw(RegGpcra1, (byte)((_origGpcra1 & ~GpcraModeMask) | GpcraPwmMode));
            _pwmMuxSet = true;
            Controlling = true;
        }
    }

    /// <summary>Set the PWM duty cycle (0x00..0xB8). Keeps the pin in PWM mode.</summary>
    public void SetDuty(byte duty)
    {
        if (duty > DutyMax) duty = DutyMax;
        lock (_sync)
        {
            if (!Controlling) BeginControl();
            if (!_pwmMuxSet)
            {
                byte cur = ReadAbsRaw(RegGpcra1);
                WriteAbsRaw(RegGpcra1, (byte)((cur & ~GpcraModeMask) | GpcraPwmMode));
                _pwmMuxSet = true;
            }
            if (duty == _lastDuty) return;
            WriteAbsRaw(RegDcr1, duty);
            _lastDuty = duty;
        }
    }

    /// <summary>Turn the LED fully off by switching the pin back to GPIO mode (same as EC firmware).</summary>
    public void SetOff()
    {
        lock (_sync)
        {
            if (!Controlling) BeginControl();
            if (!_pwmMuxSet) return;
            WriteAbsRaw(RegDcr1, DutyOff);
            byte cur = ReadAbsRaw(RegGpcra1);
            WriteAbsRaw(RegGpcra1, (byte)((cur & ~GpcraModeMask) | GpcraGpioMode));
            _pwmMuxSet = false;
            _lastDuty = DutyOff;
        }
    }

    /// <summary>Write the duty register directly while keeping PWM mode (used for pulse mode).</summary>
    public void SetDutyPwm(byte duty)
    {
        if (duty > DutyMax) duty = DutyMax;
        lock (_sync)
        {
            if (!Controlling) BeginControl();
            long now = Environment.TickCount64;
            if (!_pwmMuxSet || now - _lastMuxCheckMs > 250)
            {
                byte cur = ReadAbsRaw(RegGpcra1);
                if ((cur & GpcraModeMask) != GpcraPwmMode)
                    WriteAbsRaw(RegGpcra1, (byte)((cur & ~GpcraModeMask) | GpcraPwmMode));
                _pwmMuxSet = true;
                _lastMuxCheckMs = now;
            }
            if (duty == _lastDuty) return;
            WriteAbsRaw(RegDcr1, duty);
            _lastDuty = duty;
        }
    }

    /// <summary>Unconditionally set PWM mode and duty (used for manual slider so Fn+F9 overrides are undone).</summary>
    public void ForceDuty(byte duty)
    {
        if (duty > DutyMax) duty = DutyMax;
        lock (_sync)
        {
            if (!Controlling) BeginControl();
            byte cur = ReadAbsRaw(RegGpcra1);
            WriteAbsRaw(RegGpcra1, (byte)((cur & ~GpcraModeMask) | GpcraPwmMode));
            WriteAbsRaw(RegDcr1, duty);
            _pwmMuxSet = true;
            _lastMuxCheckMs = Environment.TickCount64;
            _lastDuty = duty;
        }
    }

    /// <summary>Restore the pin mux and duty cycle captured in BeginControl().</summary>
    public void EndControl()
    {
        lock (_sync)
        {
            if (!Controlling) return;
            try
            {
                WriteAbsRaw(RegDcr1, _origDcr1);
                WriteAbsRaw(RegGpcra1, _origGpcra1);
            }
            finally
            {
                Controlling = false;
                _pwmMuxSet = false;
                _lastDuty = _origDcr1;
            }
        }
    }

    /// <summary>Non-destructive hardware test: off, dim, bright, blink, then restore.</summary>
    public void RunTestPattern(Action<string> log)
    {
        lock (_sync)
        {
            var origGpcra = ReadAbsRaw(RegGpcra1);
            var origDcr = ReadAbsRaw(RegDcr1);
            var origKblt = ReadAbsRaw(RegKblt);
            var ctr = ReadAbsRaw(RegCtr0);
            log?.Invoke($"Sebelum tes: GPCRA1=0x{origGpcra:X2} DCR1=0x{origDcr:X2} CTR0=0x{ctr:X2} KBLT=0x{origKblt:X2}");

            try
            {
                WriteAbsRaw(RegGpcra1, (byte)((origGpcra & ~GpcraModeMask) | GpcraPwmMode));
                WriteAbsRaw(RegDcr1, DutyOff);
                Thread.Sleep(300);
                log?.Invoke($"Off   : DCR1=0x{ReadAbsRaw(RegDcr1):X2}");
                WriteAbsRaw(RegDcr1, DutyDim);
                Thread.Sleep(600);
                log?.Invoke($"Redup : DCR1=0x{ReadAbsRaw(RegDcr1):X2}");
                WriteAbsRaw(RegDcr1, DutyMax);
                Thread.Sleep(600);
                log?.Invoke($"Terang: DCR1=0x{ReadAbsRaw(RegDcr1):X2}");

                log?.Invoke("Kedip 5x (120ms on/off)");
                for (int i = 0; i < 5; i++)
                {
                    WriteAbsRaw(RegGpcra1, (byte)((origGpcra & ~GpcraModeMask) | GpcraPwmMode));
                    WriteAbsRaw(RegDcr1, DutyMax);
                    Thread.Sleep(120);
                    WriteAbsRaw(RegGpcra1, (byte)((origGpcra & ~GpcraModeMask) | GpcraGpioMode));
                    Thread.Sleep(120);
                }
            }
            finally
            {
                WriteAbsRaw(RegDcr1, origDcr);
                WriteAbsRaw(RegGpcra1, origGpcra);
                log?.Invoke($"Dipulihkan: GPCRA1=0x{ReadAbsRaw(RegGpcra1):X2} DCR1=0x{ReadAbsRaw(RegDcr1):X2}");
            }
        }
    }

    private void SelectSlot(int slot)
    {
        int hr = _pawn.Execute(_handle, "ioctl_select_slot", new ulong[] { (ulong)slot }, 1, Array.Empty<ulong>(), 0);
        if (hr < 0) throw new EcException($"ioctl_select_slot gagal (0x{hr:X8}).");
    }

    private byte SioIn(byte reg)
    {
        var output = new ulong[1];
        int hr = _pawn.Execute(_handle, "ioctl_superio_inb", new ulong[] { reg }, 1, output, 1);
        if (hr < 0) throw new EcException($"ioctl_superio_inb gagal (0x{hr:X8}).");
        return (byte)output[0];
    }

    private void SioOut(byte reg, byte value)
    {
        int hr = _pawn.Execute(_handle, "ioctl_superio_outb", new ulong[] { reg, value }, 2, Array.Empty<ulong>(), 0);
        if (hr < 0) throw new EcException($"ioctl_superio_outb gagal (0x{hr:X8}).");
    }

    private byte ReadAbsRaw(ushort addr)
    {
        SioOut(0x2E, 0x11);
        SioOut(0x2F, (byte)(addr >> 8));
        SioOut(0x2E, 0x10);
        SioOut(0x2F, (byte)(addr & 0xFF));
        SioOut(0x2E, 0x12);
        return SioIn(0x2F);
    }

    private void WriteAbsRaw(ushort addr, byte value)
    {
        SioOut(0x2E, 0x11);
        SioOut(0x2F, (byte)(addr >> 8));
        SioOut(0x2E, 0x10);
        SioOut(0x2F, (byte)(addr & 0xFF));
        SioOut(0x2E, 0x12);
        SioOut(0x2F, value);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { EndControl(); } catch { }
        if (_loaded && _handle != IntPtr.Zero)
        {
            try { _pawn.Close(_handle); } catch { }
            _handle = IntPtr.Zero;
            _loaded = false;
        }
    }
}

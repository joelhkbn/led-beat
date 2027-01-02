using System.Diagnostics;

namespace LedBeat.Ec;

public class EcException : Exception
{
    public EcException(string message) : base(message) { }
    public EcException(string message, Exception innerException) : base(message, innerException) { }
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

public interface ILedController : IDisposable
{
    int Slot { get; }
    byte ChipId1 { get; }
    byte ChipId2 { get; }
    byte ChipRevision { get; }
    string Info { get; }
    bool Controlling { get; }
    LedSnapshot ReadSnapshot();
    void BeginControl();
    void SetDutyPwm(byte duty);
    void ForceDuty(byte duty);
    void SetOff();
    void EndControl();
    void RunTestPattern(Action<string> log);
    void RecoverBaselineIfNeeded();
}

/// <summary>
/// Controls the keyboard backlight on an ITE IT5570E embedded controller through
/// PawnIO's signed LpcIO module (Super I/O indirect access at 0x4E/0x4F or 0x2E/0x2F).
/// Only the officially supported board/EC combination is allowed; validation is fail-closed.
/// </summary>
public sealed class LedController : ILedController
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
    private readonly IEcTransport _io;
    private readonly IBoardIdentityProvider _boardProvider;
    private readonly IEcBaselineStore _baselineStore;
    private readonly Func<long> _clock;
    private readonly Action<int> _sleep;
    private readonly int _maxWritesPerSecond;
    private long _rateWindowStartMs;
    private int _rateWrites;
    private bool _disposed;
    private bool _faulted;
    private bool _pendingRecovery;
    private EcBaseline _baseline;

    public int Slot { get; private set; } = -1;
    public byte ChipId1 { get; private set; }
    public byte ChipId2 { get; private set; }
    public byte ChipRevision { get; private set; }
    public string ChipName => $"ITE IT{ChipId1:X2}{ChipId2:X2}";
    public string Info => $"{ChipName} rev 0x{ChipRevision:X2} (port 0x{(Slot == 0 ? 0x2E : 0x4E):X2})";

    public bool Controlling { get; private set; }
    private byte _lastDuty;
    private bool _pwmMuxSet;
    private long _lastMuxCheckMs;

    private LedController(IEcTransport io, IBoardIdentityProvider boardProvider, IEcBaselineStore baselineStore,
        Func<long> clock, int maxWritesPerSecond, Action<int> sleep)
    {
        _io = io;
        _boardProvider = boardProvider;
        _baselineStore = baselineStore;
        _clock = clock ?? (() => Environment.TickCount64);
        _maxWritesPerSecond = Math.Max(1, maxWritesPerSecond);
        _sleep = sleep ?? Thread.Sleep;
    }

    public static LedController Open()
    {
        var boardProvider = new RegistryBoardIdentityProvider();
        var board = boardProvider.ReadBoardIdentity();
        HardwareAllowlist.EnsureBoardAllowed(board);
        try
        {
            ServiceInstaller.EnsureSecureDataDirectory(EcProtocol.DataDir);
        }
        catch (Exception ex) when (ex is not EcException)
        {
            throw new EcException("Direktori data EC tidak dapat diamankan: " + ex.Message);
        }
        var transport = PawnIoEcTransport.Open();
        return Open(boardProvider, transport, new FileEcBaselineStore(EcProtocol.BaselinePath), null, 240, null);
    }

    public static LedController Open(IBoardIdentityProvider boardProvider, IEcTransport io,
        IEcBaselineStore baselineStore = null, Func<long> clock = null, int maxWritesPerSecond = 240,
        Action<int> sleep = null)
    {
        if (boardProvider == null) throw new ArgumentNullException(nameof(boardProvider));
        if (io == null) throw new ArgumentNullException(nameof(io));
        var ctrl = new LedController(io, boardProvider, baselineStore ?? new MemoryEcBaselineStore(),
            clock, maxWritesPerSecond, sleep);
        try
        {
            ctrl.Initialize();
            return ctrl;
        }
        catch
        {
            ctrl.Dispose();
            throw;
        }
    }

    private void Initialize()
    {
        var board = ReadBoardOrThrow();
        int foundSlot = -1;
        byte id1 = 0, id2 = 0, ver = 0;
        string lastReason = null;

        for (int slot = 0; slot <= 1; slot++)
        {
            try
            {
                _io.SelectSlot(slot);
                byte a = _io.ReadAbs(RegChipId1);
                byte b = _io.ReadAbs(RegChipId2);
                byte v = _io.ReadAbs(RegChipVer);
                if (a == HardwareAllowlist.SupportedChipId1 && b == HardwareAllowlist.SupportedChipId2)
                {
                    foundSlot = slot;
                    id1 = a;
                    id2 = b;
                    ver = v;
                    break;
                }
                lastReason = $"EC terdeteksi tetapi tidak didukung (ID 0x{a:X2} 0x{b:X2})";
            }
            catch (Exception ex)
            {
                lastReason = ex.Message;
            }
        }

        if (foundSlot < 0)
            throw new EcException("Hardware tidak didukung: " + (lastReason ?? "EC ITE yang didukung tidak terdeteksi") + ".");

        Slot = foundSlot;
        ChipId1 = id1;
        ChipId2 = id2;
        ChipRevision = ver;
        HardwareAllowlist.EnsureAllowed(board, id1, id2);
    }

    private BoardIdentity ReadBoardOrThrow()
    {
        try
        {
            var board = _boardProvider.ReadBoardIdentity();
            HardwareAllowlist.EnsureBoardAllowed(board);
            return board;
        }
        catch (EcException)
        {
            _faulted = true;
            throw;
        }
        catch (Exception ex)
        {
            _faulted = true;
            throw new EcException("Identitas hardware tidak dapat diverifikasi: " + ex.Message);
        }
    }

    private BoardIdentity EnsureIdentityOnly()
    {
        if (_faulted)
            throw new EcException("Hardware tidak dapat diverifikasi; operasi EC ditolak.");
        var board = ReadBoardOrThrow();
        string reason = HardwareAllowlist.Validate(board, ChipId1, ChipId2);
        if (reason != null)
        {
            _faulted = true;
            throw new EcException("Hardware tidak didukung: " + reason + ".");
        }
        return board;
    }

    private BoardIdentity EnsureOperationalIdentity()
    {
        if (_pendingRecovery)
            throw new EcException("Pemulihan baseline EC tertunda; operasi EC ditolak.");
        return EnsureIdentityOnly();
    }

    public void RecoverBaselineIfNeeded()
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            var board = EnsureIdentityOnly();
            var baseline = _baselineStore.TryLoad();
            if (baseline == null) return;

            string reason = HardwareAllowlist.ValidateChip(baseline.ChipId1, baseline.ChipId2);
            if (reason == null && !string.Equals(Normalize(baseline.BoardProduct), Normalize(board.BoardProduct), StringComparison.Ordinal))
                reason = "board baseline tidak cocok dengan board saat ini";
            if (reason == null)
            {
                var check = HardwareAllowlist.ValidateBoard(board);
                if (check != null) reason = check;
            }
            if (reason != null)
                throw new EcException("Baseline EC tersimpan tidak cocok dengan hardware ini; pemulihan ditolak: " + reason + ".");

            // Recovery writes the same registers as normal control, so the live state must be
            // verified first. Otherwise Fn+F9 during a crash could be overwritten blindly.
            EnsureKnownBacklightState(board, _io.ReadAbs(RegGpcra1), _io.ReadAbs(RegDcr1),
                _io.ReadAbs(RegKblt), _io.ReadAbs(RegCtr0));

            bool okDcr = true, okMux = true;
            try { _io.WriteAbs(RegDcr1, baseline.Dcr1); } catch { okDcr = false; }
            try { _io.WriteAbs(RegGpcra1, baseline.Gpcra1); } catch { okMux = false; }
            if (!okDcr || !okMux)
            {
                _pendingRecovery = true;
                throw new EcException("Pemulihan baseline EC gagal; baseline disimpan untuk dicoba lagi.");
            }
            _baselineStore.Clear();
            _pendingRecovery = false;
            _baseline = null;
        }
    }

    public LedSnapshot ReadSnapshot()
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            EnsureOperationalIdentity();
            return new LedSnapshot
            {
                Kblt = _io.ReadAbs(RegKblt),
                Gpcra1 = _io.ReadAbs(RegGpcra1),
                Dcr1 = _io.ReadAbs(RegDcr1),
                Ctr0 = _io.ReadAbs(RegCtr0),
                Ztier = _io.ReadAbs(RegZtier),
            };
        }
    }

    private static void ValidateDuty(byte duty)
    {
        if (duty > DutyMax)
            throw new EcException($"Duty 0x{duty:X2} di luar batas aman 0x00..0x{DutyMax:X2}.");
    }

    private void GuardedWrite(ushort addr, byte value)
    {
        long now = _clock();
        if (now - _rateWindowStartMs >= 1000 || now < _rateWindowStartMs)
        {
            _rateWindowStartMs = now;
            _rateWrites = 0;
        }
        if (_rateWrites >= _maxWritesPerSecond)
            throw new EcException("Batas laju perintah EC terlampaui.");
        _rateWrites++;
        _io.WriteAbs(addr, value);
    }

    /// <summary>
    /// The Axioo Hype 5 AMD X6 firmware keeps the backlight level in KBLT and disconnects the
    /// PWM pin while off, so verify the live register pattern before touching the pin.
    /// Observed on hardware (BIOS 8.12, EC IT5570 rev 0x02), all with CTR0=0xB8:
    ///   off    KBLT=0x00 GPIO  DCR1 keeps the previous duty
    ///   dim    KBLT=0x5C PWM   DCR1=0x5C
    ///   bright KBLT=0xB8 PWM   DCR1=0xB8
    ///   restored/bright+GPIO KBLT=0xB8 GPIO with the last duty left in DCR1
    /// The GPCRA1 low bits carry unrelated configuration, so only the mode mask is compared.
    /// </summary>
    private void EnsureKnownBacklightState(BoardIdentity board, byte gpcra1, byte dcr1, byte kblt, byte ctr0)
    {
        if (!HardwareAllowlist.IsAxiooBoard(board)) return;
        bool known = ctr0 == DutyMax && kblt switch
        {
            DutyOff => GpcraMode(gpcra1) == GpcraGpioMode,
            DutyDim => GpcraMode(gpcra1) == GpcraPwmMode && dcr1 == DutyDim,
            DutyMax => dcr1 == DutyMax &&
                       (GpcraMode(gpcra1) == GpcraPwmMode || GpcraMode(gpcra1) == GpcraGpioMode),
            _ => false
        };
        if (!known)
            throw new EcException("Pola EC Axioo tidak sesuai. Atur lampu dengan Fn+F9 (mati/redup/terang) lalu coba lagi.");
    }

    private static byte GpcraMode(byte gpcra1) => (byte)(gpcra1 & GpcraModeMask);

    /// <summary>Take control of the PWM pin and start from the current brightness.</summary>
    public void BeginControl()
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            if (Controlling) return;
            var board = EnsureOperationalIdentity();
            byte origGpcra = _io.ReadAbs(RegGpcra1);
            byte origDcr = _io.ReadAbs(RegDcr1);
            byte origKblt = _io.ReadAbs(RegKblt);
            EnsureKnownBacklightState(board, origGpcra, origDcr, origKblt, _io.ReadAbs(RegCtr0));
            var baseline = new EcBaseline
            {
                BoardProduct = board.BoardProduct,
                ChipId1 = ChipId1,
                ChipId2 = ChipId2,
                Gpcra1 = origGpcra,
                Dcr1 = origDcr,
                Kblt = origKblt
            };
            try
            {
                _baselineStore.Save(baseline);
            }
            catch (Exception ex)
            {
                throw new EcException("Gagal menyimpan baseline EC; kontrol dibatalkan: " + ex.Message);
            }

            bool wroteMux = false;
            try
            {
                _io.WriteAbs(RegGpcra1, (byte)((origGpcra & ~GpcraModeMask) | GpcraPwmMode));
                wroteMux = true;
                _baseline = baseline;
                _lastDuty = origDcr;
                _pwmMuxSet = true;
                _lastMuxCheckMs = _clock();
                Controlling = true;
            }
            catch (Exception ex)
            {
                bool restored = true;
                try { if (wroteMux) _io.WriteAbs(RegGpcra1, origGpcra); } catch { restored = false; }
                try { _io.WriteAbs(RegDcr1, origDcr); } catch { restored = false; }
                if (restored)
                {
                    try { _baselineStore.Clear(); } catch { }
                }
                else
                {
                    _pendingRecovery = true;
                }
                throw new EcException("Gagal mulai mengontrol lampu: " + ex.Message);
            }
        }
    }

    /// <summary>Set the PWM duty cycle (0x00..0xB8). Keeps the pin in PWM mode.</summary>
    public void SetDuty(byte duty)
    {
        ValidateDuty(duty);
        lock (_sync)
        {
            ThrowIfDisposed();
            EnsureOperationalIdentity();
            if (!Controlling) BeginControl();
            if (!_pwmMuxSet)
            {
                byte cur = _io.ReadAbs(RegGpcra1);
                GuardedWrite(RegGpcra1, (byte)((cur & ~GpcraModeMask) | GpcraPwmMode));
                _pwmMuxSet = true;
                _lastMuxCheckMs = _clock();
            }
            if (duty == _lastDuty) return;
            GuardedWrite(RegDcr1, duty);
            _lastDuty = duty;
        }
    }

    /// <summary>Turn the LED fully off by switching the pin back to GPIO mode (same as EC firmware).</summary>
    public void SetOff()
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            EnsureOperationalIdentity();
            if (!Controlling) BeginControl();
            if (!_pwmMuxSet) return;
            GuardedWrite(RegDcr1, DutyOff);
            byte cur = _io.ReadAbs(RegGpcra1);
            GuardedWrite(RegGpcra1, (byte)((cur & ~GpcraModeMask) | GpcraGpioMode));
            _pwmMuxSet = false;
            _lastDuty = DutyOff;
        }
    }

    /// <summary>Write the duty register directly while keeping PWM mode (used for pulse mode).</summary>
    public void SetDutyPwm(byte duty)
    {
        ValidateDuty(duty);
        lock (_sync)
        {
            ThrowIfDisposed();
            EnsureOperationalIdentity();
            if (!Controlling) BeginControl();
            long now = _clock();
            if (!_pwmMuxSet || now - _lastMuxCheckMs > 250 || now < _lastMuxCheckMs)
            {
                byte cur = _io.ReadAbs(RegGpcra1);
                if ((cur & GpcraModeMask) != GpcraPwmMode)
                    GuardedWrite(RegGpcra1, (byte)((cur & ~GpcraModeMask) | GpcraPwmMode));
                _pwmMuxSet = true;
                _lastMuxCheckMs = now;
            }
            if (duty == _lastDuty) return;
            GuardedWrite(RegDcr1, duty);
            _lastDuty = duty;
        }
    }

    /// <summary>Unconditionally set PWM mode and duty (used for manual slider so Fn+F9 overrides are undone).</summary>
    public void ForceDuty(byte duty)
    {
        ValidateDuty(duty);
        lock (_sync)
        {
            ThrowIfDisposed();
            EnsureOperationalIdentity();
            if (!Controlling) BeginControl();
            byte cur = _io.ReadAbs(RegGpcra1);
            GuardedWrite(RegGpcra1, (byte)((cur & ~GpcraModeMask) | GpcraPwmMode));
            GuardedWrite(RegDcr1, duty);
            _pwmMuxSet = true;
            _lastMuxCheckMs = _clock();
            _lastDuty = duty;
        }
    }

    /// <summary>Restore the pin mux and duty cycle captured in BeginControl().</summary>
    public void EndControl()
    {
        lock (_sync)
        {
            if (!Controlling) return;
            if (_disposed) return;
            if (_faulted)
            {
                Controlling = false;
                _pwmMuxSet = false;
                throw new EcException("Identitas hardware tidak valid; pemulihan lampu ditunda.");
            }
            try
            {
                EnsureOperationalIdentity();
            }
            catch
            {
                Controlling = false;
                _pwmMuxSet = false;
                throw;
            }
            if (_baseline == null)
            {
                Controlling = false;
                _pwmMuxSet = false;
                throw new EcException("Baseline kontrol tidak tersedia; pemulihan ditolak.");
            }

            bool okDcr = true, okMux = true;
            try { _io.WriteAbs(RegDcr1, _baseline.Dcr1); } catch { okDcr = false; }
            try { _io.WriteAbs(RegGpcra1, _baseline.Gpcra1); } catch { okMux = false; }
            Controlling = false;
            _pwmMuxSet = false;
            _lastDuty = _baseline.Dcr1;

            if (!okDcr || !okMux)
            {
                _pendingRecovery = true;
                throw new EcException("Gagal memulihkan state lampu; baseline disimpan untuk pemulihan berikutnya.");
            }

            _baselineStore.Clear();
            _baseline = null;
        }
    }

    /// <summary>Non-destructive hardware test: off, dim, bright, blink, then restore.</summary>
    public void RunTestPattern(Action<string> log)
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            EnsureOperationalIdentity();
            if (!Controlling) BeginControl();
            byte origGpcra = _io.ReadAbs(RegGpcra1);
            byte origDcr = _io.ReadAbs(RegDcr1);
            byte origKblt = _io.ReadAbs(RegKblt);
            byte ctr = _io.ReadAbs(RegCtr0);
            SafeLog(log, $"Sebelum tes: GPCRA1=0x{origGpcra:X2} DCR1=0x{origDcr:X2} CTR0=0x{ctr:X2} KBLT=0x{origKblt:X2}");

            Exception opError = null;
            try
            {
                GuardedWrite(RegGpcra1, (byte)((origGpcra & ~GpcraModeMask) | GpcraPwmMode));
                GuardedWrite(RegDcr1, DutyOff);
                _sleep(300);
                SafeLog(log, $"Off   : DCR1=0x{_io.ReadAbs(RegDcr1):X2}");
                GuardedWrite(RegDcr1, DutyDim);
                _sleep(600);
                SafeLog(log, $"Redup : DCR1=0x{_io.ReadAbs(RegDcr1):X2}");
                GuardedWrite(RegDcr1, DutyMax);
                _sleep(600);
                SafeLog(log, $"Terang: DCR1=0x{_io.ReadAbs(RegDcr1):X2}");

                SafeLog(log, "Kedip 5x (120ms on/off)");
                for (int i = 0; i < 5; i++)
                {
                    GuardedWrite(RegGpcra1, (byte)((origGpcra & ~GpcraModeMask) | GpcraPwmMode));
                    GuardedWrite(RegDcr1, DutyMax);
                    _sleep(120);
                    GuardedWrite(RegGpcra1, (byte)((origGpcra & ~GpcraModeMask) | GpcraGpioMode));
                    _sleep(120);
                }
            }
            catch (Exception ex)
            {
                opError = ex;
            }

            bool restoreDcr = true, restoreMux = true;
            try { _io.WriteAbs(RegDcr1, origDcr); } catch { restoreDcr = false; }
            try { _io.WriteAbs(RegGpcra1, origGpcra); } catch { restoreMux = false; }
            try
            {
                SafeLog(log, $"Dipulihkan: GPCRA1=0x{_io.ReadAbs(RegGpcra1):X2} DCR1=0x{_io.ReadAbs(RegDcr1):X2}");
            }
            catch { }

            if (!restoreDcr || !restoreMux)
                throw new EcException("Gagal memulihkan state setelah tes lampu.");
            if (opError != null)
                throw new EcException("Tes lampu gagal: " + opError.Message);
        }
    }

    private static void SafeLog(Action<string> log, string message)
    {
        try { log?.Invoke(message); } catch { }
    }

    private static string Normalize(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        return string.Join(" ", value.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new EcException("Kontroler EC sudah ditutup.");
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            if (Controlling && !_faulted)
            {
                try { EndControl(); } catch { }
            }
            _disposed = true;
            try { _io.Dispose(); } catch { }
        }
    }
}

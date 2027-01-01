using System.Reflection;
using System.Runtime.InteropServices;

namespace LedBeat.Ec;

public interface IEcTransport : IDisposable
{
    void SelectSlot(int slot);
    byte ReadAbs(ushort addr);
    void WriteAbs(ushort addr, byte value);
}

/// <summary>
/// Production PawnIO transport. Only instantiated by LedController.Open() after board allowlist validation.
/// </summary>
internal sealed class PawnIoEcTransport : IEcTransport
{
    private readonly PawnIo _pawn;
    private readonly byte[] _blob;
    private IntPtr _handle;
    private bool _loaded;
    private bool _disposed;

    private PawnIoEcTransport(PawnIo pawn, byte[] blob)
    {
        _pawn = pawn;
        _blob = blob;
    }

    public static PawnIoEcTransport Open()
    {
        var dllPath = PawnIo.FindLibrary();
        if (dllPath == null)
            throw new EcException("PawnIOLib.dll tidak ditemukan. Pastikan PawnIO terpasang (https://pawnio.eu).");

        var pawn = PawnIo.Load(dllPath);
        var blob = LoadEmbeddedModule();
        var transport = new PawnIoEcTransport(pawn, blob);
        try
        {
            int hr = pawn.Open(out transport._handle);
            if (hr < 0)
                throw new EcException($"pawnio_open gagal (0x{hr:X8}). Jalankan aplikasi sebagai Administrator.");

            hr = pawn.Load(transport._handle, blob);
            if (hr < 0)
                throw new EcException($"pawnio_load modul LpcIO gagal (0x{hr:X8}).");

            transport._loaded = true;
            return transport;
        }
        catch
        {
            transport.Dispose();
            throw;
        }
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

    public void SelectSlot(int slot)
    {
        if (slot is not (0 or 1)) throw new EcException("Slot EC tidak valid.");
        ThrowIfDisposed();
        int hr = _pawn.Execute(_handle, "ioctl_select_slot", new ulong[] { (ulong)slot }, 1, Array.Empty<ulong>(), 0);
        if (hr < 0) throw new EcException($"ioctl_select_slot gagal (0x{hr:X8}).");
    }

    public byte ReadAbs(ushort addr)
    {
        ThrowIfDisposed();
        SioOut(0x2E, 0x11);
        SioOut(0x2F, (byte)(addr >> 8));
        SioOut(0x2E, 0x10);
        SioOut(0x2F, (byte)(addr & 0xFF));
        SioOut(0x2E, 0x12);
        return SioIn(0x2F);
    }

    public void WriteAbs(ushort addr, byte value)
    {
        ThrowIfDisposed();
        SioOut(0x2E, 0x11);
        SioOut(0x2F, (byte)(addr >> 8));
        SioOut(0x2E, 0x10);
        SioOut(0x2F, (byte)(addr & 0xFF));
        SioOut(0x2E, 0x12);
        SioOut(0x2F, value);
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

    private void ThrowIfDisposed()
    {
        if (_disposed || !_loaded) throw new EcException("Transport EC sudah ditutup.");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_loaded && _handle != IntPtr.Zero)
        {
            try { _pawn.Close(_handle); } catch { }
        }
        _handle = IntPtr.Zero;
        _loaded = false;
    }
}

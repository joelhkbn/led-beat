using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LedBeat.Ec;

internal sealed class PawnIo
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int OpenFn(out IntPtr handle);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int LoadFn(IntPtr handle, byte[] blob, UIntPtr size);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private delegate int ExecuteFn(IntPtr handle, string name, ulong[] inBuf, UIntPtr inSize, ulong[] outBuf, UIntPtr outSize, out UIntPtr returnSize);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CloseFn(IntPtr handle);

    private readonly OpenFn _open;
    private readonly LoadFn _load;
    private readonly ExecuteFn _execute;
    private readonly CloseFn _close;

    private PawnIo(OpenFn open, LoadFn load, ExecuteFn execute, CloseFn close)
    {
        _open = open;
        _load = load;
        _execute = execute;
        _close = close;
    }

    public static string FindLibrary()
    {
        var candidates = new List<string>();
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
            if (key?.GetValue("InstallLocation") is string loc && !string.IsNullOrWhiteSpace(loc))
                candidates.Add(Path.Combine(loc, "PawnIOLib.dll"));
        }
        catch { }

        candidates.Add(@"C:\Program Files\PawnIO\PawnIOLib.dll");
        candidates.Add(@"C:\Program Files (x86)\PawnIO\PawnIOLib.dll");

        foreach (var path in candidates)
        {
            if (File.Exists(path)) return path;
        }
        return null;
    }

    public static PawnIo Load(string dllPath)
    {
        IntPtr lib = NativeLibrary.Load(dllPath);
        T Get<T>(string name) where T : Delegate
        {
            IntPtr ptr = NativeLibrary.GetExport(lib, name);
            return Marshal.GetDelegateForFunctionPointer<T>(ptr);
        }
        return new PawnIo(
            Get<OpenFn>("pawnio_open"),
            Get<LoadFn>("pawnio_load"),
            Get<ExecuteFn>("pawnio_execute"),
            Get<CloseFn>("pawnio_close"));
    }

    public int Open(out IntPtr handle) => _open(out handle);

    public int Load(IntPtr handle, byte[] blob) => _load(handle, blob, new UIntPtr((uint)blob.Length));

    public int Execute(IntPtr handle, string name, ulong[] inBuf, int inSize, ulong[] outBuf, int outSize)
    {
        return _execute(
            handle,
            name,
            inBuf ?? Array.Empty<ulong>(),
            new UIntPtr((uint)inSize),
            outBuf ?? Array.Empty<ulong>(),
            new UIntPtr((uint)outSize),
            out _);
    }

    public int Close(IntPtr handle) => _close(handle);
}

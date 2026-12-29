using System.Runtime.InteropServices;

namespace LedBeat.Ui;

internal static class DialogHelper
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    private static bool IsTopMost(IWin32Window window)
    {
        if (window is not Form form || !form.IsHandleCreated) return false;
        return (GetWindowLongPtr(form.Handle, -20).ToInt64() & 0x8) != 0;
    }

    public static DialogResult ShowDialog(Form dialog, IWin32Window owner)
    {
        dialog.TopMost = IsTopMost(owner);
        dialog.Shown += (_, _) =>
        {
            try
            {
                dialog.TopMost = IsTopMost(owner);
                dialog.Activate();
                dialog.BringToFront();
                if (dialog.IsHandleCreated) SetForegroundWindow(dialog.Handle);
            }
            catch { }
        };
        return dialog.ShowDialog(owner);
    }
}

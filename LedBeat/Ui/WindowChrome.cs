using System.Runtime.InteropServices;

namespace LedBeat.Ui;

public static class WindowChrome
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    private const int DwmwaWindowCornerPreference = 33;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    public static void ApplyDarkTitleBar(Form form)
    {
        if (form == null) return;
        form.HandleCreated += (_, _) => Apply(form);
        if (form.IsHandleCreated) Apply(form);
    }

    private static void Apply(Form form)
    {
        try
        {
            if (form.IsDisposed || !form.IsHandleCreated) return;
            int dark = 1;
            DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
            DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkModeLegacy, ref dark, sizeof(int));
            int caption = ColorRef(Color.FromArgb(9, 13, 24));
            DwmSetWindowAttribute(form.Handle, DwmwaCaptionColor, ref caption, sizeof(int));
            int text = ColorRef(Color.FromArgb(240, 243, 248));
            DwmSetWindowAttribute(form.Handle, DwmwaTextColor, ref text, sizeof(int));
            int border = ColorRef(Color.FromArgb(64, 52, 30));
            DwmSetWindowAttribute(form.Handle, DwmwaBorderColor, ref border, sizeof(int));
            int round = 2;
            DwmSetWindowAttribute(form.Handle, DwmwaWindowCornerPreference, ref round, sizeof(int));
        }
        catch { }
    }
}

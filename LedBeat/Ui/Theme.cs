using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace LedBeat.Ui;

public enum IconType
{
    None, Headphone, Link, Pause, Gear, Wave, Sliders, Touch, Clock, Bracket, Sun,
    Bars, Bulb, Info, Check, Play, Stop, Save, Trash, ChevronDown, Refresh,
    Minimize, Maximize, Restore, Close, More, ChevronRight
}

public static class Theme
{
    public const string FontText = "Segoe UI Variable Text";
    public const string FontSemibold = "Segoe UI Variable Text Semibold";
    public const string FontDisplay = "Segoe UI Variable Display Semibold";

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    internal static float DpiScaleOverride = 0f;
    internal static float FontScaleOverride = 1f;

    public static Font MakeText(float size, FontStyle style = FontStyle.Regular) => new(FontText, size * FontScaleOverride, style);
    public static Font MakeSemibold(float size, FontStyle style = FontStyle.Regular) => new(FontSemibold, size * FontScaleOverride, style);
    public static Font MakeDisplay(float size, FontStyle style = FontStyle.Regular) => new(FontDisplay, size * FontScaleOverride, style);

    public static float ScaleOf(Control c)
    {
        if (DpiScaleOverride > 0f) return DpiScaleOverride;
        Control top = c;
        while (top != null && top.Parent != null) top = top.Parent;
        if (top is Form f && f.IsHandleCreated) return f.DeviceDpi / 96f;
        try
        {
            uint dpi = GetDpiForSystem();
            if (dpi > 0) return dpi / 96f;
        }
        catch { }
        try
        {
            using var g = Graphics.FromHwnd(IntPtr.Zero);
            return g.DpiX / 96f;
        }
        catch { return 1f; }
    }

    public static float Sf(Control c, float v) => v * ScaleOf(c);
    public static int Si(Control c, float v) => (int)Math.Round(v * ScaleOf(c));
    public static Point Pt(Control c, float x, float y) => new(Si(c, x), Si(c, y));
    public static Size Sz(Control c, float w, float h) => new(Si(c, w), Si(c, h));
    public static Rectangle R(Control c, float x, float y, float w, float h) => new(Si(c, x), Si(c, y), Si(c, w), Si(c, h));

    public static readonly Color Gold = Color.FromArgb(245, 166, 35);
    public static readonly Color GoldLight = Color.FromArgb(255, 194, 84);
    public static readonly Color GoldDark = Color.FromArgb(214, 132, 16);
    public static readonly Color TextMain = Color.FromArgb(242, 242, 244);
    public static readonly Color TextDim = Color.FromArgb(178, 180, 186);
    public static readonly Color TextMuted = Color.FromArgb(122, 126, 134);
    public static readonly Color Good = Color.FromArgb(74, 222, 128);
    public static readonly Color Bad = Color.FromArgb(255, 120, 120);
    public static readonly Color FieldBg = Color.FromArgb(20, 21, 24);
    public static readonly Color FieldBorder = Color.FromArgb(60, 62, 68);
    public static readonly Color DarkInk = Color.FromArgb(26, 18, 6);
    public static readonly Color Charcoal = Color.FromArgb(11, 12, 14);
    public static readonly Color Surface = Color.FromArgb(20, 21, 24);
    public static readonly Color SurfaceHover = Color.FromArgb(28, 29, 33);
    public static readonly Color Line = Color.FromArgb(42, 44, 49);

    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        if (d <= 0.1f)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRound(Graphics g, RectangleF r, float radius, Color color)
    {
        using var p = RoundRect(r, radius);
        using var b = new SolidBrush(color);
        g.FillPath(b, p);
    }

    public static void FillRound(Graphics g, RectangleF r, float radius, Brush brush)
    {
        using var p = RoundRect(r, radius);
        g.FillPath(brush, p);
    }

    public static void DrawRound(Graphics g, RectangleF r, float radius, Color color, float width)
    {
        using var p = RoundRect(r, radius);
        using var pen = new Pen(color, width);
        g.DrawPath(pen, p);
    }

    public static void DrawIcon(Graphics g, IconType icon, RectangleF r, Color color, float thickness = 1.8f)
    {
        if (icon == IconType.None) return;

        var oldSmoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float X(float u) => r.X + u * r.Width;
        float Y(float v) => r.Y + v * r.Height;
        float W(float u) => u * r.Width;
        float H(float v) => v * r.Height;
        float cx = r.X + r.Width / 2f;
        float cy = r.Y + r.Height / 2f;

        using var pen = new Pen(color, thickness)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        using var brush = new SolidBrush(color);

        switch (icon)
        {
            case IconType.Headphone:
                g.DrawArc(pen, X(0.12f), Y(0.12f), W(0.76f), H(0.76f), 180, 180);
                using (var cup = RoundRect(new RectangleF(X(0.10f), Y(0.50f), W(0.20f), H(0.36f)), W(0.09f)))
                    g.FillPath(brush, cup);
                using (var cup = RoundRect(new RectangleF(X(0.70f), Y(0.50f), W(0.20f), H(0.36f)), W(0.09f)))
                    g.FillPath(brush, cup);
                break;

            case IconType.Link:
                g.DrawEllipse(pen, X(0.10f), Y(0.28f), W(0.44f), H(0.44f));
                g.DrawEllipse(pen, X(0.46f), Y(0.28f), W(0.44f), H(0.44f));
                break;

            case IconType.Pause:
                using (var b1 = RoundRect(new RectangleF(X(0.28f), Y(0.20f), W(0.15f), H(0.60f)), W(0.05f)))
                    g.FillPath(brush, b1);
                using (var b2 = RoundRect(new RectangleF(X(0.57f), Y(0.20f), W(0.15f), H(0.60f)), W(0.05f)))
                    g.FillPath(brush, b2);
                break;

            case IconType.Gear:
                g.DrawEllipse(pen, X(0.28f), Y(0.28f), W(0.44f), H(0.44f));
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    float x1 = cx + (float)Math.Cos(a) * W(0.29f);
                    float y1 = cy + (float)Math.Sin(a) * H(0.29f);
                    float x2 = cx + (float)Math.Cos(a) * W(0.44f);
                    float y2 = cy + (float)Math.Sin(a) * H(0.44f);
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
                break;

            case IconType.Wave:
                g.DrawLines(pen, new[]
                {
                    new PointF(X(0.06f), Y(0.55f)),
                    new PointF(X(0.26f), Y(0.55f)),
                    new PointF(X(0.38f), Y(0.18f)),
                    new PointF(X(0.52f), Y(0.82f)),
                    new PointF(X(0.64f), Y(0.42f)),
                    new PointF(X(0.74f), Y(0.55f)),
                    new PointF(X(0.94f), Y(0.55f))
                });
                break;

            case IconType.Sliders:
                for (int i = 0; i < 3; i++)
                {
                    float y = Y(0.25f + i * 0.25f);
                    g.DrawLine(pen, X(0.08f), y, X(0.92f), y);
                }
                g.FillEllipse(brush, cx - W(0.22f) - W(0.09f), Y(0.25f) - H(0.09f), W(0.18f), H(0.18f));
                g.FillEllipse(brush, cx + W(0.14f) - W(0.09f), Y(0.50f) - H(0.09f), W(0.18f), H(0.18f));
                g.FillEllipse(brush, cx - W(0.06f) - W(0.09f), Y(0.75f) - H(0.09f), W(0.18f), H(0.18f));
                break;

            case IconType.Touch:
                using (var palm = RoundRect(new RectangleF(X(0.30f), Y(0.46f), W(0.44f), H(0.40f)), W(0.12f)))
                    g.FillPath(brush, palm);
                float[] xs = { 0.32f, 0.43f, 0.54f, 0.64f };
                float[] tops = { 0.22f, 0.12f, 0.16f, 0.27f };
                for (int i = 0; i < xs.Length; i++)
                {
                    using var finger = RoundRect(new RectangleF(X(xs[i]), Y(tops[i]), W(0.09f), H(0.64f - tops[i])), W(0.045f));
                    g.FillPath(brush, finger);
                }
                g.DrawLine(pen, X(0.31f), Y(0.62f), X(0.18f), Y(0.46f));
                break;

            case IconType.Clock:
                g.DrawEllipse(pen, X(0.10f), Y(0.10f), W(0.80f), H(0.80f));
                g.DrawLine(pen, cx, cy, cx, Y(0.28f));
                g.DrawLine(pen, cx, cy, X(0.68f), Y(0.57f));
                break;

            case IconType.Bracket:
                g.DrawLines(pen, new[]
                {
                    new PointF(X(0.32f), Y(0.14f)),
                    new PointF(X(0.14f), Y(0.14f)),
                    new PointF(X(0.14f), Y(0.86f)),
                    new PointF(X(0.32f), Y(0.86f))
                });
                g.DrawLines(pen, new[]
                {
                    new PointF(X(0.68f), Y(0.14f)),
                    new PointF(X(0.86f), Y(0.14f)),
                    new PointF(X(0.86f), Y(0.86f)),
                    new PointF(X(0.68f), Y(0.86f))
                });
                g.FillEllipse(brush, cx - W(0.09f), cy - H(0.09f), W(0.18f), H(0.18f));
                break;

            case IconType.Sun:
                g.DrawEllipse(pen, cx - W(0.22f), cy - H(0.22f), W(0.44f), H(0.44f));
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    float x1 = cx + (float)Math.Cos(a) * W(0.33f);
                    float y1 = cy + (float)Math.Sin(a) * H(0.33f);
                    float x2 = cx + (float)Math.Cos(a) * W(0.48f);
                    float y2 = cy + (float)Math.Sin(a) * H(0.48f);
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
                break;

            case IconType.Bars:
                float[] barX = { 0.10f, 0.34f, 0.58f, 0.82f };
                float[] barTop = { 0.50f, 0.16f, 0.36f, 0.08f };
                for (int i = 0; i < barX.Length; i++)
                {
                    using var bar = RoundRect(new RectangleF(X(barX[i]), Y(barTop[i]), W(0.13f), H(0.86f - barTop[i])), W(0.05f));
                    g.FillPath(brush, bar);
                }
                break;

            case IconType.Bulb:
                g.DrawEllipse(pen, X(0.28f), Y(0.08f), W(0.44f), H(0.50f));
                g.DrawLine(pen, X(0.37f), Y(0.68f), X(0.63f), Y(0.68f));
                g.DrawLine(pen, X(0.40f), Y(0.82f), X(0.60f), Y(0.82f));
                break;

            case IconType.Info:
                g.DrawEllipse(pen, X(0.10f), Y(0.10f), W(0.80f), H(0.80f));
                g.FillEllipse(brush, cx - W(0.07f), Y(0.26f) - H(0.07f), W(0.14f), H(0.14f));
                g.DrawLine(pen, cx, Y(0.44f), cx, Y(0.72f));
                break;

            case IconType.Check:
                g.FillEllipse(brush, r);
                using (var checkPen = new Pen(Color.FromArgb(12, 22, 16), thickness + 0.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    g.DrawLines(checkPen, new[]
                    {
                        new PointF(X(0.26f), Y(0.52f)),
                        new PointF(X(0.44f), Y(0.70f)),
                        new PointF(X(0.74f), Y(0.32f))
                    });
                }
                break;

            case IconType.Play:
                g.FillPolygon(brush, new[]
                {
                    new PointF(X(0.24f), Y(0.14f)),
                    new PointF(X(0.84f), Y(0.50f)),
                    new PointF(X(0.24f), Y(0.86f))
                });
                break;

            case IconType.Stop:
                using (var sq = RoundRect(new RectangleF(X(0.24f), Y(0.24f), W(0.52f), H(0.52f)), W(0.08f)))
                    g.FillPath(brush, sq);
                break;

            case IconType.Save:
                g.DrawPath(pen, RoundRect(new RectangleF(X(0.12f), Y(0.12f), W(0.76f), H(0.76f)), W(0.10f)));
                g.DrawRectangle(pen, X(0.30f), Y(0.12f), W(0.40f), H(0.26f));
                g.DrawRectangle(pen, X(0.28f), Y(0.56f), W(0.44f), H(0.32f));
                break;

            case IconType.Trash:
                g.DrawLine(pen, X(0.16f), Y(0.24f), X(0.84f), Y(0.24f));
                g.DrawRectangle(pen, X(0.38f), Y(0.10f), W(0.24f), H(0.14f));
                g.DrawPath(pen, RoundRect(new RectangleF(X(0.24f), Y(0.28f), W(0.52f), H(0.60f)), W(0.06f)));
                g.DrawLine(pen, X(0.42f), Y(0.42f), X(0.42f), Y(0.74f));
                g.DrawLine(pen, X(0.58f), Y(0.42f), X(0.58f), Y(0.74f));
                break;

            case IconType.ChevronDown:
                g.DrawLines(pen, new[]
                {
                    new PointF(X(0.20f), Y(0.36f)),
                    new PointF(X(0.50f), Y(0.66f)),
                    new PointF(X(0.80f), Y(0.36f))
                });
                break;

            case IconType.Refresh:
                g.DrawArc(pen, X(0.16f), Y(0.16f), W(0.68f), H(0.68f), -40f, 290f);
                float ax = cx + (float)Math.Cos(-40.0 * Math.PI / 180.0) * W(0.34f);
                float ay = cy + (float)Math.Sin(-40.0 * Math.PI / 180.0) * H(0.34f);
                g.DrawLine(pen, ax, ay, ax - W(0.02f), ay + H(0.20f));
                g.DrawLine(pen, ax, ay, ax + W(0.18f), ay + H(0.02f));
                break;

            case IconType.Minimize:
                g.DrawLine(pen, X(0.20f), Y(0.58f), X(0.80f), Y(0.58f));
                break;

            case IconType.Maximize:
                g.DrawRectangle(pen, X(0.24f), Y(0.24f), W(0.52f), H(0.52f));
                break;

            case IconType.Restore:
                g.DrawLines(pen, new[]
                {
                    new PointF(X(0.34f), Y(0.66f)),
                    new PointF(X(0.34f), Y(0.20f)),
                    new PointF(X(0.80f), Y(0.20f)),
                    new PointF(X(0.80f), Y(0.66f))
                });
                g.DrawRectangle(pen, X(0.20f), Y(0.34f), W(0.46f), H(0.46f));
                break;

            case IconType.Close:
                g.DrawLine(pen, X(0.24f), Y(0.26f), X(0.76f), Y(0.74f));
                g.DrawLine(pen, X(0.76f), Y(0.26f), X(0.24f), Y(0.74f));
                break;

            case IconType.More:
                float dot = Math.Max(2.2f, W(0.14f));
                g.FillEllipse(brush, X(0.16f) - dot / 2f, cy - dot / 2f, dot, dot);
                g.FillEllipse(brush, cx - dot / 2f, cy - dot / 2f, dot, dot);
                g.FillEllipse(brush, X(0.84f) - dot / 2f, cy - dot / 2f, dot, dot);
                break;

            case IconType.ChevronRight:
                g.DrawLines(pen, new[]
                {
                    new PointF(X(0.36f), Y(0.20f)),
                    new PointF(X(0.66f), Y(0.50f)),
                    new PointF(X(0.36f), Y(0.80f))
                });
                break;
        }

        g.SmoothingMode = oldSmoothing;
    }
}

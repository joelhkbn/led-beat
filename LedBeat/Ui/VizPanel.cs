using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace LedBeat.Ui;

public sealed class VizPanel : Control
{
    private float _level;
    private bool _flash;
    private bool _manualMode;

    public float Level
    {
        get => _level;
        set
        {
            float v = Math.Clamp(value, 0f, 1f);
            if (Math.Abs(_level - v) < 0.002f) return;
            _level = v;
            Invalidate();
        }
    }

    public bool Flash
    {
        get => _flash;
        set { if (_flash != value) { _flash = value; Invalidate(); } }
    }

    public bool ManualMode
    {
        get => _manualMode;
        set { if (_manualMode != value) { _manualMode = value; Invalidate(); } }
    }

    public VizPanel()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);

        using (var fill = new LinearGradientBrush(rect,
                   Color.FromArgb(228, 16, 22, 38),
                   Color.FromArgb(228, 8, 12, 22),
                   90f))
        {
            Theme.FillRound(g, rect, 12f, fill);
        }
        Theme.DrawRound(g, rect, 12f, Color.FromArgb(90, 80, 94, 122), 1.1f);

        float cy = Height / 2f;

        Theme.DrawIcon(g, IconType.Bars, new RectangleF(16f, cy - 8f, 16f, 16f), Theme.Gold, 1.8f);

        using (var labelFont = Theme.MakeSemibold(8.5f))
        using (var labelBrush = new SolidBrush(Theme.TextMain))
        {
            var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString(_manualMode ? "MANUAL" : "LEVEL BASS", labelFont, labelBrush,
                new RectangleF(42f, 0, 100f, Height), sf);
        }

        float segX = 148f;
        float segRight = Width - 118f;
        float gap = 3f;
        int segments = Math.Clamp((int)Math.Round((segRight - segX + gap) / 12.64f), 28, 140);
        float segW = Math.Max(3f, (segRight - segX - gap * (segments - 1)) / segments);
        float segH = 16f;
        float segY = cy - segH / 2f;
        int lit = (int)Math.Round(Math.Clamp(_level, 0f, 1f) * segments);

        for (int i = 0; i < segments; i++)
        {
            float x = segX + i * (segW + gap);
            Color c;
            if (i < lit)
            {
                float t = segments > 1 ? i / (float)(segments - 1) : 0f;
                c = Lerp(Color.FromArgb(232, 178, 122, 44), Color.FromArgb(255, 232, 176), t);
            }
            else
            {
                c = Color.FromArgb(70, 138, 106, 46);
            }
            using var p = Theme.RoundRect(new RectangleF(x, segY, segW, segH), 2.5f);
            using var b = new SolidBrush(c);
            g.FillPath(b, p);
        }

        var circle = new RectangleF(Width - 42f, cy - 12f, 24f, 24f);
        if (_flash)
        {
            using var glow = new SolidBrush(Color.FromArgb(65, 255, 214, 120));
            g.FillEllipse(glow, circle.X - 7f, circle.Y - 7f, circle.Width + 14f, circle.Height + 14f);
            using var orbPath = new GraphicsPath();
            orbPath.AddEllipse(circle);
            using var orbBrush = new PathGradientBrush(orbPath)
            {
                CenterColor = Color.FromArgb(255, 255, 242, 196),
                SurroundColors = new[] { Color.FromArgb(244, 186, 72) }
            };
            g.FillPath(orbBrush, orbPath);

            using var beatFont = Theme.MakeSemibold(9f);
            using var beatBrush = new SolidBrush(Theme.GoldLight);
            using var sf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
            g.DrawString("BEAT!", beatFont, beatBrush, new RectangleF(Width - 132f, 0, 82f, Height), sf);
        }
        else
        {
            using var orb = new SolidBrush(Color.FromArgb(42, 50, 68));
            g.FillEllipse(orb, circle);
        }

        using (var ring = new Pen(Color.FromArgb(_flash ? 220 : 130, 255, 226, 160), 1.3f))
            g.DrawEllipse(ring, circle);
    }

    private static Color Lerp(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }
}

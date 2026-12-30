using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace LedBeat.Ui;

public sealed class VizPanel : Control
{
    private readonly System.Windows.Forms.Timer _anim;
    private float _level;
    private bool _flash;
    private bool _manualMode;
    private float _flashEnergy;

    public float Level
    {
        get => _level;
        set
        {
            float v = Math.Clamp(value, 0f, 1f);
            if (Math.Abs(_level - v) < 0.002f) return;
            _level = v;
        }
    }

    public bool Flash
    {
        get => _flash;
        set
        {
            if (_flash == value) return;
            _flash = value;
            if (value) _flashEnergy = 1f;
        }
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
        _anim = new System.Windows.Forms.Timer { Interval = 33 };
        _anim.Tick += (_, _) =>
        {
            if (_flash) _flashEnergy = 1f;
            else if (_flashEnergy > 0f) _flashEnergy = Math.Max(0f, _flashEnergy - 0.085f);
            if (Visible && IsHandleCreated) Invalidate();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _anim.Start();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && IsHandleCreated) _anim.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _anim.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (Width < 40 || Height < 30) return;

        float sc = Theme.ScaleOf(this);
        float w = Width;
        float h = Height;
        float baseline = h * 0.68f;
        float maxBarH = baseline - 8f * sc;
        float reflectMax = Math.Max(6f * sc, h - baseline - 4f * sc);

        float gap = 4f * sc;
        int count = Math.Clamp((int)Math.Round((w + gap) / (9f * sc)), 12, 120);
        float barW = Math.Max(2.2f * sc, (w - gap * (count - 1)) / count);
        float totalW = count * barW + (count - 1) * gap;
        float startX = (w - totalW) / 2f;

        double t = Environment.TickCount64 / 1000.0;
        float energy = Math.Clamp(_level, 0f, 1f);
        float flash = _flashEnergy;

        using var barBrush = new LinearGradientBrush(
            new RectangleF(0, baseline - maxBarH, totalW, Math.Max(2f, maxBarH)),
            Color.FromArgb(255, 255, 206, 104),
            Color.FromArgb(255, 224, 136, 18),
            90f);
        using var glowBrush = new SolidBrush(Color.FromArgb(48, Theme.Gold));
        using var reflectBrush = new LinearGradientBrush(
            new RectangleF(0, baseline + 1f, totalW, Math.Max(2f, reflectMax)),
            Color.FromArgb(76, Theme.Gold),
            Color.FromArgb(0, Theme.Gold),
            90f);

        for (int i = 0; i < count; i++)
        {
            float p1 = MathF.Abs(MathF.Sin(i * 0.31f + 0.7f));
            float p2 = MathF.Abs(MathF.Sin(i * 0.73f + 1.9f));
            float p3 = MathF.Abs(MathF.Sin(i * 0.13f + 0.2f));
            float contour = 0.25f + 0.55f * p1 * p2 + 0.25f * p3;
            float motion = 0.5f + 0.5f * MathF.Sin((float)(t * (1.2 + (i % 5) * 0.15) + i * 0.6));
            float detail = 0.5f + 0.5f * MathF.Sin((float)(t * 2.4 + i * 0.27 + 1.3));
            float live = 0.12f + contour * (0.38f + 0.20f * motion) * (0.78f + 0.22f * detail)
                         + energy * (0.26f + 0.36f * detail)
                         + flash * (0.18f + 0.28f * motion);
            float norm = Math.Clamp(live, 0.06f, 1f);
            float bh = Math.Max(2.5f * sc, maxBarH * norm);
            float x = startX + i * (barW + gap);
            float y = baseline - bh;

            using (var p = Theme.RoundRect(new RectangleF(x - 2f * sc, y - 2f * sc, barW + 4f * sc, bh + 2f * sc), (barW + 4f * sc) / 2f))
                g.FillPath(glowBrush, p);

            using (var p = Theme.RoundRect(new RectangleF(x, y, barW, bh), barW / 2f))
                g.FillPath(barBrush, p);

            float rh = Math.Min(reflectMax, Math.Max(2f * sc, bh * 0.42f));
            g.FillRectangle(reflectBrush, x, baseline + 2f * sc, barW, rh);
        }

        using (var line = new LinearGradientBrush(
                   new RectangleF(0, baseline - 0.5f * sc, w, 2f * sc),
                   Color.FromArgb(0, Theme.Gold),
                   Color.FromArgb(0, Theme.Gold),
                   0f))
        {
            var blend = new ColorBlend(3);
            blend.Colors = new[]
            {
                Color.FromArgb(0, Theme.Gold),
                Color.FromArgb(120, Theme.GoldLight),
                Color.FromArgb(0, Theme.Gold)
            };
            blend.Positions = new[] { 0f, 0.5f, 1f };
            line.InterpolationColors = blend;
            g.FillRectangle(line, 0, baseline, w, 1.6f * sc);
        }
    }
}

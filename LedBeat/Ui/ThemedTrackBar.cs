using System.Drawing.Drawing2D;

namespace LedBeat.Ui;

public sealed class ThemedTrackBar : Control
{
    private int _minimum;
    private int _maximum = 100;
    private int _value;
    private bool _dragging;
    private bool _hover;

    public event EventHandler ValueChanged;

    public ThemedTrackBar()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        TabStop = true;
        Size = Theme.Sz(this, 280, 44);
    }

    public int Minimum
    {
        get => _minimum;
        set { _minimum = value; if (_maximum < _minimum) _maximum = _minimum; Value = _value; Invalidate(); }
    }

    public int Maximum
    {
        get => _maximum;
        set { _maximum = value; if (_minimum > _maximum) _minimum = _maximum; Value = _value; Invalidate(); }
    }

    public int Value
    {
        get => _value;
        set
        {
            int v = Math.Clamp(value, _minimum, _maximum);
            if (_value == v) return;
            _value = v;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private float ValueToX(int v)
    {
        float pad = Theme.Sf(this, 11f);
        float span = Math.Max(1f, Width - pad * 2f);
        float t = _maximum > _minimum ? (v - _minimum) / (float)(_maximum - _minimum) : 0f;
        return pad + t * span;
    }

    private int XToValue(float x)
    {
        float pad = Theme.Sf(this, 11f);
        float span = Math.Max(1f, Width - pad * 2f);
        float t = Math.Clamp((x - pad) / span, 0f, 1f);
        return (int)Math.Round(_minimum + t * (_maximum - _minimum));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = Theme.ScaleOf(this);

        float cy = 14f * s;
        float pad = 11f * s;
        float x0 = pad;
        float x1 = Width - pad;
        float thumbX = ValueToX(_value);

        using (var bgBrush = new SolidBrush(Enabled ? Color.FromArgb(255, 44, 46, 52) : Color.FromArgb(120, 44, 46, 52)))
            Theme.FillRound(g, new RectangleF(x0, cy - 2f * s, x1 - x0, 4f * s), 2f * s, bgBrush);

        if (thumbX > x0 + 0.5f)
        {
            var fillRect = new RectangleF(x0, cy - 2f * s, thumbX - x0, 4f * s);
            using (var glow = new SolidBrush(Color.FromArgb(Enabled ? 40 : 16, Theme.Gold)))
                Theme.FillRound(g, new RectangleF(x0, cy - 4.5f * s, thumbX - x0, 9f * s), 4.5f * s, glow);
            using var fill = new LinearGradientBrush(
                new RectangleF(x0 - 1f * s, cy - 3f * s, Math.Max(2f, x1 - x0 + 2f * s), 6f * s),
                Color.FromArgb(Enabled ? 255 : 130, 226, 140, 20),
                Color.FromArgb(Enabled ? 255 : 130, 255, 198, 84),
                0f);
            Theme.FillRound(g, fillRect, 2f * s, fill);
        }

        if (Enabled)
        {
            int ticks = Math.Clamp((int)Math.Round((x1 - x0) / (15f * s)), 9, 41);
            for (int i = 0; i < ticks; i++)
            {
                float tx = x0 + (x1 - x0) * i / (ticks - 1);
                bool major = i == 0 || i == ticks - 1 || i % 4 == 0;
                float th = (major ? 7f : 5f) * s;
                Color tc = major ? Color.FromArgb(120, 104, 108, 118) : Color.FromArgb(78, 82, 90);
                using var tickPen = new Pen(tc, 1.1f * s);
                g.DrawLine(tickPen, tx, cy + 15f * s, tx, cy + 15f * s + th);
            }
        }

        float radius = (_hover || _dragging ? 10.2f : 9.4f) * s;
        if (Enabled)
        {
            using var glow = new SolidBrush(Color.FromArgb(_dragging ? 70 : 40, Theme.Gold));
            g.FillEllipse(glow, thumbX - radius - 4f * s, cy - radius - 4f * s, (radius + 4f * s) * 2f, (radius + 4f * s) * 2f);
        }
        var thumbRect = new RectangleF(thumbX - radius, cy - radius, radius * 2f, radius * 2f);
        if (Enabled)
        {
            using (var shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
                g.FillEllipse(shadow, thumbRect.X - 0.5f * s, thumbRect.Y + 1.2f * s, thumbRect.Width + 1f * s, thumbRect.Height + 1f * s);

            using (var thumb = new LinearGradientBrush(
                new RectangleF(thumbRect.X, thumbRect.Y - 1f * s, thumbRect.Width, thumbRect.Height + 2f * s),
                Color.FromArgb(250, 244, 246, 250),
                Color.FromArgb(230, 122, 126, 134),
                90f))
            {
                var blend = new ColorBlend(3);
                blend.Colors = new[]
                {
                    Color.FromArgb(255, 246, 247, 250),
                    Color.FromArgb(255, 186, 190, 198),
                    Color.FromArgb(255, 104, 108, 116)
                };
                blend.Positions = new[] { 0f, 0.52f, 1f };
                thumb.InterpolationColors = blend;
                g.FillEllipse(thumb, thumbRect);
            }
            using (var ring = new Pen(Color.FromArgb(210, 30, 32, 36), 1.1f * s))
                g.DrawEllipse(ring, thumbRect);

            float innerR = radius * 0.44f;
            var innerRect = new RectangleF(thumbX - innerR, cy - innerR, innerR * 2f, innerR * 2f);
            using (var inner = new LinearGradientBrush(
                new RectangleF(innerRect.X, innerRect.Y, innerRect.Width, innerRect.Height),
                Color.FromArgb(255, 255, 206, 104),
                Color.FromArgb(255, 214, 128, 14),
                90f))
                g.FillEllipse(inner, innerRect);
            using (var innerRing = new Pen(Color.FromArgb(140, 120, 70, 8), 0.9f * s))
                g.DrawEllipse(innerRing, innerRect);

            using var shine = new Pen(Color.FromArgb(180, 255, 255, 255), 1.2f * s);
            g.DrawArc(shine, thumbRect.X + 2.4f * s, thumbRect.Y + 2.2f * s, thumbRect.Width - 4.8f * s, thumbRect.Height - 4.8f * s, 200, 70);
        }
        else
        {
            using var thumb = new SolidBrush(Color.FromArgb(150, 112, 114, 120));
            g.FillEllipse(thumb, thumbRect);
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Enabled || e.Button != MouseButtons.Left) return;
        Focus();
        _dragging = true;
        Capture = true;
        Value = XToValue(e.X);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging && Enabled)
            Value = XToValue(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragging)
        {
            _dragging = false;
            Capture = false;
            Invalidate();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!Enabled) return;
        Value += e.Delta > 0 ? 1 : -1;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;
        int step = Math.Max(1, (_maximum - _minimum) / 20);
        if (e.KeyCode == Keys.Left) { Value -= step; e.Handled = true; }
        else if (e.KeyCode == Keys.Right) { Value += step; e.Handled = true; }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }
}

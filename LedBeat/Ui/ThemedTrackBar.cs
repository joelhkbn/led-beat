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
        Size = new Size(280, 28);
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

    private const float PadX = 9f;

    private float ValueToX(int v)
    {
        float span = Math.Max(1f, Width - PadX * 2f);
        float t = _maximum > _minimum ? (v - _minimum) / (float)(_maximum - _minimum) : 0f;
        return PadX + t * span;
    }

    private int XToValue(float x)
    {
        float span = Math.Max(1f, Width - PadX * 2f);
        float t = Math.Clamp((x - PadX) / span, 0f, 1f);
        return (int)Math.Round(_minimum + t * (_maximum - _minimum));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float cy = Height / 2f - 2f;
        float x0 = PadX;
        float x1 = Width - PadX;
        float thumbX = ValueToX(_value);

        using (var bgBrush = new SolidBrush(Enabled ? Color.FromArgb(220, 54, 62, 82) : Color.FromArgb(120, 54, 62, 82)))
            Theme.FillRound(g, new RectangleF(x0, cy - 2f, x1 - x0, 4f), 2f, bgBrush);

        if (thumbX > x0 + 0.5f)
        {
            var fillRect = new RectangleF(x0, cy - 2.2f, thumbX - x0, 4.4f);
            using var fill = new LinearGradientBrush(
                new RectangleF(x0 - 1f, cy - 3f, Math.Max(2f, x1 - x0 + 2f), 6f),
                Color.FromArgb(Enabled ? 255 : 130, 238, 170, 66),
                Color.FromArgb(Enabled ? 255 : 130, 255, 220, 140),
                0f);
            Theme.FillRound(g, fillRect, 2.2f, fill);
        }

        if (Enabled)
        {
            using var tickBrush = new SolidBrush(Color.FromArgb(110, 86, 96, 120));
            int ticks = 9;
            for (int i = 0; i < ticks; i++)
            {
                float tx = x0 + (x1 - x0) * i / (ticks - 1);
                g.FillEllipse(tickBrush, tx - 1.1f, cy + 9f, 2.2f, 2.2f);
            }
        }

        float radius = _hover || _dragging ? 7.5f : 7f;
        if (Enabled)
        {
            using var glow = new SolidBrush(Color.FromArgb(55, 245, 196, 92));
            g.FillEllipse(glow, thumbX - 13f, cy - 13f, 26f, 26f);
        }
        var thumbRect = new RectangleF(thumbX - radius, cy - radius, radius * 2f, radius * 2f);
        if (Enabled)
        {
            using var thumb = new LinearGradientBrush(
                new RectangleF(thumbRect.X, thumbRect.Y - 1f, thumbRect.Width, thumbRect.Height + 2f),
                Color.FromArgb(255, 255, 226, 156),
                Color.FromArgb(235, 220, 160, 58),
                90f);
            g.FillEllipse(thumb, thumbRect);
            using var ring = new Pen(Color.FromArgb(180, 255, 242, 205), 1f);
            g.DrawEllipse(ring, thumbRect);
        }
        else
        {
            using var thumb = new SolidBrush(Color.FromArgb(150, 120, 130, 150));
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

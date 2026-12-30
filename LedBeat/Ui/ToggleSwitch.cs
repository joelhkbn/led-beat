using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace LedBeat.Ui;

public sealed class ToggleSwitch : Control
{
    private bool _checked;
    private bool _hover;

    public event EventHandler CheckedChanged;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Font = Theme.MakeSemibold(8.5f);
        TabStop = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float s = Theme.ScaleOf(this);

        using var textBrush = new SolidBrush(Enabled ? Theme.TextMain : Theme.TextMuted);
        var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(Text ?? "", Font, textBrush, new RectangleF(0, 0, Width - 42f * s, Height), sf);

        var track = new RectangleF(Width - 38f * s, Height / 2f - 9f * s, 36f * s, 18f * s);
        Color trackColor = _checked
            ? (_hover ? Theme.GoldLight : Theme.Gold)
            : (_hover ? Color.FromArgb(52, 54, 60) : Color.FromArgb(38, 40, 45));
        Theme.FillRound(g, track, 9f * s, trackColor);
        if (_checked)
        {
            using var glow = new SolidBrush(Color.FromArgb(40, Theme.Gold));
            g.FillEllipse(glow, track.X - 4f * s, track.Y - 4f * s, track.Width + 8f * s, track.Height + 8f * s);
        }

        float knobX = _checked ? track.Right - 15f * s : track.X + 3f * s;
        var knob = new RectangleF(knobX, track.Y + 3f * s, 12f * s, 12f * s);
        using var knobBrush = new SolidBrush(_checked ? Color.FromArgb(255, 250, 236) : Color.FromArgb(165, 168, 176));
        g.FillEllipse(knobBrush, knob);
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
        Checked = !Checked;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            Checked = !Checked;
            e.Handled = true;
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }
}

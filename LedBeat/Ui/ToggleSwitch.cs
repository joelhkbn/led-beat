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

        using var textBrush = new SolidBrush(Enabled ? Theme.TextMain : Theme.TextMuted);
        var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(Text ?? "", Font, textBrush, new RectangleF(0, 0, Width - 42, Height), sf);

        var track = new RectangleF(Width - 38f, Height / 2f - 9f, 36f, 18f);
        Color trackColor = _checked
            ? (_hover ? Color.FromArgb(255, 222, 146) : Theme.Gold)
            : (_hover ? Color.FromArgb(70, 82, 108) : Color.FromArgb(42, 50, 70));
        Theme.FillRound(g, track, 9f, trackColor);
        if (_checked)
        {
            using var glow = new SolidBrush(Color.FromArgb(45, 245, 196, 92));
            g.FillEllipse(glow, track.X - 4f, track.Y - 4f, track.Width + 8f, track.Height + 8f);
        }

        float knobX = _checked ? track.Right - 15f : track.X + 3f;
        var knob = new RectangleF(knobX, track.Y + 3f, 12f, 12f);
        using var knobBrush = new SolidBrush(_checked ? Color.FromArgb(255, 250, 236) : Color.FromArgb(180, 192, 210));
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

using System.Drawing.Drawing2D;

namespace LedBeat.Ui;

public enum WindowButtonKind
{
    Minimize,
    Maximize,
    Restore,
    Close
}

public sealed class WindowButton : Control
{
    private bool _hover;
    private bool _pressed;

    public WindowButtonKind Kind { get; set; } = WindowButtonKind.Maximize;

    public WindowButton()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Size = Theme.Sz(this, 32, 30);
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = Theme.ScaleOf(this);
        var rect = new RectangleF(0.5f * s, 0.5f * s, Width - 1f * s, Height - 1f * s);
        Color fill = Color.Transparent;
        if (Kind == WindowButtonKind.Close)
        {
            if (_pressed) fill = Color.FromArgb(215, 154, 38, 30);
            else if (_hover) fill = Color.FromArgb(232, 196, 43, 28);
        }
        else
        {
            if (_pressed) fill = Color.FromArgb(64, 255, 255, 255);
            else if (_hover) fill = Color.FromArgb(36, 255, 255, 255);
        }
        if (fill.A > 0)
        {
            using var b = new SolidBrush(fill);
            Theme.FillRound(g, rect, 7f * s, b);
        }

        bool hotClose = Kind == WindowButtonKind.Close && (_hover || _pressed);
        Color color = hotClose ? Color.White : (_hover ? Theme.TextMain : Theme.TextDim);
        IconType icon = Kind switch
        {
            WindowButtonKind.Minimize => IconType.Minimize,
            WindowButtonKind.Restore => IconType.Restore,
            WindowButtonKind.Close => IconType.Close,
            _ => IconType.Maximize
        };
        float size = 14f * s;
        Theme.DrawIcon(g, icon,
            new RectangleF((Width - size) / 2f, (Height - size) / 2f, size, size), color, 1.5f * s);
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
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_pressed)
        {
            _pressed = false;
            Invalidate();
        }
        base.OnMouseUp(e);
    }
}

using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace LedBeat.Ui;

public enum ButtonStyle
{
    Glass,
    Primary
}

public sealed class ThemedButton : Control
{
    private bool _hover;
    private bool _pressed;

    public ButtonStyle Style { get; set; } = ButtonStyle.Glass;
    public IconType Icon { get; set; } = IconType.None;
    public bool Active { get; set; }
    public float Radius { get; set; } = 9f;

    public ThemedButton()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Font = Theme.MakeSemibold(9.5f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        bool primary = Style == ButtonStyle.Primary || Active;

        if (!Enabled)
        {
            Theme.FillRound(g, rect, Radius, Color.FromArgb(160, 22, 27, 40));
            Theme.DrawRound(g, rect, Radius, Color.FromArgb(70, 80, 90, 110), 1.1f);
            DrawContent(g, Color.FromArgb(110, 122, 142));
            return;
        }

        if (primary)
        {
            Color top = _pressed ? Color.FromArgb(228, 172, 68) : _hover ? Color.FromArgb(255, 218, 138) : Color.FromArgb(250, 205, 110);
            Color bottom = _pressed ? Color.FromArgb(196, 140, 44) : _hover ? Color.FromArgb(244, 186, 72) : Color.FromArgb(228, 170, 58);
            using (var fill = new LinearGradientBrush(rect, top, bottom, 90f))
                Theme.FillRound(g, rect, Radius, fill);
            using (var border = new Pen(Color.FromArgb(210, 255, 236, 190), 1.1f))
            using (var path = Theme.RoundRect(rect, Radius))
                g.DrawPath(border, path);
            if (_hover && !_pressed)
            {
                using var glow = new Pen(Color.FromArgb(50, 255, 220, 150), 3f);
                using var path = Theme.RoundRect(new RectangleF(1.5f, 1.5f, Width - 4f, Height - 4f), Radius - 1f);
                g.DrawPath(glow, path);
            }
            DrawContent(g, Theme.DarkInk);
        }
        else
        {
            Color top = _pressed ? Color.FromArgb(230, 10, 15, 26) : _hover ? Color.FromArgb(235, 26, 34, 54) : Color.FromArgb(222, 16, 22, 38);
            Color bottom = _pressed ? Color.FromArgb(230, 7, 10, 18) : _hover ? Color.FromArgb(235, 18, 24, 40) : Color.FromArgb(222, 9, 13, 24);
            using (var fill = new LinearGradientBrush(rect, top, bottom, 90f))
                Theme.FillRound(g, rect, Radius, fill);
            Color borderColor = _hover ? Color.FromArgb(190, 245, 196, 92) : Color.FromArgb(95, 86, 100, 128);
            using (var border = new Pen(borderColor, _hover ? 1.4f : 1.1f))
            using (var path = Theme.RoundRect(rect, Radius))
                g.DrawPath(border, path);
            DrawContent(g, Theme.TextMain);
        }
    }

    private void DrawContent(Graphics g, Color color)
    {
        string text = Text ?? "";
        var font = Font;
        float iconSize = Icon != IconType.None ? 17f : 0f;
        float gap = Icon != IconType.None && text.Length > 0 ? 7f : 0f;
        var textSize = g.MeasureString(text, font);
        float total = iconSize + gap + textSize.Width;
        float x = (Width - total) / 2f;
        float cy = Height / 2f;

        if (Icon != IconType.None)
        {
            Theme.DrawIcon(g, Icon, new RectangleF(x, cy - iconSize / 2f, iconSize, iconSize), color, 1.8f);
            x += iconSize + gap;
        }

        using var brush = new SolidBrush(color);
        var sf = new StringFormat { LineAlignment = StringAlignment.Center };
        g.DrawString(text, font, brush, new RectangleF(x, 0, Width - x, Height), sf);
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
        if (e.Button == MouseButtons.Left && Enabled)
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

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }
}

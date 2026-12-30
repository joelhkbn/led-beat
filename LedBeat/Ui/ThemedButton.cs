using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace LedBeat.Ui;

public enum ButtonStyle
{
    Glass,
    Primary,
    Ghost
}

public sealed class ThemedButton : Control
{
    private bool _hover;
    private bool _pressed;

    public ButtonStyle Style { get; set; } = ButtonStyle.Glass;
    public IconType Icon { get; set; } = IconType.None;
    public bool Active { get; set; }
    public float Radius { get; set; } = 10f;
    public float IconSize { get; set; } = 17f;
    public float IconGap { get; set; } = 7f;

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
        float s = Theme.ScaleOf(this);
        float radius = Radius * s;
        var rect = new RectangleF(0.5f * s, 0.5f * s, Width - 1.5f * s, Height - 1.5f * s);
        bool primary = Style == ButtonStyle.Primary || Active;

        if (Style == ButtonStyle.Ghost && !Active)
        {
            if (!Enabled)
            {
                DrawContent(g, Color.FromArgb(110, Theme.TextMuted), s);
                return;
            }
            if (_pressed || _hover)
            {
                using var b = new SolidBrush(_pressed ? Color.FromArgb(230, Theme.SurfaceHover) : Color.FromArgb(150, Theme.SurfaceHover));
                Theme.FillRound(g, rect, radius, b);
            }
            DrawContent(g, _hover || _pressed ? Theme.TextMain : Theme.TextDim, s);
            return;
        }

        if (!Enabled)
        {
            Theme.FillRound(g, rect, radius, Color.FromArgb(150, Theme.Surface));
            Theme.DrawRound(g, rect, radius, Color.FromArgb(110, Theme.FieldBorder), 1.1f * s);
            DrawContent(g, Color.FromArgb(110, Theme.TextMuted), s);
            return;
        }

        if (primary)
        {
            Color top = _pressed ? Color.FromArgb(224, 148, 30) : _hover ? Color.FromArgb(255, 196, 78) : Color.FromArgb(250, 178, 48);
            Color bottom = _pressed ? Color.FromArgb(198, 124, 18) : _hover ? Color.FromArgb(240, 162, 36) : Color.FromArgb(232, 152, 24);
            using (var fill = new LinearGradientBrush(rect, top, bottom, 90f))
                Theme.FillRound(g, rect, radius, fill);
            using (var border = new Pen(Color.FromArgb(110, 255, 226, 166), 1f * s))
            using (var path = Theme.RoundRect(rect, radius))
                g.DrawPath(border, path);
            DrawContent(g, Theme.DarkInk, s);
        }
        else
        {
            Color top = _pressed ? Color.FromArgb(240, Theme.Surface) : _hover ? Color.FromArgb(245, Theme.SurfaceHover) : Color.FromArgb(235, 23, 24, 28);
            Color bottom = _pressed ? Color.FromArgb(240, Theme.Charcoal) : _hover ? Color.FromArgb(245, 22, 23, 27) : Color.FromArgb(235, 16, 17, 20);
            using (var fill = new LinearGradientBrush(rect, top, bottom, 90f))
                Theme.FillRound(g, rect, radius, fill);
            Color borderColor = _hover ? Color.FromArgb(170, Theme.Gold) : Color.FromArgb(150, Theme.FieldBorder);
            using (var border = new Pen(borderColor, (_hover ? 1.3f : 1.1f) * s))
            using (var path = Theme.RoundRect(rect, radius))
                g.DrawPath(border, path);
            DrawContent(g, _hover ? Theme.TextMain : Color.FromArgb(228, 228, 232), s);
        }
    }

    private void DrawContent(Graphics g, Color color, float s)
    {
        string text = Text ?? "";
        var font = Font;
        float iconSize = Icon != IconType.None ? IconSize * s : 0f;
        float gap = Icon != IconType.None && text.Length > 0 ? IconGap * s : 0f;
        SizeF textSize = text.Length > 0 ? g.MeasureString(text, font, 1000, StringFormat.GenericTypographic) : SizeF.Empty;
        float total = iconSize + gap + textSize.Width;
        float x = (Width - total) / 2f;
        float cy = Height / 2f;

        if (Icon != IconType.None)
        {
            Theme.DrawIcon(g, Icon, new RectangleF(x, cy - iconSize / 2f, iconSize, iconSize), color, 1.9f * s);
            x += iconSize + gap;
        }

        if (text.Length > 0)
        {
            using var brush = new SolidBrush(color);
            var sf = new StringFormat
            {
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip,
                Trimming = StringTrimming.EllipsisCharacter
            };
            g.DrawString(text, font, brush, new RectangleF(x, 0, Width - x + 1f, Height), sf);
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

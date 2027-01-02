using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace LedBeat.Ui;

public sealed class ValueBadge : Control
{
    public ValueBadge()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Font = Theme.MakeSemibold(10.2f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float s = Theme.ScaleOf(this);
        using var brush = new SolidBrush(Enabled ? Theme.GoldLight : Theme.TextMuted);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Far,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap,
            Trimming = StringTrimming.EllipsisCharacter
        };
        g.DrawString(Text ?? "", Font, brush, new RectangleF(0, 0, Width - 1f * s, Height), sf);
    }

    public override string Text
    {
        get => base.Text;
        set { base.Text = value; Invalidate(); }
    }
}

public sealed class StatusLine : Control
{
    private bool _isError;
    private bool _isWarning;

    public bool IsError
    {
        get => _isError;
        set { _isError = value; Invalidate(); }
    }

    public bool IsWarning
    {
        get => _isWarning;
        set { _isWarning = value; Invalidate(); }
    }

    public bool GreenText { get; set; } = true;

    public StatusLine()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Font = Theme.MakeText(9f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (string.IsNullOrEmpty(Text)) return;

        float s = Theme.ScaleOf(this);
        var dotColor = _isError ? Theme.Bad : _isWarning ? Theme.GoldLight : Theme.Good;
        float cy = Height / 2f;
        using (var glow = new SolidBrush(Color.FromArgb(55, dotColor)))
            g.FillEllipse(glow, 1f * s, cy - 5.5f * s, 11f * s, 11f * s);
        using (var dot = new SolidBrush(dotColor))
            g.FillEllipse(dot, 3.5f * s, cy - 3.5f * s, 7f * s, 7f * s);

        var textColor = _isError ? Theme.Bad : _isWarning ? Theme.GoldLight : (GreenText ? Color.FromArgb(226, Theme.Good) : Theme.TextDim);
        using var brush = new SolidBrush(textColor);
        var sf = new StringFormat
        {
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        g.DrawString(Text, Font, brush, new RectangleF(17f * s, 0, Width - 18f * s, Height), sf);
    }

    public override string Text
    {
        get => base.Text;
        set { base.Text = value; Invalidate(); }
    }
}

public sealed class SectionToggle : Control
{
    private bool _hover;
    private bool _expanded;

    public event EventHandler Toggled;

    public SectionToggle()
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
        Font = Theme.MakeSemibold(9.8f);
        Size = Theme.Sz(this, 300, 32);
    }

    public bool Expanded
    {
        get => _expanded;
        set { _expanded = value; Invalidate(); }
    }

    public void Toggle()
    {
        _expanded = !_expanded;
        Invalidate();
        Toggled?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float s = Theme.ScaleOf(this);
        float cy = Height / 2f;
        Theme.DrawIcon(g, _expanded ? IconType.ChevronDown : IconType.ChevronRight,
            new RectangleF(1f * s, cy - 7f * s, 14f * s, 14f * s), _hover ? Theme.Gold : Theme.TextDim, 1.8f * s);

        using var brush = new SolidBrush(_hover ? Theme.GoldLight : Theme.TextMain);
        using var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(Text ?? "", Font, brush, new RectangleF(22f * s, 0, Width - 24f * s, Height), sf);

        using var line = new Pen(_hover ? Color.FromArgb(110, Theme.Gold) : Theme.Line, 1f * s);
        g.DrawLine(line, 0f, Height - 0.5f * s, Width, Height - 0.5f * s);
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
        if (e.Button == MouseButtons.Left)
        {
            Focus();
            Toggle();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            Toggle();
            e.Handled = true;
        }
    }
}

public sealed class Divider : Control
{
    public Divider()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Enabled = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using var brush = new LinearGradientBrush(new Rectangle(0, 0, 1, Math.Max(1, Height)),
            Color.FromArgb(0, 90, 102, 130), Color.FromArgb(120, 90, 102, 130), 90f);
        g.FillRectangle(brush, 0, 0, 1, Height);
    }
}

public sealed class HintLabel : Control
{
    public HintLabel()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Font = Theme.MakeText(8.5f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float s = Theme.ScaleOf(this);
        Theme.DrawIcon(g, IconType.Info, new RectangleF(1f * s, 2f * s, 15f * s, 15f * s), Theme.TextDim, 1.5f * s);

        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        var rect = new Rectangle(Theme.Si(this, 22), 0, Math.Max(10, Width - Theme.Si(this, 22)), Height);
        TextRenderer.DrawText(g, Text ?? "", Font, rect, Theme.TextDim, flags);
    }

    public override string Text
    {
        get => base.Text;
        set { base.Text = value; Invalidate(); }
    }
}

public sealed class MiniEq : Control
{
    private static readonly float[] Heights = { 0.38f, 0.68f, 0.48f, 0.92f, 0.58f, 0.30f };

    public MiniEq()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Enabled = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = Theme.ScaleOf(this);
        using var brush = new SolidBrush(Color.FromArgb(210, Theme.Gold));
        float gap = 2f * s;
        float barW = (Width - gap * (Heights.Length - 1)) / Heights.Length;
        for (int i = 0; i < Heights.Length; i++)
        {
            float h = Math.Max(3f * s, Height * Heights[i]);
            float x = i * (barW + gap);
            float y = Height - h;
            using var p = Theme.RoundRect(new RectangleF(x, y, barW, h), barW / 2f);
            g.FillPath(brush, p);
        }
    }
}

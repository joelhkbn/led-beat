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
        Font = Theme.MakeSemibold(9f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var fill = new LinearGradientBrush(rect,
                   Color.FromArgb(235, 16, 22, 36),
                   Color.FromArgb(235, 9, 13, 24),
                   90f))
        {
            Theme.FillRound(g, rect, 7f, fill);
        }
        Theme.DrawRound(g, rect, 7f, Color.FromArgb(90, 80, 94, 122), 1.1f);

        using var brush = new SolidBrush(Theme.TextMain);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(Text, Font, brush, rect, sf);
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

    public bool IsError
    {
        get => _isError;
        set { _isError = value; Invalidate(); }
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
        Font = Theme.MakeText(8.5f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (string.IsNullOrEmpty(Text)) return;

        var iconColor = _isError ? Theme.Bad : Theme.Good;
        Theme.DrawIcon(g, _isError ? IconType.Info : IconType.Check,
            new RectangleF(1f, Height / 2f - 7f, 14f, 14f), iconColor, 1.6f);

        var textColor = _isError ? Theme.Bad : (GreenText ? Theme.Good : Theme.TextMain);
        using var brush = new SolidBrush(textColor);
        var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(Text, Font, brush, new RectangleF(22f, 0, Width - 24f, Height), sf);
    }

    public override string Text
    {
        get => base.Text;
        set { base.Text = value; Invalidate(); }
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
        Theme.DrawIcon(g, IconType.Info, new RectangleF(1f, 2f, 15f, 15f), Theme.TextDim, 1.5f);

        using var brush = new SolidBrush(Theme.TextDim);
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        var rect = new Rectangle(22, 0, Math.Max(10, Width - 22), Height);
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
        using var brush = new SolidBrush(Color.FromArgb(210, 245, 196, 92));
        float gap = 2f;
        float barW = (Width - gap * (Heights.Length - 1)) / Heights.Length;
        for (int i = 0; i < Heights.Length; i++)
        {
            float h = Math.Max(3f, Height * Heights[i]);
            float x = i * (barW + gap);
            float y = Height - h;
            using var p = Theme.RoundRect(new RectangleF(x, y, barW, h), barW / 2f);
            g.FillPath(brush, p);
        }
    }
}

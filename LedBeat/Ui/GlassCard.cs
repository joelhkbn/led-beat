using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace LedBeat.Ui;

public sealed class GlassCard : Control
{
    public string Number { get; set; } = "";
    public string Title { get; set; } = "";
    public IconType Icon { get; set; } = IconType.None;

    public GlassCard()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Font = Theme.MakeSemibold(9.8f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float s = Theme.ScaleOf(this);

        float x = 2f * s;
        float cy = 11f * s;
        using var goldBrush = new SolidBrush(Theme.Gold);
        using var titleBrush = new SolidBrush(Color.FromArgb(232, Theme.TextMain));

        if (!string.IsNullOrEmpty(Number))
        {
            var numSize = g.MeasureString(Number, Font);
            g.DrawString(Number, Font, goldBrush, x, cy - numSize.Height / 2f);
            x += numSize.Width + 4f * s;
        }

        if (Icon != IconType.None)
        {
            Theme.DrawIcon(g, Icon, new RectangleF(x, cy - 7f * s, 14f * s, 14f * s), Theme.Gold, 1.7f * s);
            x += 19f * s;
        }

        if (!string.IsNullOrEmpty(Title))
        {
            using var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString(Title, Font, titleBrush, new RectangleF(x, cy - 11f * s, Width - x, 22f * s), sf);
        }
    }
}

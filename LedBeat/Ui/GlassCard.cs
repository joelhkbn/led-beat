using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace LedBeat.Ui;

public sealed class GlassCard : Control
{
    private Bitmap _cache;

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
        Font = Theme.MakeSemibold(10.5f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0) return;
        if (_cache == null || _cache.Width != Width || _cache.Height != Height)
        {
            _cache?.Dispose();
            _cache = new Bitmap(Width, Height);
            using var cg = Graphics.FromImage(_cache);
            DrawCard(cg);
        }
        e.Graphics.DrawImageUnscaled(_cache, 0, 0);
    }

    private void DrawCard(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float radius = 15f;

        using (var fill = new LinearGradientBrush(rect,
                   Color.FromArgb(232, 22, 30, 48),
                   Color.FromArgb(232, 9, 13, 24),
                   90f))
        {
            Theme.FillRound(g, rect, radius, fill);
        }

        using (var borderBrush = new LinearGradientBrush(rect,
                   Color.FromArgb(165, 246, 198, 96),
                   Color.FromArgb(70, 90, 102, 130),
                   35f))
        using (var borderPen = new Pen(borderBrush, 1.3f))
        using (var path = Theme.RoundRect(rect, radius))
        {
            g.DrawPath(borderPen, path);
        }

        using (var topLine = new Pen(Color.FromArgb(28, 255, 255, 255), 1f))
        {
            g.DrawLine(topLine, radius, 1.6f, Width - radius, 1.6f);
        }

        float x = 18f;
        float cy = 23f;
        using var numFont = Theme.MakeSemibold(10.5f);
        using var titleFont = Theme.MakeSemibold(10.5f);
        using var goldBrush = new SolidBrush(Theme.Gold);
        using var titleBrush = new SolidBrush(Theme.TextMain);

        if (!string.IsNullOrEmpty(Number))
        {
            var numSize = g.MeasureString(Number, numFont);
            g.DrawString(Number, numFont, goldBrush, x, cy - numSize.Height / 2f);
            x += numSize.Width + 5f;
        }

        if (Icon != IconType.None)
        {
            Theme.DrawIcon(g, Icon, new RectangleF(x, cy - 8f, 16f, 16f), Theme.Gold, 1.8f);
            x += 22f;
        }

        if (!string.IsNullOrEmpty(Title))
        {
            var titleSize = g.MeasureString(Title, titleFont);
            g.DrawString(Title, titleFont, titleBrush, x, cy - titleSize.Height / 2f);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cache?.Dispose();
            _cache = null;
        }
        base.Dispose(disposing);
    }
}

using System.Drawing.Drawing2D;
using System.Drawing.Text;
using LedBeat.Ui;
using LedBeat.Update;

namespace LedBeat;

public sealed class UpdateForm : Form
{
    private readonly ThemedButton _btnNow;
    private readonly ThemedButton _btnLater;
    public bool Accepted { get; private set; }

    private UpdateForm(UpdateInfo info, string currentVersion)
    {
        Text = "Update LED Beat";
        ClientSize = new Size(560, 430);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(8, 12, 22);
        ForeColor = Theme.TextMain;
        Font = Theme.MakeText(9.5f);
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw, true);

        Controls.Add(new Label
        {
            Text = "Update Tersedia",
            Font = new Font(Theme.FontDisplay, 21f, FontStyle.Italic),
            ForeColor = Theme.GoldLight,
            BackColor = Color.Transparent,
            Location = new Point(22, 16),
            Size = new Size(510, 38)
        });

        Controls.Add(new Label
        {
            Text = $"LED Beat v{info.VersionText} sudah tersedia. Kamu memakai v{currentVersion}.",
            Font = Theme.MakeSemibold(10.5f),
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent,
            Location = new Point(24, 62),
            Size = new Size(512, 24)
        });

        if (!string.IsNullOrWhiteSpace(info.ReleaseName))
        {
            Controls.Add(new Label
            {
                Text = info.ReleaseName,
                Font = Theme.MakeText(9f),
                ForeColor = Theme.Gold,
                BackColor = Color.Transparent,
                Location = new Point(24, 88),
                Size = new Size(512, 20)
            });
        }

        string notes = (info.Body ?? "").Trim();
        if (notes.Length > 12000) notes = notes.Substring(0, 12000) + "\n…";
        if (string.IsNullOrEmpty(notes)) notes = "Tidak ada catatan rilis.";

        var txt = new TextBox
        {
            Text = notes.Replace("\r\n", "\n").Replace("\n", "\r\n"),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(12, 17, 30),
            ForeColor = Theme.TextDim,
            Font = Theme.MakeText(8.8f),
            Location = new Point(24, 116),
            Size = new Size(512, 224),
            TabStop = false
        };
        Controls.Add(txt);

        var lblNote = new Label
        {
            Text = "Aplikasi akan menutup sebentar, mengganti file, lalu terbuka lagi otomatis.",
            Font = Theme.MakeText(8f),
            ForeColor = Theme.TextMuted,
            BackColor = Color.Transparent,
            Location = new Point(24, 368),
            Size = new Size(240, 34)
        };
        Controls.Add(lblNote);

        _btnLater = new ThemedButton
        {
            Text = "Nanti",
            Location = new Point(270, 358),
            Size = new Size(100, 40),
            Font = Theme.MakeSemibold(9.5f)
        };
        _btnLater.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(_btnLater);

        _btnNow = new ThemedButton
        {
            Text = "Perbarui Sekarang",
            Icon = IconType.Refresh,
            Style = ButtonStyle.Primary,
            Location = new Point(378, 358),
            Size = new Size(158, 40),
            Font = Theme.MakeSemibold(9.5f)
        };
        _btnNow.Click += (_, _) => { Accepted = true; DialogResult = DialogResult.OK; Close(); };
        Controls.Add(_btnNow);

        WindowChrome.ApplyDarkTitleBar(this);
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
        };
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new LinearGradientBrush(ClientRectangle,
            Color.FromArgb(14, 22, 40), Color.FromArgb(4, 6, 12), 65f);
        e.Graphics.FillRectangle(brush, ClientRectangle);

        using var glow = new GraphicsPath();
        glow.AddEllipse(ClientSize.Width * 0.45f, -ClientSize.Height * 0.30f,
            ClientSize.Width * 0.85f, ClientSize.Height * 0.65f);
        using var pgb = new PathGradientBrush(glow)
        {
            CenterColor = Color.FromArgb(90, 246, 178, 74),
            SurroundColors = new[] { Color.FromArgb(0, 246, 178, 74) },
            CenterPoint = new PointF(ClientSize.Width * 0.92f, 10f)
        };
        e.Graphics.FillPath(pgb, glow);
    }

    public static bool Show(IWin32Window owner, UpdateInfo info, string currentVersion)
    {
        using var form = new UpdateForm(info, currentVersion);
        return DialogHelper.ShowDialog(form, owner) == DialogResult.OK && form.Accepted;
    }
}

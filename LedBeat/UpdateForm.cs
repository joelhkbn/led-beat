using System.Drawing.Drawing2D;
using System.Drawing.Text;
using LedBeat.Ui;
using LedBeat.Update;

namespace LedBeat;

public sealed class UpdateForm : Form
{
    private readonly ThemedButton _btnNow;
    private readonly ThemedButton _btnLater;
    private readonly List<(Control Control, Rectangle Logical)> _layout = new();
    public bool Accepted { get; private set; }

    private UpdateForm(UpdateInfo info, string currentVersion)
    {
        AutoScaleMode = AutoScaleMode.None;
        Text = "Update LED Beat";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Charcoal;
        ForeColor = Theme.TextMain;
        Font = Theme.MakeText(9.5f);
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw, true);

        AddAt(new Label
        {
            Text = "Update Tersedia",
            Font = Theme.MakeDisplay(21f),
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent
        }, 22, 16, 510, 38);

        AddAt(new Label
        {
            Text = $"LED Beat v{info.VersionText} sudah tersedia. Kamu memakai v{currentVersion}.",
            Font = Theme.MakeSemibold(10.5f),
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent
        }, 24, 62, 512, 24);

        if (!string.IsNullOrWhiteSpace(info.ReleaseName))
        {
            AddAt(new Label
            {
                Text = info.ReleaseName,
                Font = Theme.MakeText(9f),
                ForeColor = Theme.Gold,
                BackColor = Color.Transparent
            }, 24, 88, 512, 20);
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
            BackColor = Theme.Surface,
            ForeColor = Theme.TextDim,
            Font = Theme.MakeText(8.8f),
            TabStop = false
        };
        AddAt(txt, 24, 116, 512, 224);

        AddAt(new Label
        {
            Text = "Aplikasi akan menutup sebentar, mengganti file, lalu terbuka lagi otomatis.",
            Font = Theme.MakeText(8f),
            ForeColor = Theme.TextMuted,
            BackColor = Color.Transparent
        }, 24, 368, 240, 34);

        _btnLater = new ThemedButton
        {
            Text = "Nanti",
            Font = Theme.MakeSemibold(9.5f)
        };
        _btnLater.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        AddAt(_btnLater, 270, 358, 100, 40);

        _btnNow = new ThemedButton
        {
            Text = "Perbarui Sekarang",
            Icon = IconType.Refresh,
            Style = ButtonStyle.Primary,
            Font = Theme.MakeSemibold(9.5f)
        };
        _btnNow.Click += (_, _) => { Accepted = true; DialogResult = DialogResult.OK; Close(); };
        AddAt(_btnNow, 378, 358, 158, 40);

        ApplyDpiLayout();
        DpiChanged += (_, _) => { ApplyDpiLayout(); Invalidate(true); };
        Load += (_, _) => ApplyDpiLayout();

        WindowChrome.ApplyDarkTitleBar(this);
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
        };
    }

    private void AddAt(Control control, int x, int y, int w, int h)
    {
        Controls.Add(control);
        _layout.Add((control, new Rectangle(x, y, w, h)));
    }

    private void ApplyDpiLayout()
    {
        ClientSize = Theme.Sz(this, 560, 430);
        foreach (var (control, r) in _layout)
            control.Bounds = Theme.R(this, r.X, r.Y, r.Width, r.Height);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new LinearGradientBrush(ClientRectangle,
            Color.FromArgb(15, 16, 19), Color.FromArgb(8, 9, 11), 90f);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    public static bool Show(IWin32Window owner, UpdateInfo info, string currentVersion)
    {
        using var form = new UpdateForm(info, currentVersion);
        return DialogHelper.ShowDialog(form, owner) == DialogResult.OK && form.Accepted;
    }
}

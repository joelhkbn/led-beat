using System.Drawing.Drawing2D;
using LedBeat.Ui;

namespace LedBeat;

public sealed class OptionsForm : Form
{
    private readonly ToggleSwitch _chkStartMinimized;
    private readonly ToggleSwitch _chkAutoStart;
    private readonly ToggleSwitch _chkPauseLock;
    private readonly ThemedComboBox _cmbIdleOff;
    private readonly ToggleSwitch _chkHotkeys;
    private readonly ThemedButton _btnSave;
    private readonly ThemedButton _btnCancel;

    private static readonly int[] IdleMinutes = { 0, 1, 3, 5, 10, 30 };

    public bool StartMinimized => _chkStartMinimized.Checked;
    public bool AutoStartOnLaunch => _chkAutoStart.Checked;
    public bool PauseOnLock => _chkPauseLock.Checked;
    public int IdleOffMinutes => IdleMinutes[Math.Clamp(_cmbIdleOff.SelectedIndex, 0, IdleMinutes.Length - 1)];
    public bool GlobalHotkeys => _chkHotkeys.Checked;

    public OptionsForm(AppSettings s)
    {
        Text = "Opsi LED Beat";
        ClientSize = new Size(560, 510);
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
            Text = "Opsi LED Beat",
            Font = new Font(Theme.FontDisplay, 21f, FontStyle.Italic),
            ForeColor = Theme.GoldLight,
            BackColor = Color.Transparent,
            Location = new Point(22, 14),
            Size = new Size(510, 38)
        });
        Controls.Add(new Label
        {
            Text = "Atur perilaku aplikasi saat dibuka dan saat laptop tidak dipakai.",
            Font = Theme.MakeText(9f),
            ForeColor = Theme.TextDim,
            BackColor = Color.Transparent,
            Location = new Point(24, 56),
            Size = new Size(512, 20)
        });

        _chkStartMinimized = new ToggleSwitch
        {
            Text = "Mulai diminimalkan ke tray",
            Location = new Point(24, 90),
            Size = new Size(510, 30),
            Checked = s.StartMinimized
        };
        Controls.Add(_chkStartMinimized);
        AddHint("Jendela tidak muncul saat dibuka — LED Beat langsung berjalan di tray. Klik ikon tray atau Ctrl+Alt+M untuk membuka.", 120, 30);

        _chkAutoStart = new ToggleSwitch
        {
            Text = "Mulai otomatis saat LED Beat dibuka",
            Location = new Point(24, 158),
            Size = new Size(510, 30),
            Checked = s.AutoStartOnLaunch
        };
        Controls.Add(_chkAutoStart);
        AddHint("Kalau aktif, mode Kedip/Pulsa langsung mendengarkan audio saat aplikasi terbuka.", 188);

        _chkPauseLock = new ToggleSwitch
        {
            Text = "Jeda saat layar terkunci / mati / sleep",
            Location = new Point(24, 222),
            Size = new Size(510, 30),
            Checked = s.PauseOnLock
        };
        Controls.Add(_chkPauseLock);
        AddHint("Lampu dikembalikan ke state awal, lalu otomatis lanjut saat laptop aktif lagi.", 252);

        Controls.Add(new Label
        {
            Text = "Auto-off saat audio diam:",
            Font = Theme.MakeText(9.5f),
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent,
            Location = new Point(24, 290),
            Size = new Size(220, 22)
        });
        _cmbIdleOff = new ThemedComboBox
        {
            Location = new Point(250, 284),
            Size = new Size(190, 34)
        };
        _cmbIdleOff.AddItems("Nonaktif", "1 menit", "3 menit", "5 menit", "10 menit", "30 menit");
        int idx = Array.IndexOf(IdleMinutes, s.IdleOffMinutes);
        _cmbIdleOff.SelectedIndex = idx >= 0 ? idx : 3;
        Controls.Add(_cmbIdleOff);
        AddHint("Berhenti mendengarkan & mengembalikan lampu setelah tidak ada suara selama waktu ini.", 322);

        _chkHotkeys = new ToggleSwitch
        {
            Text = "Hotkey global",
            Location = new Point(24, 352),
            Size = new Size(510, 30),
            Checked = s.GlobalHotkeys
        };
        Controls.Add(_chkHotkeys);
        AddHint("Ctrl+Alt+L = Mulai/Berhenti  •  Ctrl+Alt+1/2/3 = Kedip/Pulsa/Manual  •  Ctrl+Alt+M = tampil/sembunyi.", 382, 36);

        _btnCancel = new ThemedButton
        {
            Text = "Batal",
            Location = new Point(306, 452),
            Size = new Size(104, 40),
            Font = Theme.MakeSemibold(9.5f)
        };
        _btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(_btnCancel);

        _btnSave = new ThemedButton
        {
            Text = "Simpan",
            Icon = IconType.Save,
            Style = ButtonStyle.Primary,
            Location = new Point(420, 452),
            Size = new Size(116, 40),
            Font = Theme.MakeSemibold(9.5f)
        };
        _btnSave.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        Controls.Add(_btnSave);

        WindowChrome.ApplyDarkTitleBar(this);
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            else if (e.KeyCode == Keys.Enter && ActiveControl is not ToggleSwitch && ActiveControl is not ThemedComboBox)
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        };
    }

    private void AddHint(string text, int y, int height = 18)
    {
        Controls.Add(new Label
        {
            Text = text,
            Font = Theme.MakeText(8f),
            ForeColor = Theme.TextMuted,
            BackColor = Color.Transparent,
            Location = new Point(24, y),
            Size = new Size(512, height)
        });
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
}

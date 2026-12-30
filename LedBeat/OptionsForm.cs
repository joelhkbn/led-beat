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
    private readonly List<(Control Control, Rectangle Logical)> _layout = new();

    private static readonly int[] IdleMinutes = { 0, 1, 3, 5, 10, 30 };

    public bool StartMinimized => _chkStartMinimized.Checked;
    public bool AutoStartOnLaunch => _chkAutoStart.Checked;
    public bool PauseOnLock => _chkPauseLock.Checked;
    public int IdleOffMinutes => IdleMinutes[Math.Clamp(_cmbIdleOff.SelectedIndex, 0, IdleMinutes.Length - 1)];
    public bool GlobalHotkeys => _chkHotkeys.Checked;

    public OptionsForm(AppSettings s)
    {
        AutoScaleMode = AutoScaleMode.None;
        Text = "Opsi LED Beat";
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
            Text = "Opsi LED Beat",
            Font = Theme.MakeDisplay(21f),
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent
        }, 22, 14, 510, 38);
        AddAt(new Label
        {
            Text = "Atur perilaku aplikasi saat dibuka dan saat laptop tidak dipakai.",
            Font = Theme.MakeText(9f),
            ForeColor = Theme.TextDim,
            BackColor = Color.Transparent
        }, 24, 56, 512, 20);

        _chkStartMinimized = new ToggleSwitch
        {
            Text = "Mulai diminimalkan ke tray",
            Checked = s.StartMinimized
        };
        AddAt(_chkStartMinimized, 24, 90, 510, 30);
        AddHint("Jendela tidak muncul saat dibuka — LED Beat langsung berjalan di tray. Klik ikon tray atau Ctrl+Alt+M untuk membuka.", 120, 30);

        _chkAutoStart = new ToggleSwitch
        {
            Text = "Mulai otomatis saat LED Beat dibuka",
            Checked = s.AutoStartOnLaunch
        };
        AddAt(_chkAutoStart, 24, 158, 510, 30);
        AddHint("Kalau aktif, mode Blink/Pulse langsung mendengarkan audio saat aplikasi terbuka.", 188);

        _chkPauseLock = new ToggleSwitch
        {
            Text = "Jeda saat layar terkunci / mati / sleep",
            Checked = s.PauseOnLock
        };
        AddAt(_chkPauseLock, 24, 222, 510, 30);
        AddHint("Lampu dikembalikan ke state awal, lalu otomatis lanjut saat laptop aktif lagi.", 252);

        AddAt(new Label
        {
            Text = "Auto-off saat audio diam:",
            Font = Theme.MakeText(9.5f),
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent
        }, 24, 290, 220, 22);
        _cmbIdleOff = new ThemedComboBox();
        _cmbIdleOff.AddItems("Nonaktif", "1 menit", "3 menit", "5 menit", "10 menit", "30 menit");
        int idx = Array.IndexOf(IdleMinutes, s.IdleOffMinutes);
        _cmbIdleOff.SelectedIndex = idx >= 0 ? idx : 3;
        AddAt(_cmbIdleOff, 250, 284, 190, 34);
        AddHint("Berhenti mendengarkan & mengembalikan lampu setelah tidak ada suara selama waktu ini.", 322);

        _chkHotkeys = new ToggleSwitch
        {
            Text = "Hotkey global",
            Checked = s.GlobalHotkeys
        };
        AddAt(_chkHotkeys, 24, 352, 510, 30);
        AddHint("Ctrl+Alt+L = Mulai/Berhenti  •  Ctrl+Alt+1/2/3 = Blink/Pulse/Manual  •  Ctrl+Alt+M = tampil/sembunyi.", 382, 36);

        _btnCancel = new ThemedButton
        {
            Text = "Batal",
            Font = Theme.MakeSemibold(9.5f)
        };
        _btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        AddAt(_btnCancel, 306, 452, 104, 40);

        _btnSave = new ThemedButton
        {
            Text = "Simpan",
            Icon = IconType.Save,
            Style = ButtonStyle.Primary,
            Font = Theme.MakeSemibold(9.5f)
        };
        _btnSave.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        AddAt(_btnSave, 420, 452, 116, 40);

        ApplyDpiLayout();
        DpiChanged += (_, _) => { ApplyDpiLayout(); Invalidate(true); };
        Load += (_, _) => ApplyDpiLayout();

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

    private void AddAt(Control control, int x, int y, int w, int h)
    {
        Controls.Add(control);
        _layout.Add((control, new Rectangle(x, y, w, h)));
    }

    private void AddHint(string text, int y, int height = 18)
    {
        AddAt(new Label
        {
            Text = text,
            Font = Theme.MakeText(8f),
            ForeColor = Theme.TextMuted,
            BackColor = Color.Transparent
        }, 24, y, 512, height);
    }

    private void ApplyDpiLayout()
    {
        ClientSize = Theme.Sz(this, 560, 510);
        foreach (var (control, r) in _layout)
            control.Bounds = Theme.R(this, r.X, r.Y, r.Width, r.Height);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new LinearGradientBrush(ClientRectangle,
            Color.FromArgb(15, 16, 19), Color.FromArgb(8, 9, 11), 90f);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }
}

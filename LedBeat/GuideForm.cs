using System.Drawing.Drawing2D;
using System.Drawing.Text;
using LedBeat.Ui;

namespace LedBeat;

public sealed class GuideForm : Form
{
    private readonly Panel _scroll;
    private readonly ThemedButton _btnClose;
    private readonly Label _lblTip;

    private static readonly (string Number, IconType Icon, string Title, string Body, string[] Bullets)[] Cards =
    {
        ("1", IconType.Play, "Buka aplikasinya",
            "Klik dua kali LedBeat.exe atau shortcut LED Beat di Desktop. Kalau Windows bertanya izin Administrator saat pertama memasang layanan, klik Yes. Setelah itu, membuka LED Beat nggak perlu izin lagi. LED Beat langsung berjalan di tray — klik ikonnya di kanan bawah taskbar (atau tekan Ctrl+Alt+M) untuk membuka jendela. Kalau mau jendela langsung terbuka, matikan “Mulai diminimalkan ke tray” di ⚙ Opsi.",
            Array.Empty<string>()),
        ("2", IconType.Headphone, "Pilih sumber suara",
            "Biarkan di Audio Sistem (Loopback) supaya lampu mengikuti lagu dari Spotify, YouTube, atau pemutar musik apa pun. Pilih Mikrofon kalau ingin lampu mengikuti suara speaker di sekitar laptop.",
            Array.Empty<string>()),
        ("3", IconType.Gear, "Pilih mode",
            "Klik kotak Mode, lalu pilih salah satu:",
            new[]
            {
                "Blink — lampu nyala terang pas ada beat, lalu meredup pelan-pelan.",
                "Pulse — lampu terang-redup halus mengikuti kuatnya bass.",
                "Manual — atur sendiri terang lampu lewat bagian Kontrol manual."
            }),
        ("4", IconType.Play, "Tekan Mulai",
            "Putar lagu dari aplikasi apa pun, lalu klik tombol amber ▶ Mulai. Lihat visualizer spektrum bergerak di bagian bawah — makin kencang bass, makin tinggi bar-nya. Untuk berhenti, klik ■ Berhenti; lampu kembali seperti semula.",
            Array.Empty<string>()),
        ("5", IconType.Sliders, "Atur biar pas di telinga",
            "Geser slider Sensitivitas dan Kecerahan kapan saja, bahkan saat lagu sedang berjalan. Klik › Pengaturan lanjutan untuk opsi lainnya:",
            new[]
            {
                "Fade out — kecil = kedip tegas, besar = meredup lembut.",
                "Jarak min. kedip — besarkan kalau kedip terasa dobel.",
                "Saat diam — pilih lampu mati atau redup saat tidak ada beat.",
                "Autostart — buka LED Beat otomatis saat Windows menyala."
            }),
        ("6", IconType.Save, "Simpan preset favorit",
            "Sudah ketemu setelan yang paling pas? Klik ikon simpan (disket) di samping kotak Preset, kasih nama (misalnya “Lagu Santai”), lalu klik Simpan. Besok tinggal pilih preset itu dan tekan Mulai. Ikon tempat sampah menghapus preset. LED Beat juga otomatis mengingat pengaturan terakhir.",
            Array.Empty<string>()),
        ("7", IconType.Touch, "Kontrol manual tanpa lagu",
            "Buka › Kontrol manual, lalu geser slider (0–100%) atau klik tombol Mati / Redup / Terang. Lampu langsung berubah, nggak perlu klik Mulai.",
            Array.Empty<string>()),
        ("8", IconType.Info, "Kalau lampu nggak nyala",
            "Coba cek satu per satu:",
            new[]
            {
                "Pastikan lagu benar-benar berbunyi dan volume tidak 0.",
                "Pastikan Sumber Audio = Audio Sistem (Loopback) sesuai speaker/headphone.",
                "Klik ikon ↻ di kanan kotak audio, lalu pilih perangkatnya lagi.",
                "Coba tombol Tes Lampu — kalau lampu berkedip, berarti lampu sehat.",
                "Naikkan Sensitivitas atau pakai lagu yang bass/drumnya jelas."
            }),
        ("9", IconType.Check, "Aman dipakai",
            "Saat kamu klik Berhenti atau menutup aplikasi, lampu keyboard otomatis dikembalikan ke keadaan semula. Tombol Fn+F9 bawaan laptop juga tetap bisa dipakai kapan saja.",
            Array.Empty<string>()),
        ("10", IconType.Sliders, "Opsi, hotkey & menu tray",
            "Klik ikon ⚙ di kanan atas untuk membuka Opsi LED Beat. Ikon ⋯ berisi Cek update, Panduan, dan Info EC:",
            new[]
            {
                "Mulai diminimalkan ke tray — jendela tidak muncul saat dibuka, aplikasi langsung jalan di tray.",
                "Mulai otomatis saat LED Beat dibuka — mode Blink/Pulse langsung mendengarkan audio.",
                "Jeda saat layar terkunci / mati / sleep — lampu dipulihkan, lalu lanjut sendiri saat aktif lagi.",
                "Auto-off saat audio diam — pilihan Nonaktif / 1 / 3 / 5 / 10 / 30 menit.",
                "Hotkey global — Ctrl+Alt+L Mulai/Berhenti, Ctrl+Alt+1/2/3 Blink/Pulse/Manual, Ctrl+Alt+M tampil/sembunyi.",
                "Klik kanan ikon tray untuk menu cepat: Buka, Mulai/Berhenti, Mode, Cek Update, Opsi…, Keluar."
            })
    };

    public GuideForm()
    {
        AutoScaleMode = AutoScaleMode.None;
        Text = "Panduan LED Beat";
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

        _scroll = new Panel
        {
            BackColor = Color.FromArgb(11, 12, 14),
            AutoScroll = true,
            BorderStyle = BorderStyle.None
        };
        Controls.Add(_scroll);

        _lblTip = new Label
        {
            Text = "Tips: buka panduan ini kapan saja lewat ikon ⋯ di kanan atas jendela utama.",
            Font = Theme.MakeText(8.5f),
            ForeColor = Theme.TextDim,
            BackColor = Color.Transparent
        };
        Controls.Add(_lblTip);

        _btnClose = new ThemedButton
        {
            Text = "Mengerti, tutup",
            Style = ButtonStyle.Primary,
            Font = Theme.MakeSemibold(9.5f)
        };
        _btnClose.Click += (_, _) => Close();
        Controls.Add(_btnClose);

        BuildLayout();
        DpiChanged += (_, _) => { BuildLayout(); Invalidate(true); };
        Load += (_, _) => BuildLayout();
        WindowChrome.ApplyDarkTitleBar(this);
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Close();
        };
    }

    private void BuildLayout()
    {
        float s = Theme.ScaleOf(this);
        var wa = Screen.PrimaryScreen.WorkingArea;
        int desiredW = Theme.Si(this, 720);
        int desiredH = Theme.Si(this, 840);
        int maxW = Math.Max(Theme.Si(this, 420), wa.Width - Theme.Si(this, 32));
        int maxH = Math.Max(Theme.Si(this, 420), wa.Height - Theme.Si(this, 64));
        int cw = Math.Min(desiredW, maxW);
        int ch = Math.Min(desiredH, maxH);
        ClientSize = new Size(cw, ch);

        int side = Theme.Si(this, 20);
        int top = Theme.Si(this, 86);
        int btnW = Theme.Si(this, 172);
        int btnH = Theme.Si(this, 40);
        int btnY = ch - Theme.Si(this, 78);
        _btnClose.Bounds = new Rectangle(cw - side - btnW, btnY, btnW, btnH);
        _lblTip.Bounds = new Rectangle(Theme.Si(this, 24), ch - Theme.Si(this, 70),
            Math.Max(Theme.Si(this, 120), cw - side - btnW - Theme.Si(this, 44)), Theme.Si(this, 22));

        int scrollW = Math.Max(Theme.Si(this, 240), cw - side * 2);
        int scrollH = Math.Max(Theme.Si(this, 120), btnY - Theme.Si(this, 12) - top);
        _scroll.Bounds = new Rectangle(side, top, scrollW, scrollH);

        _scroll.SuspendLayout();
        foreach (Control c in _scroll.Controls.Cast<Control>().ToList())
        {
            _scroll.Controls.Remove(c);
            c.Dispose();
        }
        int width = Math.Max(Theme.Si(this, 200), scrollW - Theme.Si(this, 56));
        int x = Theme.Si(this, 8);
        int y = Theme.Si(this, 10);
        int cardGap = Theme.Si(this, 10);
        foreach (var spec in Cards)
        {
            var card = new GuideCard(spec.Number, spec.Icon, spec.Title, spec.Body, spec.Bullets)
            {
                Location = new Point(x, y),
                Size = new Size(width, Theme.Si(this, 10))
            };
            card.AutoSizeHeight();
            _scroll.Controls.Add(card);
            y += card.Height + cardGap;
        }
        _scroll.AutoScrollMinSize = new Size(0, y + Theme.Si(this, 6));
        _scroll.AutoScrollPosition = Point.Empty;
        _scroll.ResumeLayout(false);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new LinearGradientBrush(ClientRectangle,
            Color.FromArgb(15, 16, 19), Color.FromArgb(8, 9, 11), 90f);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float s = Theme.ScaleOf(this);

        using var titleFont = Theme.MakeDisplay(23f);
        using var titleBrush = new LinearGradientBrush(new RectangleF(22f * s, 14f * s, 360f * s, 40f * s),
            Theme.TextMain, Theme.GoldLight, 0f);
        g.DrawString("Panduan LED Beat", titleFont, titleBrush, 22f * s, 14f * s);

        using var subFont = Theme.MakeText(9.5f);
        using var subBrush = new SolidBrush(Theme.TextDim);
        g.DrawString("Cara pakai lampu keyboard mengikuti lagu — langkah demi langkah, gampang diikuti.", subFont, subBrush, 25f * s, 56f * s);
    }
}

public sealed class GuideCard : Control
{
    public string Number { get; }
    public IconType Icon { get; }
    public string Title { get; }
    public string Body { get; }
    public string[] Bullets { get; }

    private int _bodyH;
    private int _bulletsH;

    public GuideCard(string number, IconType icon, string title, string body, string[] bullets)
    {
        Number = number;
        Icon = icon;
        Title = title;
        Body = body ?? "";
        Bullets = bullets ?? Array.Empty<string>();
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(11, 12, 14);
    }

    public void AutoSizeHeight()
    {
        float s = Theme.ScaleOf(this);
        int padX = Theme.Si(this, 22);
        int headerH = Theme.Si(this, 30);
        int bodyGap = Theme.Si(this, 8);
        int textWidth = Math.Max(Theme.Si(this, 120), Width - padX * 2);
        using var bodyFont = Theme.MakeText(9.5f);
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        _bodyH = 0;
        if (!string.IsNullOrEmpty(Body))
        {
            var size = TextRenderer.MeasureText(Body, bodyFont, new Size(textWidth, 0), flags);
            _bodyH = size.Height;
        }
        _bulletsH = 0;
        if (Bullets.Length > 0)
        {
            int bulletGap = Theme.Si(this, 5);
            foreach (var bullet in Bullets)
            {
                var size = TextRenderer.MeasureText(bullet ?? "", bodyFont,
                    new Size(Math.Max(Theme.Si(this, 80), textWidth - Theme.Si(this, 22)), 0), flags);
                _bulletsH += size.Height + bulletGap;
            }
        }
        int bodyBlock = (_bodyH > 0 ? _bodyH + bodyGap : 0) + (_bulletsH > 0 ? _bulletsH : 0);
        Height = Theme.Si(this, 14) + headerH + Theme.Si(this, 6) + bodyBlock + Theme.Si(this, 14);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float s = Theme.ScaleOf(this);
        int padX = Theme.Si(this, 22);
        int headerH = Theme.Si(this, 30);
        int bodyGap = Theme.Si(this, 8);
        int bulletGap = Theme.Si(this, 5);
        int bulletIndent = Theme.Si(this, 18);
        int bulletTextInset = Theme.Si(this, 22);

        var rect = new RectangleF(0.5f * s, 0.5f * s, Width - 1.5f * s, Height - 1.5f * s);
        using (var fill = new LinearGradientBrush(rect,
                   Color.FromArgb(245, 26, 27, 31),
                   Color.FromArgb(245, 16, 17, 20),
                   90f))
        {
            Theme.FillRound(g, rect, 14f * s, fill);
        }
        Theme.DrawRound(g, rect, 14f * s, Color.FromArgb(130, Theme.FieldBorder), 1.1f * s);

        var circle = new RectangleF(padX, 14f * s, 26f * s, 26f * s);
        using (var gold = new LinearGradientBrush(circle, Theme.GoldLight, Theme.Gold, 90f))
        {
            g.FillEllipse(gold, circle);
        }
        using (var numFont = Theme.MakeSemibold(9.5f))
        using (var numBrush = new SolidBrush(Theme.DarkInk))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.DrawString(Number, numFont, numBrush, circle, sf);
        }

        Theme.DrawIcon(g, Icon, new RectangleF(padX + 36f * s, 18f * s, 17f * s, 17f * s), Theme.Gold, 1.8f * s);

        using (var titleFont = Theme.MakeSemibold(10.5f))
        using (var titleBrush = new SolidBrush(Theme.TextMain))
        using (var sf = new StringFormat { LineAlignment = StringAlignment.Center })
        {
            g.DrawString(Title, titleFont, titleBrush, new RectangleF(padX + 60f * s, 12f * s, Width - padX * 2 - 60f * s, headerH), sf);
        }

        int y = Theme.Si(this, 14) + headerH + Theme.Si(this, 6);
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        using var bodyFont = Theme.MakeText(9.5f);
        int textWidth = Math.Max(Theme.Si(this, 120), Width - padX * 2);

        if (!string.IsNullOrEmpty(Body))
        {
            var bodyRect = new Rectangle(padX, y, textWidth, _bodyH + 2);
            TextRenderer.DrawText(g, Body, bodyFont, bodyRect, Color.FromArgb(212, 214, 220), flags);
            y += _bodyH + bodyGap;
        }

        if (Bullets.Length > 0)
        {
            using var dot = new SolidBrush(Theme.Gold);
            foreach (var bullet in Bullets)
            {
                g.FillEllipse(dot, padX + 3f * s, y + 6f * s, 5f * s, 5f * s);
                var size = TextRenderer.MeasureText(bullet ?? "", bodyFont,
                    new Size(Math.Max(Theme.Si(this, 80), textWidth - bulletTextInset), 0), flags);
                var bulletRect = new Rectangle(padX + bulletIndent, y, Math.Max(Theme.Si(this, 80), textWidth - bulletTextInset), size.Height + 2);
                TextRenderer.DrawText(g, bullet ?? "", bodyFont, bulletRect, Color.FromArgb(212, 214, 220), flags);
                y += size.Height + bulletGap;
            }
        }
    }
}

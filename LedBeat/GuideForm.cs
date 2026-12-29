using System.Drawing.Drawing2D;
using System.Drawing.Text;
using LedBeat.Ui;

namespace LedBeat;

public sealed class GuideForm : Form
{
    private readonly Panel _scroll;
    private readonly ThemedButton _btnClose;

    public GuideForm()
    {
        Text = "Panduan LED Beat";
        ClientSize = new Size(720, 840);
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

        _scroll = new Panel
        {
            Location = new Point(20, 86),
            Size = new Size(680, 664),
            BackColor = Color.FromArgb(9, 13, 24),
            AutoScroll = true,
            BorderStyle = BorderStyle.None
        };
        Controls.Add(_scroll);

        int width = 640;
        int y = 10;
        void Add(string number, IconType icon, string title, string body, params string[] bullets)
        {
            var card = new GuideCard(number, icon, title, body, bullets)
            {
                Location = new Point(8, y),
                Size = new Size(width, 10)
            };
            card.AutoSizeHeight();
            _scroll.Controls.Add(card);
            y += card.Height + 10;
        }

        Add("1", IconType.Play, "Buka aplikasinya",
            "Klik dua kali LedBeat.exe atau shortcut LED Beat di Desktop. Kalau Windows bertanya izin Administrator saat pertama memasang layanan, klik Yes. Setelah itu, membuka LED Beat nggak perlu izin lagi. LED Beat langsung berjalan di tray — klik ikonnya di kanan bawah taskbar (atau tekan Ctrl+Alt+M) untuk membuka jendela. Kalau mau jendela langsung terbuka, matikan “Mulai diminimalkan ke tray” di ⚙ Opsi.");

        Add("2", IconType.Headphone, "Pilih sumber suara",
            "Biarkan di Audio Sistem (Loopback) supaya lampu mengikuti lagu dari Spotify, YouTube, atau pemutar musik apa pun. Pilih Mikrofon kalau ingin lampu mengikuti suara speaker di sekitar laptop.");

        Add("3", IconType.Gear, "Pilih mode",
            "Klik kotak Mode, lalu pilih salah satu:",
            "Kedip saat Beat — lampu nyala terang pas ada beat, lalu meredup pelan-pelan.",
            "Pulsa Bass — lampu terang-redup halus mengikuti kuatnya bass.",
            "Manual (Slider) — atur sendiri terang lampu lewat slider di kartu 4.");

        Add("4", IconType.Play, "Tekan Mulai",
            "Putar lagu dari aplikasi apa pun, lalu klik tombol emas ▶ Mulai. Lihat kotak LEVEL BASS bergerak dan tulisan BEAT! menyala saat beat terdeteksi. Untuk berhenti, klik ■ Berhenti — lampu kembali seperti semula.");

        Add("5", IconType.Sliders, "Atur biar pas di telinga",
            "Geser slider di kartu 3 kapan saja, bahkan saat lagu sedang berjalan:",
            "Sensitivitas — kecilkan kalau lampu kedip kecepetan, besarkan kalau kurang peka.",
            "Fade out — kecil = kedip tegas, besar = meredup lembut.",
            "Jarak min. kedip — besarkan kalau kedip terasa dobel.",
            "Kecerahan maks — atur seberapa terang lampu saat menyala.");

        Add("6", IconType.Save, "Simpan preset favorit",
            "Sudah ketemu setelan yang paling pas? Klik Simpan di samping tulisan Preset, kasih nama (misalnya “Lagu Santai”), lalu klik Simpan. Besok tinggal pilih preset itu dan tekan Mulai. LED Beat juga otomatis mengingat pengaturan terakhir.");

        Add("7", IconType.Touch, "Kontrol manual tanpa lagu",
            "Geser slider Terang manual (0–100%) atau klik tombol Mati / Redup / Terang di kartu 4. Lampu langsung berubah, nggak perlu klik Mulai.");

        Add("8", IconType.Info, "Kalau lampu nggak nyala",
            "Coba cek satu per satu:",
            "Pastikan lagu benar-benar berbunyi dan volume tidak 0.",
            "Pastikan Sumber Audio = Audio Sistem (Loopback) sesuai speaker/headphone.",
            "Klik tombol ↻ di kanan kotak audio, lalu pilih perangkatnya lagi.",
            "Coba tombol Tes Lampu — kalau lampu berkedip, berarti lampu sehat.",
            "Naikkan Sensitivitas atau pakai lagu yang bass/drumnya jelas.");

        Add("9", IconType.Check, "Aman dipakai",
            "Saat kamu klik Berhenti atau menutup aplikasi, lampu keyboard otomatis dikembalikan ke keadaan semula. Tombol Fn+F9 bawaan laptop juga tetap bisa dipakai kapan saja.");

        Add("10", IconType.Sliders, "Opsi, hotkey & menu tray",
            "Klik tombol ⚙ di kanan atas untuk membuka Opsi LED Beat:",
            "Mulai diminimalkan ke tray — jendela tidak muncul saat dibuka, aplikasi langsung jalan di tray.",
            "Mulai otomatis saat LED Beat dibuka — mode Kedip/Pulsa langsung mendengarkan audio.",
            "Jeda saat layar terkunci / mati / sleep — lampu dipulihkan, lalu lanjut sendiri saat aktif lagi.",
            "Auto-off saat audio diam — pilihan Nonaktif / 1 / 3 / 5 / 10 / 30 menit.",
            "Hotkey global — Ctrl+Alt+L Mulai/Berhenti, Ctrl+Alt+1/2/3 Kedip/Pulsa/Manual, Ctrl+Alt+M tampil/sembunyi.",
            "Klik kanan ikon tray untuk menu cepat: Buka, Mulai/Berhenti, Mode, Cek Update, Opsi…, Keluar.");

        _scroll.AutoScrollMinSize = new Size(0, y + 6);

        var lblTip = new Label
        {
            Text = "Tips: buka panduan ini kapan saja lewat tombol Panduan di jendela utama.",
            Font = Theme.MakeText(8.5f),
            ForeColor = Theme.TextDim,
            BackColor = Color.Transparent,
            Location = new Point(24, 770),
            Size = new Size(490, 22)
        };
        Controls.Add(lblTip);

        _btnClose = new ThemedButton
        {
            Text = "Mengerti, tutup",
            Style = ButtonStyle.Primary,
            Location = new Point(528, 762),
            Size = new Size(172, 40),
            Font = Theme.MakeSemibold(9.5f)
        };
        _btnClose.Click += (_, _) => Close();
        Controls.Add(_btnClose);
        WindowChrome.ApplyDarkTitleBar(this);
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Close();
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

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using var titleFont = new Font(Theme.FontDisplay, 23f, FontStyle.Italic);
        using var titleBrush = new LinearGradientBrush(new RectangleF(22, 14, 360, 40),
            Color.FromArgb(255, 255, 255), Color.FromArgb(245, 200, 105), 0f);
        g.DrawString("Panduan LED Beat", titleFont, titleBrush, 22f, 14f);

        using var subFont = Theme.MakeText(9.5f);
        using var subBrush = new SolidBrush(Theme.TextDim);
        g.DrawString("Cara pakai lampu keyboard mengikuti lagu — langkah demi langkah, gampang diikuti.", subFont, subBrush, 25f, 56f);
    }
}

public sealed class GuideCard : Control
{
    public string Number { get; }
    public IconType Icon { get; }
    public string Title { get; }
    public string Body { get; }
    public string[] Bullets { get; }

    private const int PadX = 22;
    private const int HeaderH = 30;
    private const int BodyGap = 8;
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
        BackColor = Color.FromArgb(9, 13, 24);
    }

    public void AutoSizeHeight()
    {
        int textWidth = Math.Max(120, Width - PadX * 2);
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
            foreach (var bullet in Bullets)
            {
                var size = TextRenderer.MeasureText(bullet ?? "", bodyFont,
                    new Size(Math.Max(80, textWidth - 22), 0), flags);
                _bulletsH += size.Height + 5;
            }
        }
        int bodyBlock = (_bodyH > 0 ? _bodyH + BodyGap : 0) + (_bulletsH > 0 ? _bulletsH : 0);
        Height = 14 + HeaderH + 6 + bodyBlock + 14;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var fill = new LinearGradientBrush(rect,
                   Color.FromArgb(235, 22, 30, 48),
                   Color.FromArgb(235, 10, 14, 26),
                   90f))
        {
            Theme.FillRound(g, rect, 14f, fill);
        }
        Theme.DrawRound(g, rect, 14f, Color.FromArgb(90, 246, 198, 96), 1.1f);

        var circle = new RectangleF(PadX, 14f, 26f, 26f);
        using (var gold = new LinearGradientBrush(circle,
                   Color.FromArgb(255, 226, 150), Color.FromArgb(228, 170, 58), 90f))
        {
            g.FillEllipse(gold, circle);
        }
        using (var numFont = Theme.MakeSemibold(9.5f))
        using (var numBrush = new SolidBrush(Theme.DarkInk))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.DrawString(Number, numFont, numBrush, circle, sf);
        }

        Theme.DrawIcon(g, Icon, new RectangleF(PadX + 36f, 18f, 17f, 17f), Theme.Gold, 1.8f);

        using (var titleFont = Theme.MakeSemibold(10.5f))
        using (var titleBrush = new SolidBrush(Theme.TextMain))
        using (var sf = new StringFormat { LineAlignment = StringAlignment.Center })
        {
            g.DrawString(Title, titleFont, titleBrush, new RectangleF(PadX + 60f, 12f, Width - PadX * 2 - 60f, HeaderH), sf);
        }

        int y = 14 + HeaderH + 6;
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        using var bodyFont = Theme.MakeText(9.5f);
        int textWidth = Math.Max(120, Width - PadX * 2);

        if (!string.IsNullOrEmpty(Body))
        {
            var bodyRect = new Rectangle(PadX, y, textWidth, _bodyH + 2);
            TextRenderer.DrawText(g, Body, bodyFont, bodyRect, Color.FromArgb(206, 216, 230), flags);
            y += _bodyH + BodyGap;
        }

        if (Bullets.Length > 0)
        {
            using var dot = new SolidBrush(Theme.Gold);
            foreach (var bullet in Bullets)
            {
                g.FillEllipse(dot, PadX + 3f, y + 6f, 5f, 5f);
                var size = TextRenderer.MeasureText(bullet ?? "", bodyFont,
                    new Size(Math.Max(80, textWidth - 22), 0), flags);
                var bulletRect = new Rectangle(PadX + 18, y, Math.Max(80, textWidth - 22), size.Height + 2);
                TextRenderer.DrawText(g, bullet ?? "", bodyFont, bulletRect, Color.FromArgb(206, 216, 230), flags);
                y += size.Height + 5;
            }
        }
    }
}

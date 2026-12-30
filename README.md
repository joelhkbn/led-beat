# LED Beat — Lampu Keyboard Mengikuti Irama Lagu

Aplikasi Windows untuk mengontrol backlight keyboard laptop **ADVAN 1701 (Work Plus)** ber-EC **ITE IT5570E**: lampu berkedip mengikuti irama lagu, berdenyut mengikuti bass, atau diatur manual. Sejak **v1.1.0** LED Beat memakai layanan `LedBeatEcService`, jadi setelah dipasang sekali aplikasi bisa dipakai **tanpa UAC**.

> **Dibuat oleh [Joel Hukubun](https://github.com/joelhkbn)** · MIT · Windows 11 · .NET 7 · WinForms · NAudio · PawnIO
>
> **Unduh:** [github.com/joelhkbn/led-beat/releases](https://github.com/joelhkbn/led-beat/releases)
>
> **Code signing policy:** [docs/code-signing-policy.md](docs/code-signing-policy.md) · **Privasi:** [PRIVACY.md](PRIVACY.md)

![Tampilan LED Beat](docs/screenshot.png)

## Fitur

- **Tiga mode**: Blink (kedip saat beat, fade halus), Pulse (pulsa mengikuti bass), dan Manual (slider 0–100% + tombol Mati / Redup / Terang).
- **Audio fleksibel**: WASAPI loopback (suara sistem) atau mikrofon, buffer 20 ms, deteksi beat FFT spectral flux 35–170 Hz.
- **Tanpa UAC setelah pasang sekali**: layanan `LedBeatEcService` (LocalSystem, start otomatis) mengakses EC lewat PawnIO; GUI non-admin tersambung lewat named pipe `LedBeat.Ec.v1`. Pasang lewat dialog saat pertama membuka aplikasi atau `LedBeat.exe --install-service`.
- **Update otomatis**: LED Beat mengecek rilis terbaru di GitHub saat dibuka (dan tiap 6 jam). Kalau ada versi baru, tombol **↻** amber muncul di kanan atas + notifikasi tray; klik tombol itu (atau menu **⋯ → Cek update**) lalu **Perbarui Sekarang** untuk mengunduh, mengganti file, dan membuka ulang aplikasi otomatis tanpa download/install manual.
- **Pintar & hemat**: **mulai diminimalkan ke tray**, **mulai otomatis saat dibuka**, **hotkey global** (`Ctrl+Alt+L` Mulai/Berhenti, `Ctrl+Alt+1/2/3` mode, `Ctrl+Alt+M` tampil/sembunyi), **auto-off** saat audio diam, dan **jeda otomatis** saat layar terkunci/mati/laptop sleep lalu lanjut lagi sendiri.
- **Tajam di semua DPI**: seluruh layout, font, ikon, slider, dialog, dan visualizer mengikuti skala DPI Windows (diuji simulasi 125%–200%); saat layar tidak cukup tinggi, visualizer otomatis mengecil agar tombol dan status tetap terlihat.
- **Lengkap & aman**: preset + pengaturan otomatis (`%APPDATA%\LedBeat\settings.json`), **Pengaturan lanjutan** dan **Kontrol manual** yang bisa dibuka-tutup (jendela menyesuaikan tinggi), **Autostart**, **Panduan** 10 kartu dan **Info EC** lewat menu **⋯**, tombol **Opsi** (gear) untuk mulai diminimalkan/mulai otomatis/auto-off/hotkey, **minimize ke tray** dengan menu cepat (Mulai/Berhenti, Mode, Cek Update, Opsi, Keluar), jendela **borderless** ringkas **660×612** bertema charcoal gelap + aksen amber dengan title bar kustom (gear, ⋯, minimize/maximize/close di kanan atas), **visualizer spektrum bercahaya**, slider metalik dengan tick skala presisi, bisa digeser dari header, di-resize mulus dari tepi/sudut, dan di-maximize dengan layout responsif; dialog Opsi/Panduan memakai title bar gelap, **Tes Lampu**, dan state `GPCRA1`/`DCR1` dikembalikan saat berhenti atau aplikasi ditutup.

## Cara pakai

1. Pastikan **PawnIO** (https://pawnio.eu) dan **.NET 7 Desktop Runtime** sudah terpasang.
2. Buka `LedBeat.exe`. Di PC baru, klik **Yes** saat dialog **Pasang Layanan** muncul, lalu setujui UAC **sekali**; setelah itu tidak ada UAC lagi (status hijau memuat `• via layanan`). LED Beat langsung berjalan di tray — klik ikonnya di kanan bawah taskbar (atau tekan `Ctrl+Alt+M`) untuk membuka jendela.
3. Biarkan **Sumber Audio** di *Audio Sistem (Loopback)*, pilih mode (misalnya **Blink**), putar lagu, lalu klik **▶ Mulai**.
4. Klik **■ Berhenti** untuk mengembalikan lampu. Buka **› Pengaturan lanjutan** untuk Fade out, Jarak min., Saat diam, dan toggle **Autostart**; buka **› Kontrol manual** untuk mengatur terang langsung lewat slider atau tombol Mati / Redup / Terang. Tombol **⚙ (Opsi)** mengatur mulai diminimalkan ke tray, mulai otomatis saat dibuka, auto-off saat audio diam, jeda saat layar terkunci/mati/sleep, dan hotkey global. Menu **⋯** berisi Cek update, **Panduan** lengkap di dalam aplikasi, dan **Info EC**. Jendela tampil borderless bertema charcoal + amber: geser dari header untuk memindahkan jendela, tarik tepi/sudut untuk resize, atau klik tombol maximize/restore di kanan atas — kartu, slider, dan tombol menyesuaikan otomatis. Tombol minimize (**—**) menyembunyikan jendela ke tray — klik ikon LED Beat di tray untuk membukanya lagi (klik kanan untuk menu cepat). Membuka `LedBeat.exe` lagi saat aplikasi sudah berjalan akan memunculkan jendela yang ada, bukan membuat dua instance.

Perintah CLI: `--install-service`, `--uninstall-service`, `--diag`, `--test-blink`, `--selftest`, `--audio-test`, `--check-update`, `--preview`, `--help`. `--diag` dan `--test-blink` otomatis memakai layanan sehingga tidak perlu UAC. Menu **⋯** di kanan atas berisi **Cek update**, **Panduan**, dan **Info EC**; tombol **↻** amber muncul di kanan atas saat update tersedia.

## Riset keluarga ADVAN Work Plus ber-backlight

- **Tidak ada driver backlight terpisah atau Control Center resmi** untuk model Work Plus mana pun; lampu putih 2 tingkat dikendalikan firmware EC lewat tombol **Fn+F9**.
- **Workplus 1701** (Ryzen 5 6600H / Ryzen 7 7735HS / Intel i5-1235U; board IP3 ARN39-140H-YD): **terverifikasi** pada unit Ryzen 5 6600H dengan EC **ITE IT5570E** (register `GPCRA1`/`DCR1`). Varian Ryzen 7 7735HS dan Intel i5-1235U belum diuji.
- **Workplus Air** (Ryzen 5 7535HS), **Workplus Heritage** (Ryzen 5 7535HS / Ryzen 7 255; board `SU ARN79C/AKN79C-140P-IMR`), **Workplus AI** (Ryzen 7 255; board `SU AKN79C-140P-IMR`): paket driver resminya hanya berisi driver hardware — tidak ada Control Center, hotkey, driver backlight, atau driver ITE EC. Chip EC board-board ini belum terverifikasi, jadi **belum diklaim kompatibel**.
- LED Beat hanya mau mengontrol chip yang cocok (`ITE IT5570`, ID `0x55 0x70`); chip lain ditolak dengan aman.

## Keamanan & verifikasi unduhan

- Unduh **`LedBeat.exe`** hanya dari halaman [GitHub Releases resmi](https://github.com/joelhkbn/led-beat/releases). Jangan jalankan file dari mirror atau grup chat yang tidak dikenal.
- Setiap rilis mencantumkan **ukuran dan SHA-256**; verifikasi di PowerShell:
  ```powershell
  Get-FileHash .\LedBeat.exe -Algorithm SHA256
  ```
- Aplikasi berjalan **tanpa hak admin** (`asInvoker`); layanan EC hanya dipasang sekali setelah kamu menyetujui dialog **Pasang Layanan** dan UAC. LED Beat tidak mengumpulkan data pribadi—lihat [PRIVACY.md](PRIVACY.md).
- Selama rilis belum ditandatangani secara digital, Windows SmartScreen dapat menampilkan **"Windows protected your PC" / Unknown publisher**. Itu peringatan reputasi untuk aplikasi baru tanpa sertifikat, bukan deteksi virus (Windows Defender memindai `LedBeat.exe` v1.4.1: **no threats**). Kebijakan penandatanganan resmi ada di [docs/code-signing-policy.md](docs/code-signing-policy.md).

## Build & lisensi

```powershell
dotnet build LedBeat\LedBeat.csproj -c Release
dotnet publish LedBeat\LedBeat.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist
dotnet run --project LedBeat.Tests -c Release
```

Prasyarat: .NET SDK 7.0, paket NuGet NAudio 2.2.1 / System.ServiceProcess.ServiceController 7.0.0 / System.IO.Pipes.AccessControl 5.0.0, serta PawnIO. Ikon aplikasi memakai glyph Lucide `audio-lines` (ISC) yang dirender lewat `tools/make-icon.ps1`. Kode aplikasi berlisensi MIT © 2026 **Joel Hukubun**; detail komponen pihak ketiga ada di [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

# LED Beat

LED Beat adalah aplikasi Windows yang membuat lampu keyboard laptop **ADVAN 1701 (Work Plus)** mengikuti irama lagu. Lampu bisa berkedip mengikuti beat, berdenyut mengikuti bass, atau diatur manual.

Untuk siapa: pemilik laptop ADVAN Work Plus 1701 dengan EC **ITE IT5570E** di Windows 11. LED Beat hanya mau mengontrol chip yang cocok; chip lain ditolak dengan aman.

**Unduh:** [GitHub Releases resmi](https://github.com/joelhkbn/led-beat/releases/latest) — `LedBeat.exe` (versi terbaru 1.4.1) dan `LedBeat.exe.sha256`. Hanya unduh dari halaman resmi ini.

![Tampilan LED Beat](docs/screenshot.png)

## Sebelum mulai

Pasang dulu:

- **PawnIO** — https://pawnio.eu
- **.NET 7 Desktop Runtime**

## Cara pakai

1. Unduh `LedBeat.exe` dari GitHub Releases.
2. Buka `LedBeat.exe`. Di PC baru, klik **Yes** saat dialog **Pasang Layanan** muncul, lalu setujui UAC **sekali**. Setelah itu tidak ada UAC lagi.
3. Aplikasi berjalan di tray. Klik ikon LED Beat di kanan bawah taskbar (atau tekan `Ctrl+Alt+M`) untuk membuka jendela.
4. Biarkan **Sumber Audio** di *Audio Sistem (Loopback)*, pilih mode **Blink**, **Pulse**, atau **Manual**, lalu putar lagu dan klik **▶ Mulai**.
5. Klik **■ Berhenti** untuk mengembalikan lampu.

## Keamanan dan kompatibilitas

- **Hanya terverifikasi** di ADVAN Workplus 1701 (Ryzen 5 6600H) dengan EC ITE IT5570E. Varian Ryzen 7 7735HS dan Intel i5-1235U belum diuji.
- Workplus Air, Heritage, dan AI **belum diklaim kompatibel** (chip EC belum terverifikasi).
- Selama rilis belum ditandatangani digital, Windows SmartScreen bisa menampilkan "Windows protected your PC" / Unknown publisher. Itu peringatan karena aplikasi baru belum punya sertifikat, bukan deteksi virus (Windows Defender memindai `LedBeat.exe` v1.4.1: no threats).
- Verifikasi SHA-256 di PowerShell: `Get-FileHash .\LedBeat.exe -Algorithm SHA256`.
- Aplikasi berjalan tanpa hak admin (`asInvoker`); layanan EC dipasang sekali setelah kamu setuju. LED Beat tidak mengumpulkan data pribadi — lihat [PRIVACY.md](PRIVACY.md).
- Kebijakan tanda tangan: [docs/code-signing-policy.md](docs/code-signing-policy.md).

<details>
<summary>Fitur lengkap, riset ADVAN Work Plus, CLI, build, dan lisensi</summary>

### Fitur

- Tiga mode: **Blink** (kedip saat beat, fade halus), **Pulse** (pulsa mengikuti bass), **Manual** (slider 0–100% + tombol Mati / Redup / Terang).
- Audio: WASAPI loopback (suara sistem) atau mikrofon, buffer 20 ms, deteksi beat FFT spectral flux 35–170 Hz.
- Layanan `LedBeatEcService` (LocalSystem, start otomatis) mengakses EC lewat PawnIO; GUI non-admin tersambung lewat named pipe `LedBeat.Ec.v1`. Pasang lewat dialog saat pertama membuka aplikasi atau `LedBeat.exe --install-service`.
- Update otomatis: cek rilis terbaru saat dibuka dan tiap 6 jam; tombol **↻** amber muncul kalau ada versi baru; unduh, ganti file, dan buka ulang aplikasi.
- Mulai diminimalkan ke tray, mulai otomatis saat dibuka, hotkey global (`Ctrl+Alt+L` Mulai/Berhenti, `Ctrl+Alt+1/2/3` mode, `Ctrl+Alt+M` tampil/sembunyi), auto-off saat audio diam, jeda saat layar terkunci/mati/sleep.
- DPI 125%–200%; preset + pengaturan di `%APPDATA%\LedBeat\settings.json`; menu **⋯** berisi Cek update, Panduan, Info EC; tombol **⚙** untuk opsi; minimize ke tray; jendela borderless 660×612; visualizer spektrum; tombol **Tes Lampu**; state `GPCRA1`/`DCR1` dikembalikan saat berhenti atau aplikasi ditutup.

### Riset keluarga ADVAN Work Plus ber-backlight

- Tidak ada driver backlight terpisah atau Control Center resmi untuk model Work Plus; lampu putih 2 tingkat dikendalikan firmware EC lewat tombol **Fn+F9**.
- **Workplus 1701** (Ryzen 5 6600H / Ryzen 7 7735HS / Intel i5-1235U; board IP3 ARN39-140H-YD): terverifikasi pada unit Ryzen 5 6600H dengan EC ITE IT5570E (register `GPCRA1`/`DCR1`). Varian lain belum diuji.
- **Workplus Air**, **Heritage**, **AI**: paket driver resminya tidak berisi Control Center, hotkey, driver backlight, atau driver ITE EC. Chip EC board-board ini belum terverifikasi.
- LED Beat hanya mau mengontrol chip yang cocok (`ITE IT5570`, ID `0x55 0x70`).

### CLI

`--install-service`, `--uninstall-service`, `--diag`, `--test-blink`, `--selftest`, `--audio-test`, `--check-update`, `--preview`, `--help`. `--diag` dan `--test-blink` otomatis memakai layanan sehingga tidak perlu UAC.

### Build

```powershell
dotnet build LedBeat\LedBeat.csproj -c Release
dotnet publish LedBeat\LedBeat.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist
dotnet run --project LedBeat.Tests -c Release
```

Prasyarat: .NET SDK 7.0, paket NuGet NAudio 2.2.1 / System.ServiceProcess.ServiceController 7.0.0 / System.IO.Pipes.AccessControl 5.0.0, serta PawnIO.

### Lisensi dan kredit

Kode aplikasi berlisensi MIT © 2026 **Joel Hukubun** (lihat `LICENSE`). Ikon aplikasi memakai glyph Lucide `audio-lines` (ISC) yang dirender lewat `tools/make-icon.ps1`. Detail komponen pihak ketiga ada di [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

</details>

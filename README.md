# LED Beat — Lampu Keyboard Mengikuti Irama Lagu

Aplikasi Windows untuk mengontrol **backlight keyboard bawaan laptop ADVAN 1701 (Work Plus)** — laptop dengan Embedded Controller **ITE IT5570E** — supaya lampu keyboard bisa berkedip halus mengikuti irama lagu, berdenyut mengikuti bass, atau diatur manual lewat slider.

> **Dibuat oleh [Joel Hukubun](https://github.com/joelhkbn)** · Windows 11 · .NET 7 · C# WinForms · NAudio · PawnIO
>
> **Unduh versi terbaru:** [github.com/joelhkbn/led-beat/releases](https://github.com/joelhkbn/led-beat/releases)

![Tampilan LED Beat](docs/screenshot.png)

---

## Cerita di balik LED Beat

Semua berawal dari satu tombol kecil di keyboard: **Fn+F9**. Tombol itu mengatur backlight putih keyboard ADVAN Work Plus 1701 dalam tiga level bawaan (mati / redup / terang). Pertanyaannya sederhana: *bisakah lampu ini dibuat menyala redup-terang dengan halus mengikuti lagu?*

Jalan untuk menjawabnya ternyata cukup panjang, dan hampir semuanya harus dicari sendiri karena tidak ada dokumentasi publik untuk board ini:

1. **Membedah ACPI & DSDT.** Dump tabel ACPI lewat PowerShell, dekompilasi DSDT dengan `iasl`, dan menemukan field `KBLT` di OperationRegion `ERAX` (`0xFE0B0400`) yang dipakai tombol Fn+F9 untuk mencatat level backlight.
2. **Menemukan pengendali sebenarnya.** Ternyata menulis `KBLT` di EC RAM (`0x0409`) tidak mengubah LED fisik sama sekali — itu hanya mirror status. Dari DSDT, datasheet IT5570, dan modul komunitas Clevo/IT5570, diketahui bahwa LED keyboard digerakkan oleh **PWM hardware channel 1** di register `DCR1` (`0x1803`), dengan syarat pin GPA1 dimultiplex ke fungsi PWM1 lewat `GPCRA1` (`0x1611`) dan clock PWM aktif di `ZTIER` (`0x1823`).
3. **Mendapat akses ke Super I/O EC.** EC ITE diakses lewat port indirect `0x4E/0x4F` (dan `0x2E/0x2F`). Supaya aman dan tidak perlu driver kernel buatan sendiri, dipakai modul **`LpcIO.bin` milik PawnIO** (signed, open source) lewat `PawnIOLib.dll` yang sudah terpasang di laptop.
4. **Verifikasi di perangkat.** Setelah probe membaca chip ID `0x55 0x70` (ITE IT5570 rev `0x02`) dan menemukan `GPCRA1=0x40` saat LED mati, menulis `GPCRA1=0x00` + `DCR1=0xB8` langsung menyalakan LED; `DCR1=0x5C` meredupkannya, `DCR1=0x00` mematikannya. PWM hardware-nya kontinu `0x00–0xB8`, jadi terang lampu bisa diatur jauh lebih halus daripada tiga level bawaan.
5. **Membangun aplikasi pertama.** Dibuat aplikasi C# WinForms .NET 7 `LedBeat` dengan kontrol EC via PawnIO, tangkapan audio WASAPI loopback/mikrofon, dan tiga mode: Kedip saat Beat, Pulsa Bass, serta Manual dengan slider.
6. **Iterasi dari feedback.** Versi pertama kedipannya terasa kasar dan meleset dari beat. Audio capture diganti ke buffer **20 ms**, detektor beat ditulis ulang memakai **FFT spectral flux** di band 35–170 Hz dengan hop ~5 ms, lalu kedipan diberi **fade out** (kurva smoothstep) supaya tidak lagi on/off kaku. Mode Pulsa Bass memakai envelope follower fast-attack / slow-release.
7. **Penyempurnaan UI & preset.** Tampilan dirombak menjadi tema navy–gold dengan kartu kaca, ikon vektor, slider dan dropdown custom, font **Segoe UI Variable**, visualizer bertingkat, plus fitur **Simpan / Hapus Preset** dan penyimpanan otomatis pengaturan terakhir di `%APPDATA%\LedBeat\settings.json`. Nama kreator ditampilkan di footer aplikasi.
8. **QA & rilis.** Semua pengujian dijalankan sebelum rilis: unit test detektor beat dengan sinyal sintetis, uji tangkapan audio loopback low-latency, uji interaksi slider + autosave preset, uji hardware `--diag` dan `--test-blink` di EC asli, serta uji tampilan UI. Setelah itu source dan build `LedBeat.exe` dirilis di GitHub.

### Angka pengerjaan (snapshot 29 Des 2026, 16:53 WITA)

| Metrik | Nilai |
|---|---|
| Mulai – snapshot | 29 Des 2026 15:37 WITA → 16:53 WITA (**± 1 jam 16 menit**) |
| Model | DeepSeek V4.1 Flash 1214 ADS (reasoning max) via Capy, 221 turn + 1 turn tambahan model `openai/gpt-5.6-luna` |
| Total token | **44.920.594 token** (222 turn) |
| Rincian token | `uncached_input` 633.843 · `cache_read` 43.965.440 · `output` 321.311 · `reasoning` 167.764 |
| Biaya tercatat | **$0,00** (rute `no_charge` di lingkungan Capy saat pengerjaan) |

Angka di atas diambil langsung dari metadata usage thread Capy saat rilis disusun; nilai akhir bisa sedikit bertambah setelah rilis dibuat.

---

## Fitur

- **Sumber audio fleksibel** — WASAPI loopback (menangkap suara sistem dari Spotify/YouTube/browser/player apa pun) atau mikrofon, buffer **20 ms** agar respons cepat.
- **Deteksi beat akurat** — FFT 1024 titik, spectral flux band 35–170 Hz, hop ~5 ms, threshold adaptif, rising-edge detection, dan jarak minimum antar kedip.
- **Tiga mode**:
  1. **Kedip saat Beat (Blink)** — lampu menyala saat bass/beat lalu memudar halus (fade out smoothstep 60–600 ms) ke state diam (Mati `0x00` atau Redup `0x5C`).
  2. **Pulsa Bass (Pulse)** — terang lampu mengikuti kekuatan bass secara kontinu dengan attack cepat dan release halus.
  3. **Manual (Slider)** — slider 0–100% (`0x00–0xB8`) real-time + tombol cepat **Mati / Redup / Terang** (tombol aktif ikut ter-highlight).
- **Preset & pengaturan tersimpan** — tombol **Simpan / Hapus** untuk menyimpan kombinasi mode, sensitivitas, fade, jarak minimum, kecerahan, dan slider manual. Pengaturan terakhir (termasuk perangkat audio dan preset terakhir) otomatis disimpan ke `%APPDATA%\LedBeat\settings.json` dan dipulihkan saat aplikasi dibuka lagi.
- **Visualizer** — meter level bass bertingkat, indikator "BEAT!" dengan orb menyala, dan label MANUAL di mode manual.
- **Tes & diagnosa** — tombol **Tes Lampu** (pola off → redup → terang → kedip 5× → dipulihkan), **Info EC** (menampilkan register), serta mode CLI `--diag`, `--test-blink`, `--selftest`, `--audio-test`.
- **Aman** — saat **Berhenti** atau aplikasi ditutup, `GPCRA1` dan `DCR1` dikembalikan ke nilai awal yang ditangkap saat mulai.

---

## Cara Menggunakan LED Beat (Panduan Lengkap)

Panduan ini dibuat sesederhana mungkin supaya mudah diikuti, bahkan kalau baru pertama kali memakai aplikasi seperti ini. Ikuti langkahnya sesuai urutan nomor, ya.

### Kalau mau cepat: 5 langkah singkat

1. Buka **LedBeat.exe**, lalu klik **Yes** saat Windows bertanya izin Administrator.
2. Biarkan **Sumber Audio** di pilihan *Audio Sistem (Loopback)*.
3. Pilih mode **Kedip saat Beat (Blink)**.
4. Putar lagu dari Spotify/YouTube/MP3, lalu klik tombol emas **▶ Mulai**.
5. Kalau sudah selesai, klik **■ Berhenti**. Lampu keyboard kembali seperti semula.

Sisanya di bawah ini menjelaskan setiap tombol dan slider supaya kamu bisa mengatur lampu sesuai selera.

### Kamus istilah sederhana

| Istilah | Artinya |
|---|---|
| **Backlight** | Lampu di bawah tombol-tombol keyboard. |
| **Beat** | Pukulan irama lagu, biasanya dari drum atau bass. |
| **Bass** | Suara lagu yang nadanya rendah dan biasanya bergetar di dada (misalnya suara drum bass). |
| **Loopback** | Cara aplikasi "mendengar" suara yang sedang keluar dari laptop, tanpa perlu memakai mikrofon. Jadi lagu dari Spotify, YouTube, atau pemutar musik apa pun bisa terbaca. |
| **Mikrofon** | Aplikasi mendengarkan suara di sekitar laptop (misalnya suara speaker eksternal). |
| **Fade** | Lampu meredup perlahan-lahan, tidak langsung mati mendadak. |
| **Preset** | Kumpulan pengaturan yang disimpan dengan nama tertentu, supaya bisa dipakai lagi kapan-kapan. |
| **EC (Embedded Controller)** | Chip kecil di dalam laptop yang mengatur banyak hal, termasuk lampu keyboard. |
| **PawnIO** | Program pendukung yang dipasang di Windows agar LED Beat diizinkan berbicara dengan chip EC dengan aman. |
| **UAC** | Kotak pertanyaan keamanan Windows: "Apakah kamu mengizinkan aplikasi ini?" |

### Sebelum mulai: siapkan 3 hal ini

1. **Laptop ADVAN 1701 Work Plus** dengan lampu keyboard yang berfungsi. Coba tekan **Fn+F9** dulu: kalau lampu keyboard berubah terang/redup/mati, berarti lampunya sehat.
2. **PawnIO sudah terpasang.** Cek di folder `C:\Program Files\PawnIO\` harus ada file `PawnIOLib.dll`. Kalau belum ada, unduh dan pasang dari https://pawnio.eu, lalu restart laptop kalau diminta.
3. **.NET 7 Desktop Runtime sudah terpasang.** Kalau saat membuka aplikasi muncul pesan dari Windows yang meminta .NET, unduh *“.NET Desktop Runtime 7”* dari situs resmi Microsoft, lalu pasang.
4. **File `LedBeat.exe` sudah ada.** Bisa diunduh dari halaman [Releases](https://github.com/joelhkbn/led-beat/releases), atau kalau kamu punya folder proyeknya, ada di `D:\ChatGPT\led-keyboard-workplus\dist\LedBeat.exe`. Di Desktop juga ada shortcut bernama **LED Beat**.

### Langkah 1 — Buka aplikasinya

1. Klik dua kali **LedBeat.exe** (atau shortcut **LED Beat** di Desktop).
2. Akan muncul kotak **User Account Control** dari Windows. Klik **Yes**.
   - Kenapa diminta izin? Karena LED Beat perlu berbicara langsung dengan chip EC yang mengatur lampu keyboard. Tanpa izin ini, aplikasi tidak bisa mengubah lampu.
   - Kalau kamu klik **No**, aplikasi akan menutup sendiri. Itu normal.
3. Tunggu beberapa detik sampai jendela LED Beat terbuka.
4. Lihat tulisan hijau di bagian atas. Kalau tulisannya seperti ini, artinya sudah siap:
   `EC terdeteksi: ITE IT5570 rev 0x02 (port 0x4E) • KBLT=0x00 GPCRA1=0x40 DCR1=0xB8 ...`
   - Kalau tulisannya merah **“EC tidak tersedia”**, lihat bagian [Kalau ada masalah](#kalau-ada-masalah-troubleshooting) di bawah.

### Langkah 2 — Pilih sumber suara (kartu "1. Sumber Audio")

Bagian ini menentukan suara apa yang didengar aplikasi.

- **Audio Sistem (Loopback) — [nama speaker/headphone]** → pilih ini kalau ingin lampu mengikuti lagu yang diputar di laptop. Pilihan ini menangkap semua suara yang keluar dari laptop: Spotify, YouTube, file MP3, video, game, dan sebagainya.
- **Mikrofon — [nama mikrofon]** → pilih ini kalau ingin lampu mengikuti suara di sekitar laptop, misalnya speaker eksternal atau suara orang.

Cara menggantinya: klik kotak pilihan tersebut, lalu pilih salah satu dari daftar yang muncul.

Kalau kamu mencolok/melepas headphone atau speaker saat aplikasi terbuka, klik tombol bulat kecil bergambar panah melingkar (**↻**) di sebelah kanan kotak audio supaya daftar perangkat diperbarui.

> Tips: kalau ragu, biarkan saja di pilihan *Audio Sistem (Loopback)*. Itu pilihan yang paling sering dipakai.

### Langkah 3 — Pilih mode (kartu "2. Mode")

Ada tiga mode. Klik kotak **Mode:** untuk mengganti mode.

1. **Kedip saat Beat (Blink)** — paling seru untuk lagu. Setiap kali ada beat/bass, lampu menyala terang lalu meredup pelan-pelan (fade) sampai kembali ke keadaan diam.
2. **Pulsa Bass (Pulse)** — lampu menyala redup-terang terus-menerus mengikuti kuat-lemahnya bass. Gerakannya halus, seperti lampu yang "bernapas".
3. **Manual (Slider)** — lampu tidak mengikuti lagu, tetapi diatur langsung olehmu lewat slider di kartu **4. Kontrol Manual**.

Di bawah kotak Mode ada pilihan **Saat tidak ada beat:** (khusus mode Kedip saat Beat):

- **Mati (0x00)** → lampu mati kalau tidak ada beat.
- **Redup (0x5C)** → lampu tetap redup kalau tidak ada beat, lalu terang saat ada beat.

### Langkah 4 — Atur slider sesuai selera (kartu "3. Pengaturan Beat / Pulsa")

Kamu bisa menggeser slider ini **sebelum** atau **saat** lagu sedang berjalan. Perubahannya langsung terasa.

- **Sensitivitas** — seberapa mudah aplikasi mendeteksi beat.
  - Kalau lampu terlalu sering berkedip padahal tidak ada beat (misalnya ikut berkedip saat penyanyi bernyanyi), **kecilkan** nilainya.
  - Kalau lampu sering melewatkan beat, **besarkan** nilainya.
  - Nilai awal yang enak: sekitar **1.8×–2.5×**.
- **Fade out (pudar)** — berapa lama lampu meredup setelah beat.
  - Kecil (misalnya **100 ms**) → kedip cepat dan tegas.
  - Besar (misalnya **400–600 ms**) → meredup pelan dan lembut.
  - Nilai awal: **250 ms**.
- **Jarak min. kedip** — jarak waktu minimum antar kedipan.
  - Kalau kedipan terasa terlalu rapat/double, **besarkan** nilainya (misalnya 180–250 ms).
  - Kalau ingin lampu lebih responsif di lagu cepat, **kecilkan** (misalnya 100–120 ms).
- **Kecerahan maks** — seberapa terang lampu saat menyala.
  - Geser ke kanan untuk lebih terang. Kalau terlalu silau di malam hari, kecilkan.

### Langkah 5 — Mulai dan berhenti

1. Putar lagu dari aplikasi apa pun (Spotify, YouTube, pemutar musik, atau video).
2. Pastikan volume lagu terdengar (tidak di-mute).
3. Klik tombol emas **▶ Mulai** di bagian bawah.
4. Perhatikan kotak visualizer di bawah kartu: ada tulisan **LEVEL BASS**, meter bertingkat, dan bulatan **BEAT!** yang menyala saat beat terdeteksi. Itu tanda aplikasi sedang mendengarkan lagu.
5. Untuk berhenti, klik tombol **■ Berhenti**. Lampu keyboard akan dikembalikan ke kondisi sebelum aplikasi mulai mengontrol.

> Kalau kamu menutup aplikasi dengan tombol **X** saat sedang berjalan, lampu juga otomatis dikembalikan ke kondisi semula. Jadi aman, tidak akan tertinggal menyala terus.

### Langkah 6 — Kontrol manual tanpa lagu (kartu "4. Kontrol Manual")

Kartu ini dipakai kalau kamu hanya ingin mengatur terang lampu keyboard seperti dimmer biasa.

1. Geser slider **Terang manual (0–100%)** ke kiri untuk redup dan ke kanan untuk terang.
2. Atau klik tombol cepat:
   - **Mati** → lampu keyboard mati.
   - **Redup** → lampu keyboard redup (sekitar setengah terang).
   - **Terang** → lampu keyboard paling terang.
3. Tombol yang sedang aktif akan berwarna emas.

> Kalau kamu menggeser slider manual saat sedang memakai mode Beat/Pulsa, aplikasi otomatis pindah ke mode **Manual (Slider)** dan menghentikan mode lagunya. Itu memang disengaja supaya tidak bentrok.

### Langkah 7 — Simpan dan buka preset

Kalau kamu sudah menemukan pengaturan yang paling pas, simpan supaya tidak perlu mengatur ulang.

1. Atur mode dan semua slider sesuai selera.
2. Di kartu **1. Sumber Audio**, klik tombol **Simpan** di samping tulisan *Preset:*.
3. Tulis nama preset, misalnya `Lagu Santai` atau `Dangdut Ngebeat`, lalu klik **Simpan**.
4. Untuk memakainya lagi nanti: klik kotak **Preset**, pilih namanya. Semua pengaturan langsung kembali seperti yang kamu simpan.
5. Untuk menghapus preset: pilih presetnya, lalu klik **Hapus**, kemudian klik **Yes** pada konfirmasi.

Selain preset, aplikasi juga **otomatis mengingat pengaturan terakhir** yang kamu pakai (mode, slider, sumber audio, dan preset terakhir). Jadi saat aplikasi dibuka lagi, tampilannya sudah seperti terakhir kali kamu tinggalkan. Data ini tersimpan di file:

```
%APPDATA%\LedBeat\settings.json
```

Kalau suatu saat ingin mengembalikan semuanya ke pengaturan awal, tutup aplikasi lalu hapus file tersebut.

### Tombol-tombol lain

- **Tes Lampu** — untuk memastikan lampu keyboard bisa dikendalikan. Aplikasi akan menyalakan lampu mati → redup → terang → kedip 5 kali → lalu mengembalikan ke keadaan semula. Cocok kalau kamu curiga lampunya bermasalah.
- **Info EC** — menampilkan informasi chip EC dan angka-angka register-nya. Biasanya hanya dipakai untuk memeriksa kalau ada masalah.
- **↻ (Muat ulang)** — memperbarui daftar perangkat audio, misalnya setelah mencolok headphone.

### Contoh latihan pertama kali (sekitar 5 menit)

1. Buka LED Beat, klik **Yes** di kotak izin Windows.
2. Biarkan **Sumber Audio** tetap di *Audio Sistem (Loopback)*.
3. Pilih mode **Kedip saat Beat (Blink)**.
4. Atur slider: Sensitivitas **2.0×**, Fade out **250 ms**, Jarak min. kedip **150 ms**, Kecerahan maks **100%**.
5. Putar lagu yang bass/drumnya jelas, lalu klik **▶ Mulai**.
6. Sambil lagu berjalan, coba geser **Sensitivitas** dan **Fade out** sedikit-sedikit sampai kedipnya terasa pas dengan irama lagu.
7. Kalau sudah suka, klik **Simpan** dan beri nama preset, misalnya `Favorit`.
8. Klik **■ Berhenti** kalau sudah selesai.

### Kalau ada masalah (troubleshooting)

| Yang terjadi | Penyebab dan cara mengatasinya |
|---|---|
| Muncul pesan **“EC tidak tersedia”** | Pastikan PawnIO sudah terpasang (`C:\Program Files\PawnIO\PawnIOLib.dll`), lalu tutup dan buka ulang aplikasi. Pastikan juga kamu mengklik **Yes** saat diminta izin Administrator. |
| Aplikasi tidak mau terbuka sama sekali | Kemungkinan .NET 7 Desktop Runtime belum terpasang. Pasang dari situs resmi Microsoft, lalu coba lagi. |
| Lagu jalan tapi lampu tidak berkedip | Pastikan lagu benar-benar berbunyi dan volume tidak 0. Pastikan **Sumber Audio** memilih *Audio Sistem (Loopback)* yang sesuai dengan speaker/headphone yang sedang dipakai. Lihat visualizer: kalau meter **LEVEL BASS** tidak bergerak, berarti suara belum tertangkap — coba klik **↻** lalu pilih perangkat lain. Coba juga naikkan **Sensitivitas** dan klik **Tes Lampu**. |
| Kedipan terlalu sering dan tidak cocok dengan beat | Kecilkan **Sensitivitas**, besarkan **Jarak min. kedip**, dan coba naikkan **Fade out** sedikit. |
| Lampu kurang terang saat berkedip | Besarkan **Kecerahan maks** dan **Sensitivitas**, atau kecilkan **Fade out** supaya lampu sempat terang lebih lama. |
| Lampu tiba-tiba berubah setelah menekan Fn+F9 | Tombol Fn+F9 memang bawaan laptop dan bisa menimpa kontrol aplikasi. Klik **Mulai** lagi, atau geser slider manual/klik tombol Mati/Redup/Terang untuk mengambil alih kembali. |
| Muncul error tentang **ContextMenuStrip** saat memilih dropdown | Itu bug lama di versi 1.0.0. Perbarui ke versi **1.0.1** atau lebih baru dari halaman Releases. |
| Pengaturan terasa aneh setelah bereksperimen | Pilih preset yang tersimpan, atau tutup aplikasi lalu hapus `%APPDATA%\LedBeat\settings.json` supaya kembali ke default. |

### Pertanyaan yang sering ditanya

**Apakah lampu keyboard bisa rusak karena aplikasi ini?**
Tidak. Aplikasi hanya mengirim nilai terang-redup (PWM) ke chip EC, sama seperti tombol Fn+F9 tetapi lebih halus. Saat kamu klik **Berhenti** atau menutup aplikasi, nilai awal lampu dikembalikan.

**Apakah butuh internet untuk memakai LED Beat?**
Tidak. Internet hanya dibutuhkan saat mengunduh aplikasi dan PawnIO. Setelah terpasang, LED Beat bisa dipakai offline.

**Apakah bisa dipakai di laptop lain?**
LED Beat dibuat khusus untuk **ADVAN 1701 Work Plus** dengan chip EC **ITE IT5570E**. Laptop lain mungkin memakai chip dan register berbeda, jadi belum tentu berfungsi.

**Apakah bisa mengikuti suara speaker luar, bukan lagu di laptop?**
Bisa. Di **Sumber Audio**, pilih **Mikrofon — ...**, lalu dekatkan mikrofon laptop ke speaker.

**Kenapa pengaturan saya tidak hilang walau aplikasi ditutup?**
Karena aplikasi menyimpan pengaturan dan preset secara otomatis ke `%APPDATA%\LedBeat\settings.json`. Jadi kamu tidak perlu menyimpan ulang setiap kali.

### Mode CLI (opsional, untuk pengguna yang suka terminal)

Kalau kamu nyaman memakai Command Prompt/PowerShell, tersedia beberapa perintah tambahan:

```
LedBeat.exe --diag         # tampilkan info EC + register (KBLT/GPCRA1/DCR1/CTR0/ZTIER), butuh admin
LedBeat.exe --test-blink   # tes pola lampu off → redup → terang → kedip 5× → pulihkan, butuh admin
LedBeat.exe --selftest     # tes algoritma beat detector dengan sinyal sintetis (tanpa admin)
LedBeat.exe --audio-test   # tes tangkapan audio loopback low-latency 1,5 detik (tanpa admin)
LedBeat.exe --preview      # buka UI tanpa akses EC (pratinjau tampilan, tanpa admin)
LedBeat.exe --help
```

---

## Hasil Ulik Driver / EC

| Komponen | Detail |
|---|---|
| Laptop | ADVAN 1701 (Work Plus), board IP3 ARN39-140H-YD, Ryzen 5 6600H |
| Keyboard internal | PS/2 `ACPI\MSFT0001` (bukan USB) |
| Backlight | Putih (single color), dikendalikan tombol **Fn+F9** |
| EC | **ITE IT5570E**, chip ID `0x55 0x70`, rev `0x02` |
| Akses EC | Super I/O indirect `0x4E/0x4F` via modul **LpcIO.bin** (PawnIO) |
| EC HRAM base | `0x0400` (offset ACPI EC 0x00–0xFF = absolut `0x0400`–`0x04FF`) |

### Peta register

| Register | Alamat absolut | Fungsi | Nilai |
|---|---|---|---|
| `KBLT` | `0x0409` | Level backlight yang dicerminkan untuk ACPI (`_Q4A` di DSDT) — **hanya status**, menulis ini tidak mengubah LED | `0x00` mati, `0x5C` redup, `0xB8` terang |
| `GPCRA1` | `0x1611` | Pin mux GPA1 (pin PWM1) | `0x00` = AltFunc PWM1 (LED aktif), `0x40` = GPIO (LED mati) |
| `CTR0` | `0x1801` | Cycle time PWM channel 0–3 | `0xB8` (184; periode = 185 clock) |
| `DCR1` | `0x1803` | **Duty PWM channel 1 = terang LED keyboard** | `0x00`–`0xB8` (0 = mati, `0x5C` ≈ 50%, `0xB8` ≈ 100%) |
| `ZTIER` | `0x1823` | PWM clock control | bit 1 (`PCCE`) = 1 → clock PWM aktif (`0x02`) |

Catatan penting:

1. Menulis `KBLT` (baik lewat ACPI EC `0x62/0x66` maupun indirect) **tidak** mengubah LED fisik — firmware hanya menulis nilai itu saat Fn+F9 ditekan.
2. Pengendali fisik LED adalah PWM hardware channel 1: `DCR1` dengan `GPCRA1` bits 7:6 = `00` (AltFunc PWM1) dan `ZTIER` bit 1 = 1.
3. Menulis `DCR1` saat mode PWM aktif langsung mengubah terang/redup/mati dan kedip — terverifikasi di perangkat.
4. Karena PWM hardware menerima duty kontinu `0x00–0xB8`, terang lampu bisa diatur halus, tidak terbatas tiga level Fn+F9.

---

## Build & Test

Prasyarat: .NET SDK 7.0, koneksi NuGet untuk paket **NAudio 2.2.1**, PawnIO terpasang di `C:\Program Files\PawnIO\` (`PawnIOLib.dll`).

```powershell
# build
dotnet build LedBeat\LedBeat.csproj -c Release

# publish single-file exe ke dist\
dotnet publish LedBeat\LedBeat.csproj -c Release -r win-x64 --self-contained false ^
  -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist

# tes beat detector (tanpa hardware/admin)
dotnet run --project LedBeat.Tests -c Release
```

### Struktur proyek

```
LedBeat\
  Program.cs              entry point + CLI (--diag, --test-blink, --selftest, --audio-test, --preview) + auto-elevate
  MainForm.cs             UI utama (layout kartu, wiring audio/EC, fade & pulse envelope, preset)
  AppSettings.cs          model preset + simpan/muat settings.json di %APPDATA%\LedBeat
  PromptForm.cs           dialog input nama preset
  app.manifest            asInvoker (elevasi via relaunch UAC)
  Ec\PawnIo.cs            P/Invoke dinamis ke PawnIOLib.dll
  Ec\LedController.cs     akses ITE EC indirect 0x4E/0x4F + kontrol GPCRA1/DCR1
  Audio\AudioEngine.cs    WASAPI loopback / mikrofon low-latency 20 ms (NAudio)
  Audio\BeatDetector.cs   deteksi beat bass (FFT spectral flux 35–170 Hz + adaptive threshold)
  Audio\BeatSelfTest.cs   tes sintetis detektor beat
  Ui\Theme.cs             palet warna, helper rounded-rect, ikon vektor GDI+
  Ui\GlassCard.cs         kartu kaca bergaya dengan judul/ikon
  Ui\ThemedComboBox.cs    dropdown custom bertema gelap
  Ui\ThemedTrackBar.cs    slider custom bertema emas
  Ui\ThemedButton.cs      tombol custom (glass & primary gold)
  Ui\VizPanel.cs          visualizer level bass + indikator beat
  Ui\SimpleControls.cs    badge nilai, status line, hint, divider, equalizer mini
  Resources\LpcIO.bin     modul PawnIO signed (namazso/PawnIO.Modules, LGPL-2.1)
  Resources\app.ico
LedBeat.Tests\            console test runner untuk BeatDetector
docs\screenshot.png       tangkapan layar aplikasi
dist\LedBeat.exe          hasil publish siap pakai (tidak di-commit; tersedia di GitHub Release)
```

### Hasil QA sebelum rilis

| Pemeriksaan | Hasil |
|---|---|
| `dotnet run --project LedBeat.Tests -c Release` | **PASS** — 120 BPM (14 beat), 90 BPM (9 beat), hening 3 dtk (0 beat), nada bass kontinu (0 beat), 110 BPM + noise (11 beat) → `SELFTEST OK` |
| `LedBeat.exe --selftest` (exe rilis) | `SELFTEST OK` |
| `LedBeat.exe --audio-test` | `AUDIO TEST OK` — loopback 48 kHz 2 ch, 94 chunk / 1,5 dtk, rata-rata callback **16 ms** |
| `LedBeat.exe --diag` (elevated) | EC `ITE IT5570 rev 0x02 (port 0x4E)`, `KBLT=0x00`, `GPCRA1=0x40`, `DCR1=0xB8`, `CTR0=0xB8`, `ZTIER=0x02` |
| `LedBeat.exe --test-blink` (elevated) | Pola off `0x00` → redup `0x5C` → terang `0xB8` → kedip 5× → dipulihkan `GPCRA1=0x40 DCR1=0xB8` |
| Uji UI (`--preview`) | 4 kartu, combo dropdown, slider, tombol aktif, visualizer, mode Manual & Beat tampil benar; slider mengubah nilai (3.0× → 2.6×) dan autosave menulis `settings.json` |
| Uji preset & settings | Preset `Preset Joel` tersimpan dan dimuat ulang saat aplikasi dibuka kembali; pengaturan perangkat audio, mode, dan slider dipulihkan |
| Build | `0 Warning(s), 0 Error(s)`; `dist\LedBeat.exe` single-file 840 KB |

---

## Catatan & troubleshooting

- **PawnIO wajib terpasang.** Install dari https://pawnio.eu. `PawnIOLib.dll` tidak ikut didistribusikan di repo ini.
- **Fn+F9 tetap berfungsi** dan bisa menimpa kontrol aplikasi sampai aplikasi menulis lagi. Di mode Beat/Pulsa aplikasi menulis ulang pada beat/update berikutnya (dan self-heal `GPCRA1` tiap 250 ms); di mode Manual, gerakkan slider atau klik Mati/Redup/Terang untuk menerapkan ulang.
- Jika LED tidak bereaksi: klik **Info EC**, pastikan `ZTIER` bit 1 = ON (`0x02`) dan chip terbaca `ITE IT5570 rev 0x02`. Coba **Tes Lampu**.
- Laptop dengan EC berbeda (chip ID selain `0x55`) belum didukung; register PWM bisa berbeda.
- Pengaturan/preset tersimpan di `%APPDATA%\LedBeat\settings.json`. Hapus file tersebut untuk kembali ke default.

## Lisensi & kredit

- Kode aplikasi: lisensi [MIT](LICENSE) — © 2026 **Joel Hukubun**.
- `LpcIO.bin` dari [namazso/PawnIO.Modules](https://github.com/namazso/PawnIO.Modules) (v0.2.12), lisensi **LGPL-2.1**; disertakan tanpa modifikasi sebagai modul signed PawnIO.
- [NAudio](https://github.com/naudio/NAudio) 2.2.1 — lisensi MIT.
- [PawnIO](https://pawnio.eu) — driver/loader eksternal, tidak didistribusikan ulang di repo ini.

Detail lisensi pihak ketiga ada di [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

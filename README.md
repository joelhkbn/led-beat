# LED Beat — Lampu Keyboard Mengikuti Irama Lagu

Aplikasi Windows untuk mengontrol **backlight keyboard bawaan laptop ADVAN 1701 (Work Plus)** — laptop dengan Embedded Controller **ITE IT5570E** — supaya lampu keyboard bisa berkedip halus mengikuti irama lagu, berdenyut mengikuti bass, atau diatur manual lewat slider.

Sejak **v1.1.0**, LED Beat memakai layanan Windows kecil (`LedBeatEcService`) untuk berbicara dengan chip EC. Setelah layanan dipasang **sekali**, membuka aplikasi dan memakai perintah CLI tidak lagi meminta izin Administrator (UAC).

> **Dibuat oleh [Joel Hukubun](https://github.com/joelhkbn)** · Windows 11 · .NET 7 · C# WinForms · NAudio · PawnIO
>
> **Unduh versi terbaru:** [github.com/joelhkbn/led-beat/releases](https://github.com/joelhkbn/led-beat/releases)

![Tampilan LED Beat](docs/screenshot.png)

---

## Fitur

- **Sumber audio fleksibel** — WASAPI loopback (menangkap suara sistem dari Spotify/YouTube/browser/player apa pun) atau mikrofon, buffer **20 ms** agar respons cepat.
- **Deteksi beat akurat** — FFT 1024 titik, spectral flux band 35–170 Hz, hop ~5 ms, threshold adaptif, rising-edge detection, dan jarak minimum antar kedip.
- **Tiga mode**:
  1. **Kedip saat Beat (Blink)** — lampu menyala saat bass/beat lalu memudar halus (fade out smoothstep 60–600 ms) ke state diam (Mati `0x00` atau Redup `0x5C`).
  2. **Pulsa Bass (Pulse)** — terang lampu mengikuti kekuatan bass secara kontinu dengan attack cepat dan release halus.
  3. **Manual (Slider)** — slider 0–100% (`0x00–0xB8`) real-time + tombol cepat **Mati / Redup / Terang** (tombol aktif ikut ter-highlight).
- **Preset & pengaturan tersimpan** — tombol **Simpan / Hapus** untuk menyimpan kombinasi mode, sensitivitas, fade, jarak minimum, kecerahan, dan slider manual. Pengaturan terakhir (termasuk perangkat audio dan preset terakhir) otomatis disimpan ke `%APPDATA%\LedBeat\settings.json` dan dipulihkan saat aplikasi dibuka lagi.
- **Tanpa UAC setelah pasang layanan** — layanan **`LedBeatEcService`** berjalan sebagai `LocalSystem` dan mengakses EC lewat PawnIO (`LpcIO.bin`). GUI non-admin tersambung lewat named pipe `LedBeat.Ec.v1`. Instalasi layanan hanya sekali (butuh izin Administrator sekali); setelah itu GUI, `--diag`, dan `--test-blink` bisa dijalankan tanpa UAC. Kalau layanan belum ada dan aplikasi dijalankan sebagai Administrator, LED Beat tetap bisa memakai akses EC langsung.
- **Autostart** — toggle **Autostart** di bagian atas jendela untuk membuat LED Beat terbuka otomatis saat Windows menyala (disimpan di registry `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, nilai `LedBeat`).
- **Panduan di dalam aplikasi** — tombol **Panduan** membuka dialog berisi 9 kartu langkah pemakaian dengan bahasa sederhana; bisa digulir dan ditutup dengan tombol **Mengerti, tutup** atau tombol `Esc`.
- **Visualizer** — meter level bass bertingkat, indikator "BEAT!" dengan orb menyala, dan label MANUAL di mode manual.
- **Tes & diagnosa** — tombol **Tes Lampu** (pola off → redup → terang → kedip 5× → dipulihkan), **Info EC** (menampilkan register), serta mode CLI `--diag`, `--test-blink`, `--selftest`, `--audio-test`.
- **Aman** — saat **Berhenti** atau aplikasi ditutup, `GPCRA1` dan `DCR1` dikembalikan ke nilai awal yang ditangkap saat mulai. Layanan juga mengembalikan state kalau klien yang sedang mengontrol tiba-tiba terputus.

---

## Cara Menggunakan LED Beat (Panduan Lengkap)

Panduan ini dibuat sesederhana mungkin supaya mudah diikuti, bahkan kalau baru pertama kali memakai aplikasi seperti ini. Ikuti langkahnya sesuai urutan nomor, ya.

### Kalau mau cepat: 5 langkah singkat

1. Buka **LedBeat.exe**. Kalau baru pertama kali di PC baru dan layanan EC belum terpasang, klik **Yes** sekali saat muncul dialog **“Pasang Layanan”** (Windows akan minta izin Administrator satu kali). Setelah layanan terpasang, membuka aplikasi lagi tidak akan meminta UAC.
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
| **Layanan EC (`LedBeatEcService`)** | Program latar belakang kecil milik LED Beat yang mengurus akses ke chip EC. Karena layanan ini yang bekerja, aplikasi utama tidak perlu izin Administrator setiap kali dibuka. |
| **PawnIO** | Program pendukung yang dipasang di Windows agar LED Beat (dan layanan EC-nya) diizinkan berbicara dengan chip EC dengan aman. |
| **UAC** | Kotak pertanyaan keamanan Windows: "Apakah kamu mengizinkan aplikasi ini?" |
| **Autostart** | Fitur agar LED Beat otomatis terbuka saat Windows selesai menyala. |

### Sebelum mulai: siapkan 4 hal ini

1. **Laptop ADVAN 1701 Work Plus** dengan lampu keyboard yang berfungsi. Coba tekan **Fn+F9** dulu: kalau lampu keyboard berubah terang/redup/mati, berarti lampunya sehat.
2. **PawnIO sudah terpasang.** Cek di folder `C:\Program Files\PawnIO\` harus ada file `PawnIOLib.dll`. Kalau belum ada, unduh dan pasang dari https://pawnio.eu, lalu restart laptop kalau diminta.
3. **.NET 7 Desktop Runtime sudah terpasang.** Kalau saat membuka aplikasi muncul pesan dari Windows yang meminta .NET, unduh *“.NET Desktop Runtime 7”* dari situs resmi Microsoft, lalu pasang.
4. **File `LedBeat.exe` sudah ada.** Bisa diunduh dari halaman [Releases](https://github.com/joelhkbn/led-beat/releases), atau kalau kamu punya folder proyeknya, ada di `D:\ChatGPT\led-keyboard-workplus\dist\LedBeat.exe`. Di Desktop juga ada shortcut bernama **LED Beat**.

> Layanan EC (`LedBeatEcService`) tidak perlu dipasang manual dari awal. Saat LED Beat pertama kali dibuka di PC baru, aplikasi akan menawarkan untuk memasangnya. Kalau kamu mau memasangnya lewat terminal, jalankan `LedBeat.exe --install-service` sebagai Administrator.

### Langkah 1 — Buka aplikasinya

1. Klik dua kali **LedBeat.exe** (atau shortcut **LED Beat** di Desktop).
2. Tunggu beberapa detik sampai jendela LED Beat terbuka.
   - Kalau layanan EC sudah terpasang (seperti di laptop yang sudah pernah memakai v1.1.0), **tidak ada kotak UAC**. Aplikasi langsung tersambung ke layanan.
   - Kalau ini pertama kali di PC baru, akan muncul dialog **“LED Beat — Pasang Layanan”** yang menawarkan memasang layanan EC. Klik **Yes**, lalu klik **Yes** sekali lagi di kotak UAC Windows. Aplikasi akan memasang layanan, menyalakannya, dan langsung tersambung.
   - Kalau kamu memilih **No**, LED Beat tetap terbuka tetapi menampilkan pesan bahwa EC belum tersedia sampai layanan dipasang. Kamu bisa memasangnya nanti dengan menutup lalu membuka lagi LED Beat (dialog penawaran akan muncul lagi), atau lewat perintah `LedBeat.exe --install-service` dari terminal Administrator.
3. Lihat tulisan hijau di bagian atas. Kalau tulisannya seperti ini, artinya sudah siap dan tidak memakai UAC:
   `EC terdeteksi: ITE IT5570 rev 0x02 (port 0x4E) • KBLT=0x00 GPCRA1=0x40 DCR1=0xB8 • via layanan`
   - Tulisan **“• via layanan”** berarti aplikasi tersambung lewat layanan EC non-admin.
   - Kalau kamu menjalankan LED Beat sebagai Administrator dan layanan sedang tidak aktif, aplikasi bisa memakai akses langsung (tanpa tulisan “via layanan”).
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

### Langkah 8 — Nyalakan Autostart (opsional)

Kalau kamu ingin LED Beat langsung terbuka setiap kali menyalakan laptop:

1. Lihat pojok kanan atas jendela LED Beat, ada toggle **Autostart**.
2. Klik toggle tersebut sampai bergeser ke kanan (aktif). Status di bawah akan menulis bahwa autostart aktif.
3. Kalau ingin mematikan, klik lagi toggle-nya sampai bergeser ke kiri.

Yang perlu diketahui:

- Autostart hanya **membuka aplikasi** saat Windows menyala. Lampu belum otomatis mengikuti lagu sampai kamu menekan **▶ Mulai** (atau menggerakkan slider manual).
- Pengaturan autostart disimpan di registry Windows milikmu sendiri (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`), jadi tidak perlu izin Administrator.
- Kalau file `LedBeat.exe` dipindahkan ke folder lain, matikan lalu nyalakan lagi toggle Autostart supaya Windows mencatat lokasi file yang baru.

### Langkah 9 — Buka Panduan kapan saja

Di pojok kanan atas, di sebelah kiri toggle Autostart, ada tombol **Panduan**.

1. Klik **Panduan** untuk membuka dialog panduan di dalam aplikasi.
2. Panduan berisi 9 kartu bernomor yang menjelaskan cara pakai dari awal sampai akhir dengan bahasa sederhana.
3. Gulir ke bawah untuk membaca kartu berikutnya.
4. Kalau sudah selesai, klik tombol **Mengerti, tutup** atau tekan tombol `Esc` di keyboard.

Panduan ini bisa dibuka kapan saja, bahkan sebelum kamu memasang layanan EC atau memilih lagu.

### Tombol-tombol lain

- **Panduan** — membuka dialog panduan 9 langkah di dalam aplikasi.
- **Autostart** — toggle untuk membuka LED Beat otomatis saat Windows menyala.
- **Tes Lampu** — untuk memastikan lampu keyboard bisa dikendalikan. Aplikasi akan menyalakan lampu mati → redup → terang → kedip 5 kali → lalu mengembalikan ke keadaan semula. Cocok kalau kamu curiga lampunya bermasalah.
- **Info EC** — menampilkan informasi chip EC dan angka-angka register-nya. Biasanya hanya dipakai untuk memeriksa kalau ada masalah.
- **↻ (Muat ulang)** — memperbarui daftar perangkat audio, misalnya setelah mencolok headphone.

### Contoh latihan pertama kali (sekitar 5 menit)

1. Buka LED Beat. Kalau baru pertama kali di PC ini, klik **Yes** di dialog **Pasang Layanan**, lalu **Yes** sekali di kotak UAC. Setelah itu tidak ada UAC lagi.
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
| Muncul pesan **“EC tidak tersedia”** | Pastikan PawnIO sudah terpasang (`C:\Program Files\PawnIO\PawnIOLib.dll`). Cek layanan EC dengan membuka PowerShell lalu jalankan `Get-Service LedBeatEcService`. Kalau statusnya belum ada atau tidak Running, buka LED Beat lalu klik **Yes** saat ditawari memasang layanan (butuh izin Administrator sekali), atau jalankan `LedBeat.exe --install-service` dari terminal Administrator. Kalau masih gagal, periksa log `C:\ProgramData\LedBeat\install.log`. |
| Diminta **UAC setiap kali** membuka aplikasi | Itu cara kerja versi lama (v1.0.x) yang memakai akses EC langsung. Perbarui ke **v1.1.0** atau lebih baru, lalu pasang layanan sekali. Setelah itu status hijau di aplikasi harus memuat tulisan **“via layanan”**. |
| **Gagal memasang layanan** | Jalankan `LedBeat.exe --install-service` dari Command Prompt/PowerShell yang dibuka sebagai Administrator. Pastikan `C:\Program Files\PawnIO\PawnIOLib.dll` ada. Lihat `C:\ProgramData\LedBeat\install.log` untuk detail kesalahan. |
| Aplikasi tidak mau terbuka sama sekali | Kemungkinan .NET 7 Desktop Runtime belum terpasang. Pasang dari situs resmi Microsoft, lalu coba lagi. |
| Lagu jalan tapi lampu tidak berkedip | Pastikan lagu benar-benar berbunyi dan volume tidak 0. Pastikan **Sumber Audio** memilih *Audio Sistem (Loopback)* yang sesuai dengan speaker/headphone yang sedang dipakai. Lihat visualizer: kalau meter **LEVEL BASS** tidak bergerak, berarti suara belum tertangkap — coba klik **↻** lalu pilih perangkat lain. Coba juga naikkan **Sensitivitas** dan klik **Tes Lampu**. |
| Kedipan terlalu sering dan tidak cocok dengan beat | Kecilkan **Sensitivitas**, besarkan **Jarak min. kedip**, dan coba naikkan **Fade out** sedikit. |
| Lampu kurang terang saat berkedip | Besarkan **Kecerahan maks** dan **Sensitivitas**, atau kecilkan **Fade out** supaya lampu sempat terang lebih lama. |
| Lampu tiba-tiba berubah setelah menekan Fn+F9 | Tombol Fn+F9 memang bawaan laptop dan bisa menimpa kontrol aplikasi. Klik **Mulai** lagi, atau geser slider manual/klik tombol Mati/Redup/Terang untuk mengambil alih kembali. |
| Lampu tidak menentu saat ada dua aplikasi/versi LED Beat terbuka bersamaan | Tutup semua jendela LED Beat dan proses lama (cek Task Manager), lalu buka satu aplikasi saja. Dua pengontrol EC yang berjalan bersamaan (misalnya v1.0.1 admin dan layanan v1.1.0) bisa saling menimpa nilai register. |
| Muncul error tentang **ContextMenuStrip** saat memilih dropdown | Itu bug lama di versi 1.0.0. Perbarui ke versi **1.0.1** atau lebih baru (sekarang **v1.1.0**) dari halaman Releases. |
| Pengaturan terasa aneh setelah bereksperimen | Pilih preset yang tersimpan, atau tutup aplikasi lalu hapus `%APPDATA%\LedBeat\settings.json` supaya kembali ke default. |

### Pertanyaan yang sering ditanya

**Apakah lampu keyboard bisa rusak karena aplikasi ini?**
Tidak. Aplikasi hanya mengirim nilai terang-redup (PWM) ke chip EC, sama seperti tombol Fn+F9 tetapi lebih halus. Saat kamu klik **Berhenti** atau menutup aplikasi, nilai awal lampu dikembalikan.

**Apakah butuh internet untuk memakai LED Beat?**
Tidak. Internet hanya dibutuhkan saat mengunduh aplikasi dan PawnIO. Setelah terpasang, LED Beat bisa dipakai offline.

**Apakah harus klik UAC setiap kali membuka aplikasi?**
Tidak, selama layanan EC sudah terpasang. Layanan dipasang sekali (butuh izin Administrator sekali), lalu GUI dan perintah `--diag`/`--test-blink` bisa berjalan sebagai pengguna biasa. Layanan juga otomatis berjalan saat Windows dinyalakan.

**Apakah Autostart langsung membuat lampu mengikuti lagu?**
Tidak. Autostart hanya membuka jendela LED Beat saat Windows menyala. Kamu tetap perlu memilih lagu lalu menekan **▶ Mulai** (atau memakai slider manual) supaya lampu bergerak.

**Apakah bisa dipakai di laptop lain?**
LED Beat dibuat dan sudah diverifikasi untuk **ADVAN 1701 Work Plus** dengan chip EC **ITE IT5570E**. Laptop lain — termasuk varian Work Plus lain seperti Workplus Air, Heritage, atau AI — memakai board/EC yang belum tentu sama, jadi belum tentu berfungsi. Lihat bagian [Riset keluarga ADVAN Work Plus](#riset-keluarga-advan-work-plus-ber-backlight) di bawah untuk detail yang sudah diketahui.

**Apakah bisa mengikuti suara speaker luar, bukan lagu di laptop?**
Bisa. Di **Sumber Audio**, pilih **Mikrofon — ...**, lalu dekatkan mikrofon laptop ke speaker.

**Kenapa pengaturan saya tidak hilang walau aplikasi ditutup?**
Karena aplikasi menyimpan pengaturan dan preset secara otomatis ke `%APPDATA%\LedBeat\settings.json`. Jadi kamu tidak perlu menyimpan ulang setiap kali.

### Mode CLI (opsional, untuk pengguna yang suka terminal)

Kalau kamu nyaman memakai Command Prompt/PowerShell, tersedia beberapa perintah tambahan:

```
LedBeat.exe --install-service    # pasang layanan EC (butuh Administrator sekali)
LedBeat.exe --uninstall-service  # hapus layanan EC (butuh Administrator)
LedBeat.exe --diag               # tampilkan info EC + register (via layanan, tanpa UAC; atau admin)
LedBeat.exe --test-blink         # tes pola lampu off → redup → terang → kedip 5× → pulihkan
LedBeat.exe --selftest           # tes algoritma beat detector dengan sinyal sintetis (tanpa admin)
LedBeat.exe --audio-test         # tes tangkapan audio loopback low-latency 1,5 detik (tanpa admin)
LedBeat.exe --preview            # buka UI tanpa akses EC (pratinjau tampilan, tanpa admin)
LedBeat.exe --help
```

Catatan:

- `--install-service` dan `--uninstall-service` butuh hak Administrator. Kalau dijalankan dari akun non-admin, LED Beat akan meminta izin UAC sekali lalu melanjutkan.
- `--diag` dan `--test-blink` otomatis memakai layanan EC bila tersedia, sehingga tidak perlu UAC. Kalau layanan tidak tersedia dan kamu bukan admin, keduanya akan meminta elevasi UAC.
- Layanan EC bisa dicek lewat PowerShell: `Get-Service LedBeatEcService`. File layanan ada di `C:\ProgramData\LedBeat\LedBeatService.exe`, log layanan di `C:\ProgramData\LedBeat\service.log`, dan log instalasi di `C:\ProgramData\LedBeat\install.log`.

---

## Hasil Ulik Driver / EC

| Komponen | Detail |
|---|---|
| Laptop | ADVAN 1701 (Work Plus), board IP3 ARN39-140H-YD, Ryzen 5 6600H |
| Keyboard internal | PS/2 `ACPI\MSFT0001` (bukan USB) |
| Backlight | Putih (single color), dikendalikan tombol **Fn+F9** |
| EC | **ITE IT5570E**, chip ID `0x55 0x70`, rev `0x02` |
| Akses EC langsung | Super I/O indirect `0x4E/0x4F` via modul **LpcIO.bin** (PawnIO) |
| Akses EC v1.1.0 | Layanan `LedBeatEcService` (LocalSystem, start otomatis) memakai PawnIO; GUI non-admin lewat named pipe `LedBeat.Ec.v1` |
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

### Riset keluarga ADVAN Work Plus ber-backlight

Tujuan riset: mencari tahu apakah ada driver/software kontrol backlight keyboard resmi untuk **semua** laptop ADVAN Work Plus yang punya backlight, dan apakah LED Beat bisa dipakai di sana. Sumber: halaman driver resmi ADVAN (`driver.advandigital.com`), isi arsip driver yang ditautkan halaman resmi, review Jagat Review, data board dari Geekbench/CPU-Z, dan proyek komunitas untuk laptop saudara (Mechrevo Wujie 14).

| Model | Varian CPU | Board | Backlight | Paket driver resmi | Status untuk LED Beat |
|---|---|---|---|---|---|
| **ADVAN Workplus** (model 1701) | Ryzen 5 6600H, Ryzen 7 7735HS, Intel Core i5-1235U | IP3 ARN39-140H-YD (tercatat pada unit Ryzen 5 6600H) | Putih 2 tingkat (mati → redup → terang), tombol **Fn+F9** | Driver diunduh terpisah per komponen (AMD/Realtek/Intel: GPU, audio, WiFi, GPIO, PSP, PPM, dll.); **tidak ada** paket Control Center atau driver backlight | **Terverifikasi** pada unit Ryzen 5 6600H dengan EC ITE IT5570E. Varian Ryzen 7 7735HS dan Intel i5-1235U **belum diuji**; jangan asumsikan EC/register-nya sama, terutama varian Intel yang kemungkinan memakai platform/board berbeda. |
| **ADVAN Workplus Air** (1502 / L25E-R57S1) | Ryzen 5 7535HS | Belum terverifikasi dari sumber publik | Putih 2 tingkat, **Fn+F9** | Satu arsip `Workplus Air.rar` (±1,11 GB). Folder yang terlihat di dalamnya berisi driver hardware: `1_GPIO`, `3_Graphics`, `10_Graphics_app` (AMD Software), `11_AMD_AudioCoProcessor`, `12_PEP`, `13_Realtek_Audio_269`, `14_ALC269_HSA`, `15_8852BE` (WiFi/BT Realtek). Tidak ditemukan folder Control Center/hotkey/driver backlight/ITE EC pada daftar yang diperiksa. | **Belum diuji.** Chip EC belum diketahui; LED Beat belum diklaim kompatibel. |
| **ADVAN Workplus Heritage** | Ryzen 5 7535HS atau Ryzen 7 255 | SU ARN79C-140P-IMR (paket driver Ryzen 5 7535HS); unit Ryzen 7 255 terdeteksi sebagai SU AKN79C-140P-IMR | Putih, **Fn+F9** | Satu arsip `Driver_Workplus Heritage.zip` (±1,20 GB), folder `SU_ARN79C_ADVAN_7535HS_Driver_X64_V0.103_20250409` berisi 365 file: GPIO, SMBus, Graphics, I2C, PSP, audio, PPM, HDMI, Realtek 8822CE, Senary Audio, Card Reader, AMD Software. **Tidak ada** Control Center/hotkey/driver backlight/ITE EC. | **Belum diuji.** Chip EC belum diketahui; LED Beat belum diklaim kompatibel. |
| **ADVAN Workplus AI** | Ryzen 7 255 | SU AKN79C-140P-IMR (Sixunited) | Putih, **Fn+F9** | Satu arsip `AKN79C-140P-IMR (Workplus AI).rar` (±1,35 GB) berisi `SU_AKN79C_H255_advan_Drivers_win11_X64_V0.102_20260202.zip` dengan 464 file: GPIO, PCI, Graphics, PSP, PEP, I2C, HDMI, PPKG, IPU, Realtek Audio, WiFi/BT 8852BE, Card Reader. **Tidak ada** Control Center/hotkey/driver backlight/ITE EC. | **Belum diuji.** Chip EC belum diketahui; LED Beat belum diklaim kompatibel. |

Temuan penting:

1. **Tidak ada driver backlight keyboard terpisah** yang dipublikasikan ADVAN untuk model Work Plus mana pun. Backlight putih 2 tingkat di semua model dikendalikan langsung oleh firmware EC lewat tombol **Fn+F9**; karena itu halaman driver resmi hanya menyediakan driver GPU, audio, WiFi/BT, chipset/GPIO, card reader, dan aplikasi AMD Software.
2. **Tidak ada aplikasi Control Center / Hotkey / driver ITE EC** di dalam paket driver resmi Workplus Heritage dan Workplus AI — daftar lengkap 365 file (Heritage) dan 464 file (AI) di dalam arsipnya sudah diperiksa. Pada Workplus Air, folder yang terlihat di arsipnya juga hanya berisi driver hardware (belum seluruh isi arsip dipindai tuntas karena ukurannya ±1,11 GB).
3. **ADVAN Workplus 1701 (Ryzen 5 6600H) berbagi board IP3 ARN39 dengan Mechrevo Wujie 14.** Proyek Linux [`mechrevo-wujie14-kmod`](https://github.com/xuwd1/mechrevo-wujie14-kmod) untuk board IP3 xN39 menjelaskan bahwa backlight tiga keadaan (off/redup/terang) diatur oleh EC, dengan nilai level `0x00`, `0x5C`, `0xB8` — sama persis dengan temuan LED Beat — dan ada auto-off bawaan 30 detik yang juga disimpan di EC. Ini menguatkan bahwa jalur kontrol LED Beat (PWM ITE) memang jalur yang sama dengan yang dipakai firmware.
4. **Workplus Air, Heritage, dan AI memakai board Sixunited (`SU`) ARN79C/AKN79C**, berbeda dari IP3 ARN39 milik Workplus 1701. Chip EC dan register PWM board-board ini belum terverifikasi, sehingga LED Beat belum bisa diklaim kompatibel tanpa pengujian langsung di unitnya.
5. Kalau kamu punya salah satu model di atas dan ingin membantu verifikasi: jalankan `LedBeat.exe --diag` (atau kirim info chip EC/board). LED Beat hanya mau mengontrol jika chip yang terbaca cocok (`ITE IT5570`, ID `0x55 0x70`); kalau chip berbeda, aplikasi akan menolak dengan aman daripada menulis register yang salah.

---

## Build & Test

Prasyarat: .NET SDK 7.0, koneksi NuGet untuk paket **NAudio 2.2.1**, **System.ServiceProcess.ServiceController 7.0.0**, dan **System.IO.Pipes.AccessControl 5.0.0**, serta PawnIO terpasang di `C:\Program Files\PawnIO\` (`PawnIOLib.dll`).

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
  Program.cs              entry point + CLI (--diag, --test-blink, --selftest, --audio-test, --preview, --install-service, --uninstall-service, --service, --service-console) + auto-elevate saat perlu
  MainForm.cs             UI utama (layout kartu, header Autostart/Panduan, wiring audio/EC, fade & pulse envelope, preset)
  AppSettings.cs          model preset + simpan/muat settings.json di %APPDATA%\LedBeat
  PromptForm.cs           dialog input nama preset
  AutostartManager.cs     toggle autostart lewat registry HKCU Run
  GuideForm.cs            dialog panduan 9 kartu di dalam aplikasi
  app.manifest            asInvoker (elevasi hanya via relaunch UAC saat instalasi layanan/CLI admin)
  Ec\PawnIo.cs            P/Invoke dinamis ke PawnIOLib.dll
  Ec\LedController.cs     akses ITE EC indirect 0x4E/0x4F + kontrol GPCRA1/DCR1
  Ec\EcClient.cs          facade EC: lewat layanan dulu (PipeEcClient), fallback akses langsung
  Ec\EcServiceHost.cs     Windows service LedBeatEcService + named pipe server LedBeat.Ec.v1
  Ec\ServiceInstaller.cs  pasang/hapus layanan (sc.exe) + elevasi UAC sekali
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
  Ui\ToggleSwitch.cs      toggle pill custom untuk Autostart
  Resources\LpcIO.bin     modul PawnIO signed (namazso/PawnIO.Modules, LGPL-2.1)
  Resources\app.ico
LedBeat.Tests\            console test runner untuk BeatDetector
docs\screenshot.png       tangkapan layar aplikasi
dist\LedBeat.exe          hasil publish siap pakai (tidak di-commit; tersedia di GitHub Release)
```

### Hasil QA v1.1.0

| Pemeriksaan | Hasil |
|---|---|
| `dotnet build LedBeat\LedBeat.csproj -c Release` | **0 Warning(s), 0 Error(s)** |
| `dotnet run --project LedBeat.Tests -c Release` | **PASS** — 120 BPM (14 beat), 90 BPM (9 beat), hening 3 dtk (0 beat), nada bass kontinu (0 beat), 110 BPM + noise (11 beat) → `SELFTEST OK` |
| `LedBeat.exe --selftest` (exe rilis) | `SELFTEST OK` |
| `LedBeat.exe --audio-test` | `AUDIO TEST OK` — loopback 48 kHz 2 ch, 94 chunk / 1,5 dtk, rata-rata callback **16 ms** |
| Instalasi layanan (`--install-service`, elevated) | Layanan `LedBeatEcService` terpasang, status **Running**, StartType **Automatic**, exe `C:\ProgramData\LedBeat\LedBeatService.exe` |
| `LedBeat.exe --diag` (non-admin, via layanan) | `EC: ITE IT5570 rev 0x02 (port 0x4E) [via layanan, tanpa UAC]`; `KBLT=0x00`, `GPCRA1=0x40`, `DCR1=0xB8`, `CTR0=0xB8`, `ZTIER=0x02` |
| `LedBeat.exe --test-blink` (non-admin, via layanan) | Sebelum `GPCRA1=0x40 DCR1=0xB8` → Off `0x00` → Redup `0x5C` → Terang `0xB8` → Dipulihkan `GPCRA1=0x40 DCR1=0xB8` |
| GUI non-admin (via layanan) | Status hijau `EC terdeteksi: ITE IT5570 rev 0x02 (port 0x4E) • ... • via layanan`; mode Beat berjalan dengan audio loopback 48 kHz 2 ch |
| Slider manual via layanan | UI pindah ke Manual 50% (`0x5C`), status `Manual: duty 0x5C (50%)`; nilai terbaca benar lewat `--diag` setelah tidak ada controller lain yang berjalan |
| Toggle Autostart | ON → registry HKCU Run value `LedBeat` = `"<path>\LedBeat.exe" --autostart`; OFF → value dihapus |
| Dialog Panduan | Terbuka dari tombol **Panduan**, 9 kartu bernomor tampil rapi, panel bisa digulir, tombol **Mengerti, tutup** dan `Esc` berfungsi |
| Build rilis | `dist\LedBeat.exe` single-file framework-dependent, **942.287 byte** |

---

## Catatan & troubleshooting

- **PawnIO wajib terpasang.** Install dari https://pawnio.eu. `PawnIOLib.dll` tidak ikut didistribusikan di repo ini.
- **Layanan EC dipasang sekali.** GUI non-admin memakai `LedBeatEcService` lewat named pipe `LedBeat.Ec.v1`; layanan mengakses EC lewat PawnIO. Kalau kamu memperbarui `LedBeat.exe` ke versi yang lebih baru, jalankan `LedBeat.exe --install-service` sebagai Administrator supaya salinan layanan di `C:\ProgramData\LedBeat\LedBeatService.exe` ikut diperbarui.
- **Hanya satu pengontrol EC dalam satu waktu.** Jangan menjalankan LED Beat versi lama yang memakai akses langsung (admin) bersamaan dengan layanan v1.1.0. Dua pengontrol yang berebut Super I/O indirect bisa membuat nilai register terbaca kacau.
- **Fn+F9 tetap berfungsi** dan bisa menimpa kontrol aplikasi sampai aplikasi menulis lagi. Di mode Beat/Pulsa aplikasi menulis ulang pada beat/update berikutnya (dan self-heal `GPCRA1` tiap 250 ms); di mode Manual, gerakkan slider atau klik Mati/Redup/Terang untuk menerapkan ulang.
- Jika LED tidak bereaksi: klik **Info EC**, pastikan `ZTIER` bit 1 = ON (`0x02`) dan chip terbaca `ITE IT5570 rev 0x02`. Coba **Tes Lampu**.
- Laptop dengan EC berbeda (chip ID selain `0x55 0x70`) belum didukung; register PWM bisa berbeda. Lihat bagian riset di atas.
- Pengaturan/preset tersimpan di `%APPDATA%\LedBeat\settings.json`. Hapus file tersebut untuk kembali ke default.
- Log layanan: `C:\ProgramData\LedBeat\service.log`. Log instalasi: `C:\ProgramData\LedBeat\install.log`. Status layanan: `Get-Service LedBeatEcService`.

## Lisensi & kredit

- Kode aplikasi: lisensi [MIT](LICENSE) — © 2026 **Joel Hukubun**.
- `LpcIO.bin` dari [namazso/PawnIO.Modules](https://github.com/namazso/PawnIO.Modules) (v0.2.12), lisensi **LGPL-2.1**; disertakan tanpa modifikasi sebagai modul signed PawnIO.
- [NAudio](https://github.com/naudio/NAudio) 2.2.1 — lisensi MIT.
- [System.ServiceProcess.ServiceController](https://www.nuget.org/packages/System.ServiceProcess.ServiceController) 7.0.0 dan [System.IO.Pipes.AccessControl](https://www.nuget.org/packages/System.IO.Pipes.AccessControl) 5.0.0 — lisensi MIT (.NET Foundation / dotnet/runtime).
- [PawnIO](https://pawnio.eu) — driver/loader eksternal, tidak didistribusikan ulang di repo ini.

Detail lisensi pihak ketiga ada di [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

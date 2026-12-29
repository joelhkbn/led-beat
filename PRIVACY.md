# Kebijakan Privasi LED Beat

LED Beat tidak mengumpulkan, menyimpan, atau mengirimkan data pribadi, telemetri, maupun riwayat penggunaan ke server mana pun.

- **Audio** hanya diproses secara lokal di laptop untuk mendeteksi beat/bass; tidak direkam dan tidak dikirim ke mana pun.
- **Pengaturan** disimpan lokal di `%APPDATA%\LedBeat\settings.json`.
- **Pengecekan update** hanya mengirim permintaan HTTPS biasa ke GitHub API untuk membaca nomor versi rilis terbaru; tidak menyertakan data pribadi.
- **Layanan EC** (`LedBeatEcService`) berjalan lokal di komputer yang sama untuk mengakses kontrol backlight keyboard; tidak membuka koneksi jaringan.

Jika ada pertanyaan tentang privasi, buka issue di [github.com/joelhkbn/led-beat/issues](https://github.com/joelhkbn/led-beat/issues).

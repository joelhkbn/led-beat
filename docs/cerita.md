# Cerita di balik LED Beat

Semua dimulai dari satu tombol kecil di keyboard: **Fn+F9**. Tombol itu mengatur backlight putih laptop ADVAN Work Plus 1701 dalam tiga level bawaan — mati, redup, terang. Iseng-iseng muncul pertanyaan: *kalau lampu ini bisa nyala redup-terang dengan halus, kenapa nggak dibuat ngikutin irama lagu aja?*

Ternyata jawabannya nggak ada di Google. Nggak ada dokumentasi publik untuk board ini. Jadi mau nggak mau, harus dibedah sendiri — dan di situlah bagian yang bikin deg-degan mulai.

Pertama, tabel ACPI di-dump, DSDT-nya dikompolasi pakai `iasl`, lalu dicari field yang berhubungan dengan keyboard backlight. Ketemu `KBLT` di OperationRegion `ERAX`. Sempat senang: "Oh, tinggal tulis register ini berarti?" Ternyata tidak. Menulis `KBLT` di EC RAM cuma mengubah angka status — LED fisiknya diam saja. Buntu.

Dari datasheet IT5570 yang tebalnya ratusan halaman, referensi komunitas Clevo/IT5570, dan sedikit keberuntungan, ketemu petunjuk bahwa LED keyboard sebenarnya digerakkan oleh **PWM hardware channel 1**: register `DCR1` di `0x1803`, dengan syarat pin GPA1 dimultiplex ke fungsi PWM lewat `GPCRA1` di `0x1611` dan clock PWM aktif di `ZTIER` di `0x1823`. EC-nya sendiri adalah **ITE IT5570E**, diakses lewat Super I/O indirect port `0x4E/0x4F`.

Nah, di sinilah rasa ngeri itu datang. Nulis low-level code ke register EC itu bukan seperti ngubah setting aplikasi. Setiap byte yang dikirim lewat port I/O adalah instruksi langsung ke chip yang mengatur laptop — salah alamat sedikit, bisa-bisa LED mati permanen, laptop hang, atau EC-nya ngambek dan nggak bisa dipulihkan tanpa cabut baterai. Apalagi buat akses port itu dipakai modul signed `LpcIO.bin` milik PawnIO; rasanya seperti dikasih kunci ke ruang kontrol reaktor nuklir tanpa manual. Sempat mikir berkali-kali: *ini beneran aman nggak ya? Kalau salah, siapa yang benerin?* Jadi semua tulis-menulis register dilakukan pelan-pelan, satu byte, sambil baca ulang alamat dan nilai berkali-kali.

Akhirnya momen penentuan: kirim `GPCRA1=0x00` lalu `DCR1=0xB8`. Lampu keyboard langsung nyala terang. Ganti `0x5C` — redup. `0x00` — mati. Dan karena PWM hardware-nya kontinu dari `0x00` sampai `0xB8`, ternyata terangnya bisa diatur jauh lebih halus daripada tiga level bawaan Fn+F9. Reaksinya waktu itu cuma satu: **"BERHASILLLLLL."** Campur lega, bangga, dan sedikit nggak percaya.

Tapi perjalanan belum selesai. Setelah itu dibangun aplikasi Windows WinForms .NET 7 `LedBeat`: tangkap audio sistem lewat WASAPI loopback (atau mikrofon), deteksi beat, lalu kendalikan LED lewat PawnIO. Versi pertama jalan, tapi feedback-nya jujur saja bikin kena mental: *"kedipannya agak kasar ya, trus off beat juga, gak fading2 gitu."* Oke, berarti belum selesai.

Mulailah babak tes bolak-balik. Audio capture diganti ke buffer low-latency 20 ms supaya responsnya nggak telat. Detektor beat yang tadinya sederhana dibongkar total dan diganti memakai **FFT spectral flux** di band 35–170 Hz dengan hop ~5 ms, threshold adaptif, dan rising-edge. Kedipan on/off diganti jadi **fade out halus** dengan kurva smoothstep, dan mode Pulsa Bass dikasih envelope fast-attack / slow-release. Tiap perubahan diuji dengan sinyal sintetis di unit test, lalu dicoba lagi ke lagu beneran. Kadang masih meleset, kadang terlalu sensitif, kadang fade-nya terasa kurang pas — bolak-balik terus sampai terasa "klik".

Setelah rasa gerakannya beres, giliran tampilan. UI pertama terlihat kaku, lalu dirombak ke tema navy–gold dengan kartu kaca, ikon vektor, slider dan dropdown custom, visualizer bertingkat, dan font **Segoe UI Variable** yang lebih lembut. Ditambah fitur **simpan preset** dan autosave pengaturan, supaya semua setelan nggak perlu diatur ulang tiap buka aplikasi. Nama kreator juga dicantumkan di footer: **Dibuat oleh Joel Hukubun**.

Terakhir, QA dulu sebelum rilis: unit test beat detector lolos semua, `--audio-test` menunjukkan loopback 48 kHz dengan rata-rata callback 16 ms, `--diag` membaca EC dengan benar, `--test-blink` menyalakan-mematikan LED lalu mengembalikan state awal dengan aman, dan uji UI memastikan slider serta preset tersimpan dengan benar. Baru setelah itu semuanya di-push ke GitHub dan dirilis sebagai **LED Beat v1.0.0** — dari satu tombol Fn+F9, lewat rasa ngeri nulis register EC, tes bolak-balik, sampai akhirnya selesai dan bisa dipakai. Total pengerjaan sekitar **1 jam 16 menit**, **44,9 juta token**, dan biaya tercatat **$0** di lingkungan Capy.

**Dibuat oleh Joel Hukubun** · [github.com/joelhkbn/led-beat](https://github.com/joelhkbn/led-beat)

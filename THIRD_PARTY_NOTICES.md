# Third-Party Notices

LED Beat memanfaatkan komponen pihak ketiga berikut:

## LpcIO.bin (PawnIO.Modules)

- **Sumber:** https://github.com/namazso/PawnIO.Modules (rilis v0.2.12)
- **Lisensi:** GNU Lesser General Public License v2.1 (LGPL-2.1)
- **Penggunaan:** modul signed PawnIO yang disematkan (embedded) tanpa modifikasi di dalam `LedBeat.exe` sebagai resource `LedBeat.LpcIO.bin`, dipakai untuk mengakses Super I/O indirect port EC ITE.
- **Kode sumber modul:** tersedia di repositori PawnIO.Modules di atas.

## NAudio 2.2.1

- **Sumber:** https://github.com/naudio/NAudio
- **Lisensi:** MIT License — Copyright (c) Mark Heath
- **Penggunaan:** tangkapan audio WASAPI loopback / mikrofon (`NAudio` NuGet package).

## System.ServiceProcess.ServiceController 7.0.0

- **Sumber:** https://www.nuget.org/packages/System.ServiceProcess.ServiceController
- **Lisensi:** MIT License — .NET Foundation / dotnet/runtime
- **Penggunaan:** mengelola dan memeriksa layanan Windows `LedBeatEcService` (install/start/stop/status).

## System.IO.Pipes.AccessControl 5.0.0

- **Sumber:** https://www.nuget.org/packages/System.IO.Pipes.AccessControl
- **Lisensi:** MIT License — .NET Foundation / dotnet/runtime
- **Penggunaan:** mengatur ACL named pipe `LedBeat.Ec.v1` agar pengguna non-admin bisa tersambung ke layanan EC dengan aman.

## Lucide Icons — audio-lines

- **Sumber:** https://lucide.dev/icons/audio-lines · https://github.com/lucide-icons/lucide
- **Lisensi:** ISC License — Copyright (c) 2026 Lucide Icons and Contributors
- **Penggunaan:** geometri ikon `audio-lines` dipakai sebagai glyph ikon aplikasi `LedBeat\Resources\app.ico`, dirender ulang dalam warna emas di atas tile navy oleh `tools/make-icon.ps1`.

```
ISC License

Copyright (c) 2026 Lucide Icons and Contributors

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
```

## PawnIO

- **Sumber:** https://pawnio.eu
- **Penggunaan:** driver/loader eksternal yang harus terpasang di sistem pengguna (`PawnIOLib.dll` di `C:\Program Files\PawnIO\`). Tidak didistribusikan ulang di repositori ini maupun di dalam `LedBeat.exe`.

## .NET 7 Runtime

- **Sumber:** https://dotnet.microsoft.com
- **Lisensi:** MIT License
- **Penggunaan:** runtime .NET 7 (framework-dependent single-file build; runtime tidak dibundel ke dalam `LedBeat.exe`).

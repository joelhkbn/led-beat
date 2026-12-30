# Panduan pengajuan SignPath Foundation untuk LED Beat

Repo sudah disiapkan untuk syarat SignPath Foundation:
- Lisensi MIT, repo publik: https://github.com/joelhkbn/led-beat
- Kebijakan code signing: [code-signing-policy.md](code-signing-policy.md)
- Kebijakan privasi: [PRIVACY.md](../PRIVACY.md)
- CI build: `.github/workflows/build.yml` (sudah sukses di GitHub Actions)
- Workflow signing: `.github/workflows/sign-release.yml`

## 1. Isi formulir pengajuan

Buka **https://signpath.org/apply.html** lalu isi:

| Kolom | Isi |
|---|---|
| Name | `LED Beat` |
| Handle | `led-beat` (atau `joelhkbn-led-beat` bila diminta unik) |
| Type | `Program` |
| License | `MIT` (https://opensource.org/licenses/MIT) |
| Repository URL | `https://github.com/joelhkbn/led-beat` |
| Homepage URL | `https://github.com/joelhkbn/led-beat` |
| Download URL | `https://github.com/joelhkbn/led-beat/releases` |
| Privacy Policy URL | `https://github.com/joelhkbn/led-beat/blob/main/PRIVACY.md` |
| Tagline | `LED Beat — Lampu keyboard mengikuti irama lagu` |
| Description | `LED Beat is a Windows desktop application that controls the keyboard backlight of the ADVAN Work Plus 1701 laptop (ITE IT5570E embedded controller) so the light follows the rhythm of music, pulses with bass, or can be set manually.` |
| Reputation | Isi jujur: jumlah unduhan rilis GitHub, star/fork, dan tautan repo; proyek open source MIT milik Joel Hukubun. |
| User Full Name | `Joel Hukubun` |
| User Email | email GitHub/akunmu yang aktif |
| Build System | `GitHub Actions` |
| Terms | ketik persis: `I hereby accept the terms of use` |

Catatan: SignPath memverifikasi bahwa binary dibangun dari repo publik ini lewat GitHub Actions; jangan pakai build lokal untuk signing.

## 2. Setelah disetujui SignPath

1. Terima undangan SignPath.io dan pasang **SignPath GitHub App** untuk repo `joelhkbn/led-beat` (hanya akses repo ini).
2. Di SignPath.io, pastikan project `led-beat` terhubung ke trusted build system **GitHub.com**; buat signing policy (misal `release-signing`) dan artifact configuration default (upload sample artifact `LedBeat.exe` dari workflow `Build` untuk generate konfigurasi ZIP + PE; root-nya zip-file berisi `LedBeat.exe`).
3. Di GitHub repo → **Settings → Secrets and variables → Actions**:
   - Secret: `SIGNPATH_API_TOKEN` (API token dari SignPath.io dengan izin submitter)
   - Variables:
     - `SIGNPATH_ORGANIZATION_ID`
     - `SIGNPATH_PROJECT_SLUG` (misal `led-beat`)
     - `SIGNPATH_SIGNING_POLICY_SLUG` (misal `release-signing`)
4. Jalankan workflow **Sign release** (Actions → Sign release → Run workflow) pada branch/tag rilis terbaru (`v1.3.0`). Workflow akan build dari source, upload artifact, meminta SignPath menandatangani, lalu memverifikasi `Get-AuthenticodeSignature` harus `Valid`.
5. Unduh artifact **LedBeat-signed** (`LedBeat.exe` + `.sha256`), lalu ganti asset `LedBeat.exe` di release terbaru dan perbarui catatan rilis dengan SHA-256 baru serta status **Signed by SignPath Foundation**.

Setelah rilis ditandatangani, Windows SmartScreen akan mengenali publisher tepercaya (SignPath Foundation) dan tidak lagi menampilkan "Unknown publisher".

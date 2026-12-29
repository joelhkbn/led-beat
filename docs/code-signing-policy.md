# Code signing policy

Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).

LED Beat is an MIT-licensed open-source project. Official Windows binaries are built from the source code in this repository by GitHub Actions and signed through SignPath.io.

- **Committers and reviewers:** [Joel Hukubun (@joelhkbn)](https://github.com/joelhkbn)
- **Approvers:** [Joel Hukubun (@joelhkbn)](https://github.com/joelhkbn)
- **Privacy policy:** [PRIVACY.md](../PRIVACY.md)
- **Panduan pengajuan SignPath:** [signpath-onboarding.md](signpath-onboarding.md)

## Verifikasi rilis

- Unduh hanya dari [GitHub Releases resmi](https://github.com/joelhkbn/led-beat/releases).
- Cocokkan SHA-256 yang tercantum di catatan rilis:
  ```powershell
  Get-FileHash .\LedBeat.exe -Algorithm SHA256
  ```
- Setelah rilis ditandatangani, status tanda tangan dapat diperiksa dengan:
  ```powershell
  Get-AuthenticodeSignature .\LedBeat.exe | Format-List Status, SignerCertificate
  ```
- Rilis yang belum ditandatangani akan ditandai jelas di catatan rilis. Peringatan SmartScreen pada rilis tanpa tanda tangan adalah peringatan reputasi, bukan indikasi malware.

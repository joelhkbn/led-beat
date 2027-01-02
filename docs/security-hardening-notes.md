# LED Beat security & safety hardening (Job #1 — P0/P1)

Status: implemented in source and verified only with offline mock/fixture tests. **No real EC/hardware, PawnIO driver, service install/start, registry write, UAC, live app, production service pipe, SCM query, or production update was executed.** Hardware validation, live-service identity validation, and a real signed release remain required before shipping.

## Scope shipped

### 1. Hardware allowlist & controller safety (fail-closed)

- `LedBeat/Ec/HardwareAllowlist.cs`: only documented board `IP3` / `ARN39-140H-YD` and EC `ITE IT5570E` ID pair `0x55 0x70` are accepted. Missing, empty, unknown, mismatched, or incomplete board/chip identity is rejected.
- `LedBeat/Ec/LedController.cs`: reads/validates board identity **before** loading PawnIO; chip identification is read-only; operational commands re-check board identity and reject stale/changed/erroring identity without writing. Duty values above `DutyMax (0xB8)` throw instead of silently clamping. Baseline (`GPCRA1`, `DCR1`, `KBLT`, board/chip identity) is persisted before the first write; `EndControl`, `Dispose`, disconnect cleanup, and startup recovery restore `DCR1` then `GPCRA1`; baseline is cleared only after both restores succeed. Failed restore keeps the baseline and blocks further writes until recovery succeeds. Test-pattern failures still attempt restore. Controller write-rate limit is bounded; restore writes remain allowed.
- `LedBeat/Ec/EcStateStore.cs`: atomic file baseline store (`%ProgramData%\LedBeat\ec-baseline.json` in production) and in-memory store for tests. Corrupt/mismatched baseline fails closed.
- `LedBeat/Ec/EcTransport.cs`: injectable transport (`IEcTransport`) with production PawnIO implementation; tests use mocks only.

### 2. EC service / named pipe hardening

- `LedBeat/Ec/ServiceSecurity.cs`:
  - Pipe DACL grants only `SYSTEM` (FullControl) and the configured operator user SID (ReadWrite). No `AuthenticatedUsers`, `Everyone`, `BuiltinAdministrators`, `BuiltinUsers`, or `INTERACTIVE` blanket access. Blanket/well-known SIDs are rejected as operator SID.
  - Per-connection authorization uses `GetNamedPipeClientProcessId` + impersonation username → SID, accepts only the configured operator user SID or `SYSTEM`, and rejects remote/unknown/wrong-principal connections before reading any command.
  - Bounded protocol I/O: max 128-byte command line, strict printable ASCII, max 4096-byte response lines, per-line idle timeout (30 s), write timeout (5 s), no unbounded `ReadLineAsync`.
  - Per-connection command token bucket rate limit (120/s, burst 60 by default).
  - `operator.sid` stored atomically under the secured data directory.
- `LedBeat/Ec/EcServiceHost.cs`:
  - Startup validates operator SID, opens controller, runs baseline recovery, and only then accepts connections.
  - Strict command allowlist with exact argument counts and uppercase command names. `DUTY`/`FORCE` duty must be plain decimal `0..0xB8`; rejected commands never reach the controller.
  - Explicit ownership: `DUTY`, `FORCE`, `OFF`, `TEST`, and `END` require an active `BEGIN` by the same connection. `BEGIN` no longer silently takes over another owner; repeated `BEGIN` by the same owner is idempotent. `END` and disconnect cleanup release ownership and restore baseline. Replay after `END` is rejected.
  - Single active client by default; while a client is connected no next listening pipe instance is created, so a second client is refused/busy. `TEST` logs are bounded/sanitized.
  - Injectable options/factory/authorizer/clock/log for offline tests; production `WriteLog` unchanged.
- `LedBeat/Ec/EcClient.cs`: `PipeEcClient` now auto-sends `BEGIN` before `DUTY`/`FORCE`/`OFF`/`TEST` when it does not yet own control, tracks ownership, ends auto-started test control, and sends `END` on dispose when still controlling.
- `LedBeat/Ec/ServiceInstaller.cs`: secure data directory ACL (inheritance disabled; `SYSTEM` + `Administrators` FullControl only), atomic service executable copy with backup, target-path validation under the data directory, quoted `binPath`, and `operator.sid` provisioning. Installer is **not executed** by tests.

### 3. Signed release verification, secure staging, and rollback

- `LedBeat/Update/ReleaseTrust.cs`:
  - Detached manifest signature envelope (`LedBeat.manifest.sig`): JSON `{ "keyId", "alg": "ES256", "signature": "<base64 ECDSA P-256 IEEE P1363 over raw manifest bytes>" }`.
  - Trust store with key validity windows (`NotBefore`/`NotAfter`) and revocation list (`RevokedKeyIds`). Unknown/revoked/expired/not-yet-valid signer, malformed/empty signature, wrong signature length, or tampered manifest all fail closed.
  - Manifest JSON (strict schema, no unknown fields): `schema=1`, `product="led-beat"`, `version`, `tag="v"+version`, `architecture="win-x64"`, `assetName="LedBeat.exe"`, `sha256` (64 hex), `size`, `issuedAt`. Version must match the release tag and be strictly newer than the installed version (rollback/replay rejected); asset size must match the GitHub release asset size.
  - **Production trust store is intentionally empty (`ReleaseTrustStore.Production.Keys.Count == 0`) while SignPath/real signing key is pending.** Therefore update activation fails closed with `trust-unavailable` and a concise Indonesian reason; there is no unsigned/offline/env bypass.
- `LedBeat/Update/UpdateChecker.cs`:
  - Release check requires official `https://github.com/joelhkbn/led-beat/...` asset URLs, rejects draft/prerelease/non-semver tags/duplicate or missing assets, bounds API JSON (256 KiB), manifest (16 KiB), signature (4 KiB), and asset size (100 MB). Redirects are disabled by default and only HTTPS official GitHub asset redirect hosts are allowed.
  - Downloads verify signed manifest/hash/size again, stage under an ACL-restricted directory (`SYSTEM` + current user only; inheritance disabled; reparse points rejected), stream with a hard size cap, compute SHA-256 while writing, compare in constant time, delete partial files on failure, and atomically move only after verification.
  - Self-update requires an expected SHA-256 (old hash-less overload fails closed), verifies staged file hash/path under staging, writes a restricted PowerShell apply script that re-checks SHA-256, uses atomic `File.Replace` with backup, rolls back from backup on failure, and never falls back to launching the temp/new file.
  - UI (`MainForm.cs`): update flow verifies hash after download and passes hash to launcher; manual check shows concise `Update ditolak:` reason. Since production trust is empty, no production update can be offered/downloaded until trust material is provisioned.
- Test fixture signing keys are generated at runtime only inside `LedBeat.SecurityTests`; no production key/secret exists in the repository.

### 4. Mutual trust before pipe commands (client verifies server)

- `LedBeat/Ec/PipeServerTrust.cs`: client-side server identity verification using documented Windows APIs, bound to the connected pipe handle and OS/SCM evidence (never pipe name, PID/claimed identity, or server response strings alone):
  - `GetNamedPipeServerProcessId` on the connected `SafePipeHandle` gives the actual server PID for that pipe instance.
  - SCM (`OpenSCManagerW` with `SC_MANAGER_CONNECT`, `OpenServiceW` with `SERVICE_QUERY_STATUS | SERVICE_QUERY_CONFIG`, `QueryServiceStatusEx`, `QueryServiceConfigW`) provides OS-authoritative service state, type, PID, configured binary command line, and start account.
  - `OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION)` + `GetProcessId`, `QueryFullProcessImageNameW`, `GetProcessTimes`, `GetExitCodeProcess`, and `ProcessIdToSessionId` verify the live process image, creation time (PID reuse pin), liveness, and service session 0.
  - Required service identity: `LedBeatEcService`, `SERVICE_WIN32_OWN_PROCESS`, `SERVICE_RUNNING`, start account `LocalSystem` (or documented null/empty = LocalSystem / `NT AUTHORITY\LocalSystem`), SCM PID == pipe server PID, service command line exactly quoted `%ProgramData%\LedBeat\LedBeatService.exe --service`, process image path equals expected executable, session 0, alive, creation time present. The expected executable path lives in the installer ACL-protected data directory (`SYSTEM` + `Administrators` FullControl; inheritance disabled).
  - `PipeEcClient` performs verification after `Connect` and before creating readers/writers or sending/receiving any byte. It revalidates before every command write and again before accepting a response; `RunTestPattern` revalidates before writing and before each response line. Verification is fail-closed on mismatch, missing/unavailable evidence, SCM unavailable/access denied, process access denied/missing, service not running, wrong principal/type/binary/image/session, PID reuse/identity change, expired/inconsistent snapshot, clock anomaly, or trust fault. A trust fault marks the client faulted, closes the pipe, blocks later commands, and skips `END` on dispose (no bytes to untrusted server). Reconnect always starts a fresh verification.
  - Trust lease (default 5 s) never extends trust by itself: every command captures fresh evidence; an expired lease requires fresh full proof, and if fresh proof fails the client fails closed. `PipeEcClient` additionally rejects a verifier-returned snapshot whose PID, creation time, executable path, or lease is inconsistent/expired.
  - `EcClient.Open`: service trust/verification failure (including SCM unavailable) propagates `PipeServerTrustException` with no direct/standalone fallback. Direct PawnIO mode is allowed only when no pipe answers **and** SCM confirms the service is `NotInstalled` (existing standalone functionality preserved; never used as a fallback for trust failure, installed-but-unavailable service, or SCM failure). `TryOpenService` reports concise error; `ServiceInstaller.IsServiceAvailable` is trust-aware (throws trust failure instead of returning false), and `Program`/UI fail closed without prompting UAC/install on trust failure.
  - UI shows concise `Layanan EC ditolak: ...` / `Layanan EC tidak tepercaya: ...` messages without install prompt. No higher privilege, broad impersonation (client remains `TokenImpersonationLevel.Identification`), credential read, ACL change, or server client-auth removal was introduced; server-side ACL/principal/ownership remains unchanged.
  - Test seams are internal and isolated: `PipeEcClient.ConnectToPipeForTests` requires an explicit verifier, `EcClient.OpenWithDependenciesForTests` requires explicit dependency delegates, and production public APIs hardcode `PipeServerTrustPolicy.Production` + `WindowsPipeServerEvidenceSource`; there is no public/config/env bypass.
- Known least-privilege boundary: ordinary interactive users are documented by Microsoft to receive SCM connect + service query config/status by default; `PROCESS_QUERY_LIMITED_INFORMATION` is the documented least privilege for process image/exit/times. On a real v1.2.2 service installation the default LocalSystem process DACL denied `OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION)` to the non-admin operator, producing `process-access-denied` (fail-closed). Fix: `LedBeat/Ec/ServiceProcessSecurity.cs` now adds one explicit ACE for the configured operator SID with `PROCESS_QUERY_LIMITED_INFORMATION` (0x1000) only to the service process DACL during production `EcServiceHost.Start()`, preserving all existing process ACEs and granting no write/terminate/dup-handle or group access. This takes effect after the service binary is updated via `LedBeat.exe --install-service` (admin); old installed services must be updated once. Verified offline by reading back the process DACL (existing ACEs preserved, only operator query-limited added, idempotent, invalid SID/handle rejected); live service reinstall was not executed by the agent.

## Test evidence (offline, this machine)

Run from canonical repo `D:\ChatGPT\led-keyboard-workplus`:

```powershell
dotnet build LedBeat/LedBeat.csproj -c Release
dotnet run --project LedBeat.Tests -c Release
dotnet run --project LedBeat.SecurityTests/LedBeat.SecurityTests.csproj -c Release
```

- `LedBeat` Release build: 0 warnings, 0 errors.
- Existing beat detector selftest: 5/5 PASS, `SELFTEST OK`.
- Baseline regression: **72/72 PASS** (5/5 beat selftest + all 67 previous security tests).
- `LedBeat.SecurityTests`: **87/87 PASS** = 67 previous tests + 18 mutual-trust tests + 2 service-process-ACL tests (operator limited-query ACE only, existing ACEs preserved, idempotence, invalid SID/handle rejected), covering trusted expected server fixture, correct pipe name with different service/process PID, untrusted principal/executable/process/session/state, unavailable evidence/SCM unavailable/access denied/process missing, trust change before command, PID reuse/process death, lease expiry/fresh-proof failure, expired/inconsistent snapshot, clock anomaly, trust failure during response, reconnect isolation, no END after trust fault, no fallback on trust/SCM/installed/INFO failure, explicit standalone only when SCM confirms NotInstalled, and helper/policy validation. All pipes are unique dummy names (`LedBeat.Test.<guid>`) with mock metadata; all temp dirs use `D:\Codex\led-security-tests`; no production pipe name, SCM query, ProgramData, registry, PawnIO, network, PowerShell launch, or real service is used. Production Windows API verifier path is compile-only here.

## Limitations / residual items before release

- **Not hardware-validated.** Real DMI values for `BaseBoardManufacturer`/`BaseBoardProduct` must be confirmed on the supported ADVAN Work Plus 1701 (`IP3` / `ARN39-140H-YD`) before release. If firmware reports different strings, update only the allowlist using trusted evidence; do not loosen to wildcard/unknown.
- **Production signing trust not provisioned.** SignPath is still pending; the production trust store must remain empty until a real signing public key is established through an approved release-signing process and embedded in the app (never fetched from the update channel/env). Release artifacts need `LedBeat.manifest.json` + `LedBeat.manifest.sig` alongside `LedBeat.exe`.
- **Service upgrade requires reinstall.** Existing installations do not have `operator.sid`; the hardened service fails closed until reinstalled/updated with the new installer (which creates `operator.sid` and secures `%ProgramData%\LedBeat`). Reinstall has not been executed here.
- **Operator SID capture.** The installer stores the SID of the elevated user running install. If UAC elevation uses a separate administrator account rather than the daily-driver account, the daily user will be denied by design (fail-closed); future improvement is to capture the interactive console user SID before elevation.
- **Pipe server identity / squatting gate.** Client-side verification is implemented and enforced in code/offline tests (pipe-handle PID + SCM service status/config/PID/principal + process image/creation/liveness/session + per-command revalidation; forged/wrong-principal/wrong-process pipe is rejected before any command byte). A real v1.2.2 service installation exposed the documented `process-access-denied` blocker; the service now grants the operator SID `PROCESS_QUERY_LIMITED_INFORMATION` only on its own process via `ServiceProcessSecurity` (verified offline by DACL readback). Remaining caveats: (a) the updated service binary must be installed/updated once with `LedBeat.exe --install-service` (admin) before the live path succeeds; (b) executable ACL is not independently re-read by the ordinary client because `%ProgramData%\LedBeat` intentionally excludes ordinary users (client binds SCM-configured trusted path + kernel-reported image path); (c) live reinstall/verification against the actual service process has not been executed by the agent. No remote pipe access is granted; server-side client auth remains enforced.
- **Pattern restore failure.** If a restore write itself fails during `RunTestPattern`, the baseline remains persisted and service disconnect/`END`/restart recovery retries; the hardware may be in an intermediate state until that recovery succeeds.
- **KBLT** is captured in baseline for diagnostics but not written during restore (controller never modifies KBLT; ACPI mirror only).
- `TEST` logs are collected and returned as bounded lines after the test completes rather than streamed live; behavior is bounded but status updates during a service-backed test are delayed.
- This is targeted P0/P1 hardening with offline mock evidence, not a formal security certification or exhaustive penetration test.

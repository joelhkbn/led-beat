using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace LedBeat.Update;

public sealed class UpdateInfo
{
    public string VersionTag { get; init; } = "";
    public Version Version { get; init; } = new(0, 0, 0);
    public string VersionText => $"{Version.Major}.{Version.Minor}.{Version.Build}";
    public string ReleaseName { get; init; } = "";
    public string ReleaseUrl { get; init; } = "";
    public string DownloadUrl { get; init; } = "";
    public long DownloadSize { get; init; }
    public string Body { get; init; } = "";
    public string Architecture { get; init; } = "";
    public string AssetName { get; init; } = "";
    public string Sha256 { get; init; } = "";
    public byte[] ManifestBytes { get; init; }
    public byte[] SignatureBytes { get; init; }
}

public sealed class UpdateOptions
{
    public ReleaseTrustStore TrustStore { get; set; } = ReleaseTrustStore.Production;
    public HttpMessageHandler HttpHandler { get; set; }
    public string StagingRoot { get; set; } = Path.Combine(Path.GetTempPath(), "LedBeatUpdate");
    public Version CurrentVersionOverride { get; set; }
    public Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.UtcNow;
    public int MaxRedirects { get; set; } = 5;
    public long MaxAssetBytes { get; set; } = 100L * 1024 * 1024;
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(20);
}

public static class UpdateStaging
{
    public static DirectorySecurity BuildDirectorySecurity(SecurityIdentifier currentUserSid)
    {
        if (currentUserSid == null) throw new ArgumentNullException(nameof(currentUserSid));
        if (currentUserSid.IsWellKnown(WellKnownSidType.WorldSid) ||
            currentUserSid.IsWellKnown(WellKnownSidType.AuthenticatedUserSid) ||
            currentUserSid.IsWellKnown(WellKnownSidType.BuiltinUsersSid) ||
            currentUserSid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) ||
            currentUserSid.IsWellKnown(WellKnownSidType.LocalSystemSid))
            throw new UpdateRejectedException("staging-acl", "SID pengguna staging tidak valid.");

        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(
            currentUserSid,
            FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        return security;
    }

    public static void EnsureSecureDirectory(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
            throw new UpdateRejectedException("staging-invalid", "Direktori staging update tidak valid.");
        string full = Path.GetFullPath(directory);
        try
        {
            if (Directory.Exists(full))
            {
                var existing = new DirectoryInfo(full);
                if ((existing.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new UpdateRejectedException("staging-invalid", "Direktori staging tidak boleh berupa reparse point.");
            }
            else
            {
                Directory.CreateDirectory(full);
            }
            SecurityIdentifier sid;
            using (var identity = WindowsIdentity.GetCurrent())
                sid = identity.User;
            var info = new DirectoryInfo(full);
            info.SetAccessControl(BuildDirectorySecurity(sid));
        }
        catch (UpdateRejectedException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new UpdateRejectedException("staging-acl", "Gagal mengamankan direktori staging update: " + ex.Message);
        }
    }
}

public static class UpdateChecker
{
    private const string Repo = "joelhkbn/led-beat";
    private const string LatestApi = "https://api.github.com/repos/" + Repo + "/releases/latest";
    private const string AssetName = "LedBeat.exe";
    private const string ManifestAssetName = "LedBeat.manifest.json";
    private const string SignatureAssetName = "LedBeat.manifest.sig";
    private const int MaxReleaseJsonBytes = 256 * 1024;
    private static readonly string[] AllowedAssetRedirectHosts =
    {
        "release-assets.githubusercontent.com",
        "objects.githubusercontent.com",
        "github-releases.githubusercontent.com"
    };

    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    public static string CurrentVersionText => $"{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    public static Task<UpdateInfo> CheckLatestAsync(CancellationToken ct = default)
        => CheckLatestAsync(new UpdateOptions(), ct);

    public static async Task<UpdateInfo> CheckLatestAsync(UpdateOptions options, CancellationToken ct = default)
    {
        options ??= new UpdateOptions();
        Version current = options.CurrentVersionOverride ?? CurrentVersion;
        using var client = CreateClient(options);

        string json;
        using (var resp = await GetApiAsync(client, options, ct).ConfigureAwait(false))
        {
            EnsureSuccess(resp, "release-api");
            byte[] bytes = await ReadBoundedAsync(resp, MaxReleaseJsonBytes, "release-api", ct).ConfigureAwait(false);
            json = Encoding.UTF8.GetString(bytes);
        }

        string tag;
        Version latest;
        string downloadUrl;
        long assetSize;
        string releaseName;
        string body;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new UpdateRejectedException("release-malformed", "Metadata rilis tidak valid.");
            if (root.TryGetProperty("draft", out var draftEl) && draftEl.ValueKind == JsonValueKind.True)
                throw new UpdateRejectedException("release-draft", "Rilis draft tidak boleh dipakai untuk update.");
            if (root.TryGetProperty("prerelease", out var preEl) && preEl.ValueKind == JsonValueKind.True)
                throw new UpdateRejectedException("release-prerelease", "Rilis prerelease tidak diizinkan untuk update.");
            tag = root.TryGetProperty("tag_name", out var tagEl) && tagEl.ValueKind == JsonValueKind.String
                ? tagEl.GetString()?.Trim() ?? "" : "";
            latest = ReleaseSignatureVerifier.ParseStrictVersion(tag);
            if (latest == null)
                throw new UpdateRejectedException("tag-invalid", "Tag rilis tidak valid atau tidak resmi.");
            releaseName = root.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String
                ? (nm.GetString() ?? "") : "";
            if (releaseName.Length > 200) releaseName = releaseName.Substring(0, 200);
            body = root.TryGetProperty("body", out var bd) && bd.ValueKind == JsonValueKind.String
                ? (bd.GetString() ?? "") : "";
            if (body.Length > 20000) body = body.Substring(0, 20000);

            if (latest.CompareTo(current) <= 0)
                return null;

            var assets = new Dictionary<string, (string url, long size)>(StringComparer.Ordinal);
            if (!root.TryGetProperty("assets", out var assetsEl) || assetsEl.ValueKind != JsonValueKind.Array)
                throw new UpdateRejectedException("release-assets-missing", "Rilis tidak memiliki daftar aset.");
            foreach (var a in assetsEl.EnumerateArray())
            {
                if (a.ValueKind != JsonValueKind.Object) continue;
                string name = a.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
                if (name == null) continue;
                if (name != AssetName && name != ManifestAssetName && name != SignatureAssetName) continue;
                if (assets.ContainsKey(name))
                    throw new UpdateRejectedException("release-assets-duplicate", "Aset rilis duplikat: " + name);
                string url = a.TryGetProperty("browser_download_url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null;
                long size = 0;
                if (a.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number)
                    s.TryGetInt64(out size);
                assets[name] = (url ?? "", size);
            }

            if (!assets.TryGetValue(AssetName, out var payloadAsset))
                throw new UpdateRejectedException("asset-missing", "Aset LedBeat.exe tidak ditemukan pada rilis.");
            if (!assets.ContainsKey(ManifestAssetName) || !assets.ContainsKey(SignatureAssetName))
                throw new UpdateRejectedException("unsigned",
                    $"Rilis {tag} belum ditandatangani (SignPath pending), jadi update otomatis dinonaktifkan. " +
                    $"Unduh manual dari https://github.com/{Repo}/releases/tag/{tag} lalu cocokkan SHA-256.");
            downloadUrl = payloadAsset.url;
            assetSize = payloadAsset.size;
            if (!IsOfficialReleaseAssetUrl(downloadUrl, tag, AssetName))
                throw new UpdateRejectedException("url-not-allowed", "URL unduhan aset bukan URL rilis resmi.");
            if (assetSize < ReleaseSignatureVerifier.MinAssetSize || assetSize > options.MaxAssetBytes)
                throw new UpdateRejectedException("size-invalid", "Ukuran aset rilis tidak valid.");
            ValidateManifestAssetUrl(assets[ManifestAssetName], tag, ManifestAssetName, ReleaseSignatureVerifier.MaxManifestBytes);
            ValidateManifestAssetUrl(assets[SignatureAssetName], tag, SignatureAssetName, ReleaseSignatureVerifier.MaxSignatureBytes);

            byte[] manifestBytes;
            byte[] signatureBytes;
            using (var manifestResp = await GetAssetAsync(client, assets[ManifestAssetName].url, options, ct).ConfigureAwait(false))
            {
                EnsureSuccess(manifestResp, "manifest-download");
                manifestBytes = await ReadBoundedAsync(manifestResp, ReleaseSignatureVerifier.MaxManifestBytes, "manifest-download", ct).ConfigureAwait(false);
            }
            using (var sigResp = await GetAssetAsync(client, assets[SignatureAssetName].url, options, ct).ConfigureAwait(false))
            {
                EnsureSuccess(sigResp, "signature-download");
                signatureBytes = await ReadBoundedAsync(sigResp, ReleaseSignatureVerifier.MaxSignatureBytes, "signature-download", ct).ConfigureAwait(false);
            }

            var manifest = ReleaseSignatureVerifier.ParseAndVerifyManifest(
                manifestBytes, signatureBytes, options.TrustStore, options.Clock(),
                tag, latest, current, assetSize, AssetName);

            return new UpdateInfo
            {
                VersionTag = tag,
                Version = latest,
                ReleaseName = releaseName,
                ReleaseUrl = $"https://github.com/{Repo}/releases/tag/{tag}",
                DownloadUrl = downloadUrl,
                DownloadSize = manifest.Size,
                Body = body,
                Architecture = manifest.Architecture,
                AssetName = manifest.AssetName,
                Sha256 = manifest.Sha256,
                ManifestBytes = manifestBytes,
                SignatureBytes = signatureBytes
            };
        }
        catch (UpdateRejectedException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new UpdateRejectedException("release-malformed", "Metadata rilis tidak dapat dibaca: " + ex.Message);
        }
    }

    private static void ValidateManifestAssetUrl((string url, long size) asset, string tag, string name, int maxBytes)
    {
        if (!IsOfficialReleaseAssetUrl(asset.url, tag, name))
            throw new UpdateRejectedException("url-not-allowed", $"URL aset {name} bukan URL rilis resmi.");
        if (asset.size <= 0 || asset.size > maxBytes)
            throw new UpdateRejectedException("size-invalid", $"Ukuran aset {name} tidak valid.");
    }

    public static Task DownloadAssetAsync(UpdateInfo info, string destination, IProgress<double> progress = null, CancellationToken ct = default)
        => DownloadAssetAsync(info, destination, progress, new UpdateOptions(), ct);

    public static async Task DownloadAssetAsync(UpdateInfo info, string destination, IProgress<double> progress,
        UpdateOptions options, CancellationToken ct = default)
    {
        options ??= new UpdateOptions();
        if (info == null) throw new UpdateRejectedException("info-missing", "Informasi update tidak tersedia.");
        Version current = options.CurrentVersionOverride ?? CurrentVersion;
        if (info.ManifestBytes == null || info.SignatureBytes == null)
            throw new UpdateRejectedException("unsigned", "Update tidak memiliki manifest bertanda tangan; unduhan ditolak.");
        if (!IsOfficialReleaseAssetUrl(info.DownloadUrl, info.VersionTag, AssetName))
            throw new UpdateRejectedException("url-not-allowed", "URL unduhan aset bukan URL rilis resmi.");
        var manifest = ReleaseSignatureVerifier.ParseAndVerifyManifest(
            info.ManifestBytes, info.SignatureBytes, options.TrustStore, options.Clock(),
            info.VersionTag, info.Version, current, info.DownloadSize, AssetName);
        if (!string.Equals(manifest.Sha256, ReleaseSignatureVerifier.NormalizeSha256(info.Sha256), StringComparison.Ordinal) ||
            manifest.Size != info.DownloadSize || manifest.Tag != info.VersionTag ||
            !string.Equals(manifest.AssetName, info.AssetName ?? AssetName, StringComparison.Ordinal))
            throw new UpdateRejectedException("manifest-mismatch", "Informasi update tidak cocok dengan manifest bertanda tangan.");

        string stagingRoot = Path.GetFullPath(options.StagingRoot);
        string fullDest = Path.GetFullPath(destination);
        string prefix = stagingRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!fullDest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new UpdateRejectedException("staging-invalid", "Tujuan unduhan harus berada di direktori staging update.");

        string destDir = Path.GetDirectoryName(fullDest);
        if (string.IsNullOrEmpty(destDir))
            throw new UpdateRejectedException("staging-invalid", "Direktori tujuan unduhan tidak valid.");
        UpdateStaging.EnsureSecureDirectory(stagingRoot);
        if (!string.Equals(destDir, stagingRoot, StringComparison.OrdinalIgnoreCase))
            UpdateStaging.EnsureSecureDirectory(destDir);

        string temp = fullDest + ".part." + Guid.NewGuid().ToString("N");
        try
        {
            using var client = CreateClient(options);
            using var resp = await GetAssetAsync(client, info.DownloadUrl, options, ct).ConfigureAwait(false);
            EnsureSuccess(resp, "asset-download");
            long? contentLength = resp.Content.Headers.ContentLength;
            if (contentLength.HasValue && contentLength.Value != manifest.Size)
                throw new UpdateRejectedException("size-mismatch", "Ukuran respons unduhan tidak cocok dengan manifest.");

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long total = 0;
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            using (var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > manifest.Size)
                        throw new UpdateRejectedException("size-mismatch", "Unduhan melebihi ukuran yang ditandatangani.");
                    await fs.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    hash.AppendData(buffer, 0, read);
                    progress?.Report(Math.Min(1.0, (double)total / manifest.Size));
                }
                await fs.FlushAsync(ct).ConfigureAwait(false);
                fs.Flush(true);
            }
            if (total != manifest.Size)
                throw new UpdateRejectedException("size-mismatch", "Unduhan tidak lengkap atau ukurannya tidak cocok.");

            byte[] actualHash = hash.GetHashAndReset();
            byte[] expectedHash = Convert.FromHexString(manifest.Sha256);
            if (actualHash.Length != expectedHash.Length ||
                !CryptographicOperations.FixedTimeEquals(actualHash, expectedHash))
                throw new UpdateRejectedException("hash-mismatch", "Hash file update tidak cocok dengan manifest bertanda tangan.");

            File.Move(temp, fullDest, true);
        }
        catch (UpdateRejectedException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new UpdateRejectedException("download-failed", "Gagal mengunduh update: " + ex.Message);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }

    public static bool VerifyDownloadedVersion(string path, Version expected)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length < 100_000) return false;
            var vi = FileVersionInfo.GetVersionInfo(path);
            return vi.FileMajorPart == expected.Major &&
                   vi.FileMinorPart == expected.Minor &&
                   vi.FileBuildPart == expected.Build;
        }
        catch
        {
            return false;
        }
    }

    public static bool VerifyDownloadedHash(string path, string expectedSha256, long expectedSize)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
            var fi = new FileInfo(path);
            if (fi.Length != expectedSize) return false;
            string normalized = ReleaseSignatureVerifier.NormalizeSha256(expectedSha256);
            using var fs = File.OpenRead(path);
            byte[] actual = SHA256.HashData(fs);
            byte[] expected = Convert.FromHexString(normalized);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch
        {
            return false;
        }
    }

    public static bool LaunchSelfUpdate(string newExePath, string targetExePath, out string error)
    {
        error = "Hash verifikasi wajib untuk update; peluncuran ditolak.";
        return false;
    }

    public static bool LaunchSelfUpdate(string newExePath, string targetExePath, string expectedSha256, out string error,
        UpdateOptions options = null)
    {
        error = null;
        try
        {
            options ??= new UpdateOptions();
            if (string.IsNullOrWhiteSpace(expectedSha256))
                throw new UpdateRejectedException("hash-invalid", "Hash verifikasi update tidak tersedia.");
            string normalizedHash = ReleaseSignatureVerifier.NormalizeSha256(expectedSha256.Trim());
            if (string.IsNullOrWhiteSpace(newExePath) || !File.Exists(newExePath))
                throw new UpdateRejectedException("staged-missing", "File update yang sudah diverifikasi tidak ditemukan.");
            if (string.IsNullOrWhiteSpace(targetExePath) || !File.Exists(targetExePath))
                throw new UpdateRejectedException("target-missing", "Lokasi aplikasi target tidak ditemukan.");

            string stagingRoot = Path.GetFullPath(options.StagingRoot);
            string fullNew = Path.GetFullPath(newExePath);
            string prefix = stagingRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!fullNew.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new UpdateRejectedException("staging-invalid", "File update harus berada di direktori staging yang aman.");
            UpdateStaging.EnsureSecureDirectory(stagingRoot);
            if (!VerifyDownloadedHash(fullNew, normalizedHash, new FileInfo(fullNew).Length))
                throw new UpdateRejectedException("hash-mismatch", "Hash file staging tidak cocok sebelum pemasangan.");

            string script = BuildApplyUpdateScript(fullNew, Path.GetFullPath(targetExePath), normalizedHash, Environment.ProcessId);
            string scriptPath = Path.Combine(stagingRoot, "apply-update.ps1");
            File.WriteAllText(scriptPath, script, new UTF8Encoding(false));

            string psExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(psExe)) psExe = "powershell.exe";
            var psi = new ProcessStartInfo
            {
                FileName = psExe,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            foreach (string arg in new[]
                     {
                         "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                         "-WindowStyle", "Hidden", "-File", scriptPath
                     })
                psi.ArgumentList.Add(arg);
            Process.Start(psi);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static string BuildApplyUpdateScript(string newExePath, string targetExePath, string expectedSha256, int processId)
    {
        if (string.IsNullOrWhiteSpace(newExePath) || string.IsNullOrWhiteSpace(targetExePath))
            throw new UpdateRejectedException("path-invalid", "Path update tidak valid.");
        if (ContainsUnsafePathChars(newExePath) || ContainsUnsafePathChars(targetExePath))
            throw new UpdateRejectedException("path-invalid", "Path update mengandung karakter tidak aman.");
        string hash = ReleaseSignatureVerifier.NormalizeSha256(expectedSha256?.Trim());
        if (processId <= 0) throw new UpdateRejectedException("pid-invalid", "PID proses tidak valid.");
        string newFile = EscapePs(Path.GetFullPath(newExePath));
        string target = EscapePs(Path.GetFullPath(targetExePath));
        return string.Join("\n", new[]
        {
            "$ErrorActionPreference = 'Stop'",
            "$pidToWait = " + processId,
            "$newFile = '" + newFile + "'",
            "$target = '" + target + "'",
            "$expectedHash = '" + hash + "'",
            "try { Wait-Process -Id $pidToWait -Timeout 30 -ErrorAction SilentlyContinue } catch { }",
            "$dir = Split-Path -Parent $target",
            "$temp = Join-Path $dir ('.LedBeat.update.' + [Guid]::NewGuid().ToString('N') + '.tmp')",
            "$backup = $target + '.bak'",
            "$replaced = $false",
            "try {",
            "  Copy-Item -LiteralPath $newFile -Destination $temp -Force",
            "  $hash = (Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash.ToLowerInvariant()",
            "  if ($hash -ne $expectedHash) { throw 'Hash mismatch' }",
            "  if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Force -ErrorAction SilentlyContinue }",
            "  try {",
            "    [System.IO.File]::Replace($temp, $target, $backup, $true)",
            "  } catch {",
            "    if (Test-Path -LiteralPath $target) { Copy-Item -LiteralPath $target -Destination $backup -Force }",
            "    Move-Item -LiteralPath $temp -Destination $target -Force",
            "  }",
            "  $replaced = $true",
            "  Start-Process -FilePath $target",
            "} catch {",
            "  if (Test-Path -LiteralPath $backup) {",
            "    try {",
            "      Copy-Item -LiteralPath $backup -Destination $target -Force",
            "      Start-Process -FilePath $target",
            "    } catch { }",
            "  }",
            "} finally {",
            "  if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue }",
            "  if ($replaced) {",
            "    if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Force -ErrorAction SilentlyContinue }",
            "    if (Test-Path -LiteralPath $newFile) { Remove-Item -LiteralPath $newFile -Force -ErrorAction SilentlyContinue }",
            "  }",
            "  Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue",
            "}"
        });
    }

    private static HttpClient CreateClient(UpdateOptions options)
    {
        HttpMessageHandler handler = options.HttpHandler ?? new HttpClientHandler { AllowAutoRedirect = false };
        var client = new HttpClient(handler, disposeHandler: options.HttpHandler == null)
        {
            Timeout = options.RequestTimeout
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LedBeat/" + CurrentVersionText);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    private static async Task<HttpResponseMessage> GetApiAsync(HttpClient client, UpdateOptions options, CancellationToken ct)
    {
        if (!string.Equals(LatestApi, "https://api.github.com/repos/" + Repo + "/releases/latest", StringComparison.Ordinal))
            throw new UpdateRejectedException("url-not-allowed", "Endpoint rilis tidak valid.");
        using var req = new HttpRequestMessage(HttpMethod.Get, LatestApi);
        var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (IsRedirect(resp.StatusCode))
        {
            resp.Dispose();
            throw new UpdateRejectedException("redirect-not-allowed", "Redirect API rilis tidak diizinkan.");
        }
        return resp;
    }

    private static async Task<HttpResponseMessage> GetAssetAsync(HttpClient client, string initialUrl, UpdateOptions options, CancellationToken ct)
    {
        if (!IsAllowedAssetInitialUrl(initialUrl))
            throw new UpdateRejectedException("url-not-allowed", "URL aset rilis tidak diizinkan.");
        string current = initialUrl;
        for (int redirect = 0; redirect <= Math.Max(0, options.MaxRedirects); redirect++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, current);
            var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!IsRedirect(resp.StatusCode)) return resp;
            var location = resp.Headers.Location;
            resp.Dispose();
            if (redirect >= Math.Max(0, options.MaxRedirects))
                throw new UpdateRejectedException("redirect-limit", "Terlalu banyak redirect unduhan.");
            if (location == null)
                throw new UpdateRejectedException("redirect-not-allowed", "Redirect tanpa lokasi tidak diizinkan.");
            string next = location.IsAbsoluteUri ? location.ToString() : new Uri(new Uri(current), location).ToString();
            if (!IsAllowedAssetRedirectUrl(next))
                throw new UpdateRejectedException("redirect-not-allowed", "Redirect unduhan bukan host resmi yang diizinkan.");
            current = next;
        }
        throw new UpdateRejectedException("redirect-limit", "Terlalu banyak redirect unduhan.");
    }

    private static bool IsRedirect(HttpStatusCode status)
        => (int)status is 301 or 302 or 303 or 307 or 308;

    private static void EnsureSuccess(HttpResponseMessage resp, string phase)
    {
        if (!resp.IsSuccessStatusCode)
            throw new UpdateRejectedException("http-" + phase, $"Permintaan {phase} gagal (HTTP {(int)resp.StatusCode}).");
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpResponseMessage resp, int maxBytes, string phase, CancellationToken ct)
    {
        if (resp.Content.Headers.ContentLength is long cl && cl > maxBytes)
            throw new UpdateRejectedException("response-too-large", $"Respons {phase} terlalu besar.");
        using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        int total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > maxBytes)
                throw new UpdateRejectedException("response-too-large", $"Respons {phase} terlalu besar.");
            ms.Write(buffer, 0, read);
        }
        return ms.ToArray();
    }

    private static bool IsOfficialReleaseAssetUrl(string url, string tag, string assetName)
    {
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(tag) || string.IsNullOrWhiteSpace(assetName))
            return false;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)) return false;
        if (!uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo)) return false;
        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return false;
        string expectedPath = "/" + Repo + "/releases/download/" + tag + "/" + assetName;
        return string.Equals(uri.AbsolutePath, expectedPath, StringComparison.Ordinal);
    }

    private static bool IsAllowedAssetInitialUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)) return false;
        if (!uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return false;
        return uri.AbsolutePath.StartsWith("/" + Repo + "/releases/download/", StringComparison.Ordinal);
    }

    private static bool IsAllowedAssetRedirectUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (!uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo)) return false;
        if (string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            return uri.AbsolutePath.StartsWith("/" + Repo + "/releases/download/", StringComparison.Ordinal);
        foreach (string host in AllowedAssetRedirectHosts)
        {
            if (string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string EscapePs(string value) => (value ?? "").Replace("'", "''");

    private static bool ContainsUnsafePathChars(string value)
    {
        return value.IndexOfAny(new[] { '\r', '\n', '\0', '"' }) >= 0;
    }
}

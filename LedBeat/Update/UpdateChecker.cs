using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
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
}

public static class UpdateChecker
{
    private const string Repo = "joelhkbn/led-beat";
    private const string LatestApi = "https://api.github.com/repos/" + Repo + "/releases/latest";
    private const string AssetName = "LedBeat.exe";

    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    public static string CurrentVersionText => $"{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    public static async Task<UpdateInfo> CheckLatestAsync(CancellationToken ct = default)
    {
        using var client = CreateClient(TimeSpan.FromSeconds(12));
        using var resp = await client.GetAsync(LatestApi, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        string tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() : null;
        var latest = ParseVersion(tag);
        if (latest == null || latest.CompareTo(CurrentVersion) <= 0) return null;

        string downloadUrl = null;
        long size = 0;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in assets.EnumerateArray())
            {
                string name = a.TryGetProperty("name", out var n) ? n.GetString() : null;
                if (!string.Equals(name, AssetName, StringComparison.OrdinalIgnoreCase)) continue;
                downloadUrl = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                if (a.TryGetProperty("size", out var s) && s.TryGetInt64(out var len)) size = len;
                break;
            }
        }
        if (string.IsNullOrWhiteSpace(downloadUrl)) return null;
        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
            !uri.AbsolutePath.StartsWith("/" + Repo + "/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return new UpdateInfo
        {
            VersionTag = tag.Trim(),
            Version = latest,
            ReleaseName = root.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "",
            ReleaseUrl = root.TryGetProperty("html_url", out var hu) ? hu.GetString() ?? "" : "",
            DownloadUrl = downloadUrl,
            DownloadSize = size,
            Body = root.TryGetProperty("body", out var bd) ? bd.GetString() ?? "" : ""
        };
    }

    public static async Task DownloadAssetAsync(UpdateInfo info, string destination, IProgress<double> progress = null, CancellationToken ct = default)
    {
        using var client = CreateClient(Timeout.InfiniteTimeSpan);
        using var resp = await client.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        long total = resp.Content.Headers.ContentLength ?? info.DownloadSize;
        string dir = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using (var fs = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
        using (var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        {
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
            {
                await fs.WriteAsync(buffer, 0, read, ct).ConfigureAwait(false);
                done += read;
                if (total > 0) progress?.Report(Math.Min(1.0, (double)done / total));
            }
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

    public static bool LaunchSelfUpdate(string newExePath, string targetExePath, out string error)
    {
        error = null;
        try
        {
            string dir = Path.Combine(Path.GetTempPath(), "LedBeatUpdate");
            Directory.CreateDirectory(dir);
            string script = Path.Combine(dir, "apply-update.ps1");
            string ps = "$ErrorActionPreference='SilentlyContinue';" +
                "$pidToWait=" + Environment.ProcessId + ";" +
                "$newFile='" + EscapePs(newExePath) + "';" +
                "$target='" + EscapePs(targetExePath) + "';" +
                "try { Wait-Process -Id $pidToWait -Timeout 30 -ErrorAction SilentlyContinue } catch {};" +
                "$copied=$false;" +
                "for($i=0;$i -lt 40;$i++){ try { Copy-Item -LiteralPath $newFile -Destination $target -Force -ErrorAction Stop; $copied=$true; break } catch { Start-Sleep -Milliseconds 300 } };" +
                "Start-Sleep -Milliseconds 300;" +
                "if($copied){ Start-Process -FilePath $target } else { Start-Process -FilePath $newFile };" +
                "if($copied){ Remove-Item -LiteralPath $newFile -Force -ErrorAction SilentlyContinue };" +
                "Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue;";
            File.WriteAllText(script, ps, new UTF8Encoding(false));

            string psExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(psExe)) psExe = "powershell.exe";
            var psi = new ProcessStartInfo
            {
                FileName = psExe,
                Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            Process.Start(psi);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LedBeat/" + CurrentVersionText);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    private static Version ParseVersion(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        string s = tag.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
        int cut = s.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut >= 0) s = s.Substring(0, cut);
        if (!Version.TryParse(s, out var v)) return null;
        return new Version(Math.Max(0, v.Major), Math.Max(0, v.Minor), Math.Max(0, v.Build));
    }

    private static string EscapePs(string value) => (value ?? "").Replace("'", "''");
}

using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace CatCursor.Utilities;

public sealed record UpdateInfo(
    Version CurrentVersion,
    Version LatestVersion,
    string TagName,
    string ReleaseNotes,
    string ReleaseUrl,
    string InstallerDownloadUrl,
    string InstallerFileName)
{
    public bool IsUpdateAvailable => LatestVersion > CurrentVersion;
}

/// <summary>
/// Checks GitHub Releases (narayane88/CatCursor) for newer versions, downloads the latest
/// CatCursor-Setup*.exe installer, and triggers a seamless silent in-place upgrade.
/// </summary>
public static class AutoUpdater
{
    public const string RepoOwner = "narayane88";
    public const string RepoName = "CatCursor";
    private static readonly string LatestReleaseApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CatCursor-Updater", GetCurrentVersionString()));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static Version GetCurrentVersion()
    {
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        if (v == null) return new Version(1, 0, 0);
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    public static string GetCurrentVersionString()
    {
        var v = GetCurrentVersion();
        return $"{v.Major}.{v.Minor}.{v.Build}";
    }

    public static async Task<UpdateInfo?> CheckForUpdateAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await Http.GetAsync(LatestReleaseApiUrl, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var root = doc.RootElement;

            string tagName = root.TryGetProperty("tag_name", out var tagProp) ? (tagProp.GetString() ?? "") : "";
            string notes = root.TryGetProperty("body", out var bodyProp) ? (bodyProp.GetString() ?? "") : "";
            string htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? (urlProp.GetString() ?? "") : "";

            if (!TryParseTagVersion(tagName, out var latestVersion))
            {
                return null;
            }

            string downloadUrl = "";
            string assetName = "CatCursor-Setup.exe";

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "";
                    string url = asset.TryGetProperty("browser_download_url", out var u) ? (u.GetString() ?? "") : "";

                    if (!string.IsNullOrWhiteSpace(url) &&
                        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                        name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = url;
                        assetName = name;
                        break;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(downloadUrl))
            {
                return null;
            }

            return new UpdateInfo(
                CurrentVersion: GetCurrentVersion(),
                LatestVersion: latestVersion,
                TagName: tagName,
                ReleaseNotes: notes,
                ReleaseUrl: htmlUrl,
                InstallerDownloadUrl: downloadUrl,
                InstallerFileName: assetName);
        }
        catch
        {
            // Offline or GitHub API unreachable — fail silently without disturbing the user.
            return null;
        }
    }

    public static async Task<bool> DownloadAndInstallUpdateAsync(
        UpdateInfo update,
        Action<int>? onProgressPercent = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.InstallerDownloadUrl)) return false;

        string tempDir = Path.Combine(Path.GetTempPath(), "CatCursor-Update");
        Directory.CreateDirectory(tempDir);
        string installerPath = Path.Combine(tempDir, SanitizeFileName(update.InstallerFileName));
        string partialPath = installerPath + ".download";

        try
        {
            using var response = await Http.GetAsync(update.InstallerDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return false;

            long? totalBytes = response.Content.Headers.ContentLength;
            await using (var remoteStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var fileStream = File.Create(partialPath))
            {
                var buffer = new byte[32768];
                long downloaded = 0;
                int lastReportedPct = -1;
                int bytesRead;

                while ((bytesRead = await remoteStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct).ConfigureAwait(false);
                    downloaded += bytesRead;

                    if (totalBytes.HasValue && totalBytes.Value > 0)
                    {
                        int pct = (int)Math.Clamp(downloaded * 100 / totalBytes.Value, 0, 100);
                        if (pct != lastReportedPct)
                        {
                            lastReportedPct = pct;
                            onProgressPercent?.Invoke(pct);
                        }
                    }
                }
            }

            if (File.Exists(installerPath)) File.Delete(installerPath);
            File.Move(partialPath, installerPath);
            onProgressPercent?.Invoke(100);

            // Launch the downloaded setup in silent-install mode:
            // It cleanly stops this CatCursor process, updates files & Windows Installed Apps, and relaunches the new version!
            Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = "--silent-install",
                UseShellExecute = true,
                WorkingDirectory = tempDir
            });

            return true;
        }
        catch
        {
            try { if (File.Exists(partialPath)) File.Delete(partialPath); } catch { }
            return false;
        }
    }

    private static bool TryParseTagVersion(string tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag)) return false;
        string cleaned = tag.Trim().TrimStart('v', 'V');
        int dashIdx = cleaned.IndexOf('-');
        if (dashIdx > 0) cleaned = cleaned[..dashIdx];

        if (Version.TryParse(cleaned, out var parsed))
        {
            version = new Version(parsed.Major, Math.Max(0, parsed.Minor), Math.Max(0, parsed.Build));
            return true;
        }
        return false;
    }

    private static string SanitizeFileName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '_');
        }
        return string.IsNullOrWhiteSpace(name) ? "CatCursor-Setup.exe" : name;
    }
}

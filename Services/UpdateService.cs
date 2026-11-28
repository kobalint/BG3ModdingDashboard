using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BG3ModdingDashboard.Services;

public sealed record UpdateCheckResult(
    bool IsUpdateAvailable,
    Version CurrentVersion,
    Version? LatestVersion,
    string TagName,
    string? DownloadUrl,
    string? ReleaseUrl,
    string? Notes);

public static class UpdateService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(8),
    };

    public static Version GetCurrentVersion()
    {
        var raw = Assembly.GetExecutingAssembly().GetName().Version;
        if (raw is null)
        {
            return new Version(1, 1, 0);
        }
        return new Version(raw.Major, raw.Minor, Math.Max(0, raw.Build));
    }

    public static string GetCurrentVersionText()
    {
        var v = GetCurrentVersion();
        return $"v{v.Major}.{v.Minor}.{v.Build}";
    }

    public static bool TryParseSemVer(string? raw, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var cleaned = raw.Trim().TrimStart('v', 'V');
        var sepIdx = cleaned.IndexOfAny(new[] { '-', '+' });
        if (sepIdx >= 0)
        {
            cleaned = cleaned[..sepIdx];
        }

        if (!Version.TryParse(cleaned, out var parsed) || parsed is null)
        {
            return false;
        }

        version = new Version(
            Math.Max(0, parsed.Major),
            Math.Max(0, parsed.Minor),
            Math.Max(0, parsed.Build));
        return true;
    }

    public static UpdateCheckResult ParseLatestReleaseJson(string json, Version currentVersion)
    {
        ArgumentNullException.ThrowIfNull(currentVersion);
        var normalizedCurrent = new Version(currentVersion.Major, currentVersion.Minor, Math.Max(0, currentVersion.Build));

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var tagName = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? string.Empty) : string.Empty;
        var htmlUrl = root.TryGetProperty("html_url", out var htmlEl) ? htmlEl.GetString() : null;
        var notes = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() : null;

        string? downloadUrl = null;
        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            string? fallbackExeUrl = null;
            foreach (var asset in assetsEl.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? string.Empty) : string.Empty;
                var url = asset.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() : null;
                if (string.IsNullOrWhiteSpace(url)) continue;

                if (name.Equals("BG3ModdingDashboard.exe", StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = url;
                    break;
                }
                if (fallbackExeUrl is null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    fallbackExeUrl = url;
                }
            }
            downloadUrl ??= fallbackExeUrl;
        }

        if (!TryParseSemVer(tagName, out var latestVersion))
        {
            return new UpdateCheckResult(false, normalizedCurrent, null, tagName, downloadUrl, htmlUrl, notes);
        }

        var available = latestVersion > normalizedCurrent && !string.IsNullOrWhiteSpace(downloadUrl);
        return new UpdateCheckResult(available, normalizedCurrent, latestVersion, tagName, downloadUrl, htmlUrl, notes);
    }

    public static async Task<UpdateCheckResult?> CheckForUpdateAsync(string repoSlug, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(repoSlug) || !repoSlug.Contains('/', StringComparison.Ordinal))
        {
            return null;
        }

        var current = GetCurrentVersion();
        using var req = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://api.github.com/repos/{repoSlug.Trim()}/releases/latest");
        req.Headers.UserAgent.ParseAdd($"BG3ModdingDashboard/{current.Major}.{current.Minor}.{current.Build}");
        req.Headers.Accept.ParseAdd("application/vnd.github+json");

        using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            return null;
        }

        var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return ParseLatestReleaseJson(json, current);
    }

    public static async Task<bool> DownloadAndLaunchSelfUpdateAsync(UpdateCheckResult update, CancellationToken ct = default)
    {
        if (!update.IsUpdateAvailable || string.IsNullOrWhiteSpace(update.DownloadUrl))
        {
            return false;
        }

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            return false;
        }

        var exeName = Path.GetFileName(exePath);
        if (exeName.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase) ||
            exeName.Equals("testhost.exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var exeDir = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory;
        var tmpExePath = Path.Combine(exeDir, "BG3ModdingDashboard.update.tmp");

        using (var dlClient = new HttpClient { Timeout = TimeSpan.FromMinutes(2) })
        {
            dlClient.DefaultRequestHeaders.UserAgent.ParseAdd("BG3ModdingDashboard-Updater/1.0");
            using var resp = await dlClient.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var fileStream = new FileStream(tmpExePath, FileMode.Create, FileAccess.Write, FileShare.None);
            await stream.CopyToAsync(fileStream, ct).ConfigureAwait(false);
        }

        var info = new FileInfo(tmpExePath);
        if (!info.Exists || info.Length < 50_000)
        {
            TryDelete(tmpExePath);
            return false;
        }

        // Verify MZ PE header before replacing current binary.
        var header = new byte[2];
        await using (var verifyStream = new FileStream(tmpExePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (await verifyStream.ReadAsync(header, 0, 2, ct).ConfigureAwait(false) != 2 ||
                header[0] != (byte)'M' ||
                header[1] != (byte)'Z')
            {
                TryDelete(tmpExePath);
                return false;
            }
        }

        var pid = Environment.ProcessId;
        var cmdPath = Path.Combine(Path.GetTempPath(), $"bg3_dash_update_{pid}.cmd");
        var script =
            "@echo off\r\n" +
            "setlocal\r\n" +
            "set /a tries=0\r\n" +
            ":waitloop\r\n" +
            $"tasklist /FI \"PID eq {pid}\" 2>nul | find \"{pid}\" >nul\r\n" +
            "if not errorlevel 1 (\r\n" +
            "    set /a tries+=1\r\n" +
            "    if %tries% GEQ 40 goto replace\r\n" +
            "    ping -n 1 -w 300 127.0.0.1 >nul\r\n" +
            "    goto waitloop\r\n" +
            ")\r\n" +
            ":replace\r\n" +
            "set /a mv=0\r\n" +
            ":mvloop\r\n" +
            $"move /Y \"{tmpExePath}\" \"{exePath}\" >nul 2>&1\r\n" +
            "if errorlevel 1 (\r\n" +
            "    set /a mv+=1\r\n" +
            "    if %mv% LSS 10 (\r\n" +
            "        ping -n 1 -w 300 127.0.0.1 >nul\r\n" +
            "        goto mvloop\r\n" +
            "    )\r\n" +
            ")\r\n" +
            $"start \"\" \"{exePath}\"\r\n" +
            "(goto) 2>nul & del \"%~f0\"\r\n";

        await File.WriteAllTextAsync(cmdPath, script, Encoding.Default, ct).ConfigureAwait(false);

        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c \"{cmdPath}\"",
            CreateNoWindow = true,
            UseShellExecute = false,
        });

        return true;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore cleanup failure.
        }
    }
}

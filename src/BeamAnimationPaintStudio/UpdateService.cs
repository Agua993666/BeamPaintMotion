using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Baps;

public sealed class UpdateCheckResult
{
    public bool UpdateAvailable { get; init; }
    public string Version { get; init; } = "";
    public string ReleaseTag { get; init; } = "";
    public string Notes { get; init; } = "";
    public string InstallerName { get; init; } = "";
    public string InstallerUrl { get; init; } = "";
    public string ExpectedSha256 { get; init; } = "";
    public long InstallerSize { get; init; }
}

/// <summary>
/// 从 GitHub Releases 检查、下载并安排安装更新。
/// 安装由独立的 PowerShell 助手在当前进程退出后执行，避免正在运行的 exe 被覆盖。
/// </summary>
public static class UpdateService
{
    private const string Owner = "Agua993666";
    private const string Repo = "BeamPaintMotion";
    private const string ReleaseFeedUrl = "https://github.com/" + Owner + "/" + Repo + "/releases.atom";
    private const string ReleaseDownloadBase = "https://github.com/" + Owner + "/" + Repo + "/releases/download/";

    private static readonly HttpClient ApiClient = CreateClient(TimeSpan.FromSeconds(25));
    private static readonly HttpClient FeedClient = CreateClient(TimeSpan.FromSeconds(25), "*/*");
    private static readonly HttpClient DownloadClient = CreateClient(Timeout.InfiniteTimeSpan, "*/*");

    /// <summary>开发/测试时可以指向本地 mock API；正式版本默认 GitHub API。</summary>
    private static string ApiBase
    {
        get
        {
            string b = Environment.GetEnvironmentVariable("BAPS_UPDATE_API_BASE");
            return string.IsNullOrWhiteSpace(b) ? "https://api.github.com" : b.Trim().TrimEnd('/');
        }
    }

    public static string UpdatesDirectory => Path.Combine(ConfigService.ConfigDir, "Updates");

    private static HttpClient CreateClient(TimeSpan timeout, string accept = "application/vnd.github+json")
    {
        var c = new HttpClient { Timeout = timeout };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("BeamPaintMotion-Updater/1.0");
        c.DefaultRequestHeaders.Accept.ParseAdd(accept);
        return c;
    }

    public static Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken ct = default)
    {
        // 正常检查走 releases.atom，不消耗 GitHub REST API 的匿名配额；
        // BAPS_UPDATE_API_BASE 只用于本地 mock/测试。
        string apiBase = Environment.GetEnvironmentVariable("BAPS_UPDATE_API_BASE");
        if (!string.IsNullOrWhiteSpace(apiBase))
            return CheckForUpdateAsync(apiBase.Trim().TrimEnd('/'), AppVersion.Numeric, ct);
        return CheckForUpdateViaFeedAsync(AppVersion.Numeric, ct);
    }

    public static async Task<UpdateCheckResult> CheckForUpdateAsync(string apiBase, Version currentVersion, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiBase)) throw new ArgumentException("apiBase", nameof(apiBase));
        string url = apiBase.TrimEnd('/') + "/repos/" + Owner + "/" + Repo + "/releases/latest";
        string json;
        try
        {
            using var resp = await ApiClient.GetAsync(url, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                int code = (int)resp.StatusCode;
                string detail = "";
                try
                {
                    string body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    using var errDoc = JsonDocument.Parse(body);
                    if (errDoc.RootElement.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String)
                        detail = " — " + msg.GetString();
                }
                catch { }
                if (code == 403 && detail.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(L.T("GitHub 请求次数已达上限，请稍后再试。"));
                throw new InvalidOperationException(L.F("GitHub 返回 HTTP {0}", code) + detail);
            }
            json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException(L.T("连接 GitHub 超时。"));
        }

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True)
            return new UpdateCheckResult();
        if (root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True)
            return new UpdateCheckResult(); // 只自动更新稳定版

        string tag = root.TryGetProperty("tag_name", out var tagElem) && tagElem.ValueKind == JsonValueKind.String
            ? (tagElem.GetString() ?? "")
            : "";
        if (!TryParseTag(tag, out var latestVersion))
            throw new InvalidOperationException(L.T("无法解析最新版本号。"));

        string displayVersion = latestVersion.ToString(3);
        if (CompareVersions(latestVersion, currentVersion) <= 0)
            return new UpdateCheckResult { Version = displayVersion, ReleaseTag = tag };

        if (!root.TryGetProperty("assets", out var assetsElem) || assetsElem.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException(L.T("最新版本没有可用的安装包。"));
        var assets = new List<JsonElement>();
        foreach (var a in assetsElem.EnumerateArray()) assets.Add(a);

        static bool IsInstaller(JsonElement a)
        {
            if (!a.TryGetProperty("name", out var n) || n.ValueKind != JsonValueKind.String) return false;
            string name = n.GetString() ?? "";
            return name.StartsWith("BeamPaintMotion-Setup-", StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        }

        var installers = assets.Where(IsInstaller).ToList();
        if (installers.Count == 0) throw new InvalidOperationException(L.T("最新版本没有可用的安装包。"));
        string desired = "BeamPaintMotion-Setup-" + displayVersion + ".exe";
        JsonElement chosen = installers.FirstOrDefault(a =>
        {
            string n = a.GetProperty("name").GetString();
            return string.Equals(n, desired, StringComparison.OrdinalIgnoreCase);
        });
        if (chosen.ValueKind == JsonValueKind.Undefined) chosen = installers[0];

        string installerName = chosen.GetProperty("name").GetString() ?? "";
        string installerUrl = chosen.TryGetProperty("browser_download_url", out var u) && u.ValueKind == JsonValueKind.String
            ? (u.GetString() ?? "")
            : "";
        if (string.IsNullOrWhiteSpace(installerUrl))
            throw new InvalidOperationException(L.T("最新版本没有可用的安装包。"));

        long size = 0;
        if (chosen.TryGetProperty("size", out var sz) && sz.ValueKind == JsonValueKind.Number)
            size = sz.GetInt64();
        string sha = "";
        if (chosen.TryGetProperty("digest", out var dg) && dg.ValueKind == JsonValueKind.String)
        {
            string digest = dg.GetString() ?? "";
            if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                sha = digest[7..].Trim().ToLowerInvariant();
        }

        string notes = root.TryGetProperty("body", out var bodyText) && bodyText.ValueKind == JsonValueKind.String
            ? (bodyText.GetString() ?? "")
            : "";

        return new UpdateCheckResult
        {
            UpdateAvailable = true,
            Version = displayVersion,
            ReleaseTag = tag,
            Notes = notes,
            InstallerName = installerName,
            InstallerUrl = installerUrl,
            ExpectedSha256 = sha,
            InstallerSize = size,
        };
    }

    private static async Task<UpdateCheckResult> CheckForUpdateViaFeedAsync(Version currentVersion, CancellationToken ct)
    {
        string xml;
        try
        {
            using var resp = await FeedClient.GetAsync(ReleaseFeedUrl, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            xml = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException(L.T("连接 GitHub 超时。"));
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException(L.T("连接 GitHub 失败：") + ex.Message, ex);
        }

        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch { throw new InvalidOperationException(L.T("无法解析 GitHub Releases 信息。")); }
        XNamespace ns = "http://www.w3.org/2005/Atom";
        if (doc.Root == null || doc.Root.Name != ns + "feed")
            throw new InvalidOperationException(L.T("无法解析 GitHub Releases 信息。"));

        Version bestVersion = null;
        string bestTag = "";
        foreach (var entry in doc.Root.Elements(ns + "entry"))
        {
            string href = entry.Elements(ns + "link")
                .Select(l => (string)l.Attribute("href"))
                .FirstOrDefault(h => !string.IsNullOrWhiteSpace(h)) ?? "";
            int idx = href.IndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) continue;
            string tagPath = href[(idx + "/releases/tag/".Length)..];
            int end = tagPath.IndexOfAny(new[] { '?', '#' });
            if (end >= 0) tagPath = tagPath[..end];
            string tag = Uri.UnescapeDataString(tagPath.Trim('/'));
            if (!TryParseStableTag(tag, out var version)) continue;
            if (bestVersion == null || CompareVersions(version, bestVersion) > 0)
            {
                bestVersion = version;
                bestTag = tag;
            }
        }
        if (bestVersion == null) return new UpdateCheckResult();

        string displayVersion = bestVersion.ToString(3);
        if (CompareVersions(bestVersion, currentVersion) <= 0)
            return new UpdateCheckResult { Version = displayVersion, ReleaseTag = bestTag };

        string installerName = "BeamPaintMotion-Setup-" + displayVersion + ".exe";
        string releasePath = ReleaseDownloadBase + Uri.EscapeDataString(bestTag) + "/";
        string sha = await TryGetReleaseShaAsync(releasePath + "SHA256SUMS.txt", installerName, ct).ConfigureAwait(false);
        return new UpdateCheckResult
        {
            UpdateAvailable = true,
            Version = displayVersion,
            ReleaseTag = bestTag,
            InstallerName = installerName,
            InstallerUrl = releasePath + Uri.EscapeDataString(installerName),
            ExpectedSha256 = sha,
        };
    }

    private static async Task<string> TryGetReleaseShaAsync(string url, string installerName, CancellationToken ct)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(25));
            using var resp = await DownloadClient.GetAsync(url, timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return "";
            string text = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                int sep = line.IndexOfAny(new[] { ' ', '\t' });
                if (sep <= 0) continue;
                string hash = line[..sep];
                if (hash.Length != 64) continue;
                string name = line[(sep + 1)..].Trim().TrimStart('*');
                if (string.Equals(name, installerName, StringComparison.OrdinalIgnoreCase))
                    return hash.ToLowerInvariant();
            }
        }
        catch { }
        return "";
    }

    /// <summary>下载更新安装包；已有且校验通过时直接复用。</summary>
    public static async Task<string> DownloadUpdateAsync(UpdateCheckResult update, IProgress<double> progress = null, CancellationToken ct = default)
    {
        if (update == null || !update.UpdateAvailable || string.IsNullOrWhiteSpace(update.InstallerUrl))
            throw new InvalidOperationException(L.T("没有可下载的更新。"));

        string versionDir = Path.Combine(UpdatesDirectory, SanitizeFilePart(update.Version));
        Directory.CreateDirectory(versionDir);
        string fileName = SanitizeFileName(Path.GetFileName(update.InstallerName));
        if (string.IsNullOrWhiteSpace(fileName))
            fileName = "BeamPaintMotion-Setup-" + update.Version + ".exe";
        string target = Path.Combine(versionDir, fileName);
        if (File.Exists(target) && await FileMatchesAsync(target, update, ct).ConfigureAwait(false))
            return target;

        string temp = target + ".part";
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromMinutes(10));
        CancellationToken token = timeoutCts.Token;
        try
        {
            using var resp = await DownloadClient.GetAsync(update.InstallerUrl, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? update.InstallerSize;
            long done = 0;
            string actual;
            await using (var src = await resp.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
            {
                await using var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                byte[] buffer = new byte[81920];
                while (true)
                {
                    int n = await src.ReadAsync(buffer.AsMemory(0, buffer.Length), token).ConfigureAwait(false);
                    if (n <= 0) break;
                    await fs.WriteAsync(buffer.AsMemory(0, n), token).ConfigureAwait(false);
                    hash.AppendData(buffer, 0, n);
                    done += n;
                    if (total > 0) progress?.Report(Math.Clamp((double)done / total, 0, 1));
                }
                await fs.FlushAsync(token).ConfigureAwait(false);
                actual = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            }
            if (update.InstallerSize > 0 && done != update.InstallerSize)
                throw new InvalidOperationException(L.T("下载的更新包不完整。"));
            if (!string.IsNullOrWhiteSpace(update.ExpectedSha256)
                && !string.Equals(actual, update.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(L.T("下载的更新包校验失败。"));

            if (File.Exists(target)) File.Delete(target);
            File.Move(temp, target);
            progress?.Report(1);
            return target;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException(L.T("下载更新超时。"));
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException(L.T("下载更新失败：") + ex.Message, ex);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }

    private static async Task<bool> FileMatchesAsync(string path, UpdateCheckResult update, CancellationToken ct)
    {
        try
        {
            var fi = new FileInfo(path);
            if (!fi.Exists) return false;
            if (update.InstallerSize > 0 && fi.Length != update.InstallerSize) return false;
            if (string.IsNullOrWhiteSpace(update.ExpectedSha256)) return false;
            await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
            byte[] hash = await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
            string actual = Convert.ToHexString(hash).ToLowerInvariant();
            return string.Equals(actual, update.ExpectedSha256, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>启动独立助手，等待本进程退出后静默运行安装程序，可选完成后重新启动应用。</summary>
    public static bool ScheduleInstall(string installerPath, bool restartAfterInstall, out string error)
    {
        error = "";
        try
        {
            if (string.IsNullOrWhiteSpace(installerPath) || !File.Exists(installerPath))
            {
                error = L.T("更新安装包不存在。");
                return false;
            }
            string appPath = Environment.ProcessPath ?? "";
            if (string.IsNullOrWhiteSpace(appPath))
                appPath = Path.Combine(AppContext.BaseDirectory, "BeamPaintMotion.exe");
            string logPath = Path.Combine(UpdatesDirectory, "update-apply.log");
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            string script = BuildInstallScript(installerPath, appPath, logPath, restartAfterInstall);
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " + encoded,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            var proc = Process.Start(psi);
            if (proc == null)
            {
                error = L.T("无法启动更新安装程序。");
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string BuildInstallScript(string installerPath, string appPath, string logPath, bool restart)
    {
        string script = """
$ErrorActionPreference = 'SilentlyContinue'
try {
    $old = Get-Process -Id __PID__ -ErrorAction SilentlyContinue
    if ($old) { $old.WaitForExit() }
} catch {}
Start-Sleep -Milliseconds 500
$exitCode = -1
try {
    $p = Start-Process -FilePath __INSTALLER__ -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' -PassThru
    if ($p) { $p.WaitForExit(); $exitCode = $p.ExitCode }
    if ($exitCode -eq 0) { Remove-Item -LiteralPath __INSTALLER__ -Force -ErrorAction SilentlyContinue }
} catch {}
try { Add-Content -LiteralPath __LOG__ -Value (("{0:o} installer exit={1}" -f (Get-Date), $exitCode)) } catch {}
if (__RESTART__ -and (Test-Path -LiteralPath __APP__)) {
    try { Start-Process -FilePath __APP__ | Out-Null } catch {}
}
""";
        return script.Replace("__PID__", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("__INSTALLER__", PsSingleQuoted(installerPath))
            .Replace("__APP__", PsSingleQuoted(appPath))
            .Replace("__LOG__", PsSingleQuoted(logPath))
            .Replace("__RESTART__", restart ? "$true" : "$false");
    }

    private static string PsSingleQuoted(string value) => "'" + (value ?? "").Replace("'", "''") + "'";

    private static string SanitizeFilePart(string value)
    {
        string s = string.IsNullOrWhiteSpace(value) ? "update" : value.Trim();
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s;
    }

    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        string s = name.Trim();
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s;
    }

    private static bool TryParseTag(string tag, out Version version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(tag)) return false;
        string s = tag.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s[1..];
        int cut = s.IndexOfAny(new[] { '-', '+' });
        if (cut >= 0) s = s[..cut];
        if (!Version.TryParse(s, out var parsed)) return false;
        version = new Version(parsed.Major, parsed.Minor, Math.Max(parsed.Build, 0));
        return true;
    }

    private static bool TryParseStableTag(string tag, out Version version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(tag)) return false;
        string s = tag.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s[1..];
        if (s.IndexOfAny(new[] { '-', '+' }) >= 0) return false;
        if (!Version.TryParse(s, out var parsed) || parsed.Build < 0) return false;
        version = new Version(parsed.Major, parsed.Minor, parsed.Build);
        return true;
    }

    private static int CompareVersions(Version a, Version b)
    {
        int c = a.Major.CompareTo(b.Major);
        if (c != 0) return c;
        c = a.Minor.CompareTo(b.Minor);
        if (c != 0) return c;
        return Math.Max(a.Build, 0).CompareTo(Math.Max(b.Build, 0));
    }
}

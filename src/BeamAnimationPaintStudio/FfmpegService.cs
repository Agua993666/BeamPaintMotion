using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Baps;

public static class FfmpegService
{
    public static string FfmpegPath { get; private set; } = "";
    public static string FfprobePath { get; private set; } = "";
    public static string LastError { get; private set; } = "";
    public static bool IsDownloading { get; private set; }

    /// <summary>缺失 FFmpeg 时从 GitHub 下载的静态构建（eugeneware/ffmpeg-static b6.1.1，Gyan essentials）。</summary>
    private const string DownloadBaseUrl = "https://github.com/eugeneware/ffmpeg-static/releases/download/b6.1.1/";
    private const string FfmpegAsset = "ffmpeg-win32-x64.gz";
    private const string FfprobeAsset = "ffprobe-win32-x64.gz";
    private const string FfmpegSha256 = "8883A3DFFBD0A16CF4EF95206EA05283F78908DBFB118F73C83F4951DCC06D77";
    private const string FfprobeSha256 = "F309E6223AD89D2FE54BCCD420A7709B66FD27540674E92309578ED491A43C8D";
    private const string DownloadFolderName = "ffmpeg";

    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly object EnsureGate = new();
    private static Task<bool> _ensureTask;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("BeamPaintMotion/1.0");
        return client;
    }

    public static void Init()
    {
        // 配置里指定了 FFmpeg 路径时优先使用它；路径失效时回退到自动检测。
        string custom = AppState.Config?.FfmpegPath ?? "";
        if (!string.IsNullOrWhiteSpace(custom))
        {
            try
            {
                if (File.Exists(custom))
                {
                    string full = Path.GetFullPath(custom);
                    FfmpegPath = full;
                    var probeCandidates = new List<string>();
                    string dir = Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(dir)) probeCandidates.Add(Path.Combine(dir, "ffprobe.exe"));
                    probeCandidates.AddRange(ExplicitCandidates("ffprobe.exe", FfmpegPath));
                    FfprobePath = FindTool("ffprobe.exe", probeCandidates);
                    return;
                }
            }
            catch { }
        }
        FfmpegPath = FindTool("ffmpeg.exe", ExplicitCandidates("ffmpeg.exe", null));
        FfprobePath = FindTool("ffprobe.exe", ExplicitCandidates("ffprobe.exe", FfmpegPath));
    }

    /// <summary>判断路径是否位于软件管理 FFmpeg 的下载目录（程序目录或 LocalAppData）下。</summary>
    public static bool IsManagedPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            string full = Path.GetFullPath(path);
            var roots = new List<string> { Path.Combine(AppContext.BaseDirectory, DownloadFolderName) };
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(local))
            {
                roots.Add(Path.Combine(local, "BeamPaintMotion", DownloadFolderName));
                roots.Add(Path.Combine(local, "BeamAnimationPaintStudio", DownloadFolderName));
            }
            foreach (var root in roots)
            {
                string r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (full.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        catch { }
        return false;
    }

    /// <summary>设置用户指定的 FFmpeg；会先验证文件可运行，保存到配置并立即生效。</summary>
    public static bool SetCustomPath(string path, out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            error = L.T("找不到所选的 FFmpeg 文件。");
            return false;
        }
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception ex) { error = ex.Message; return false; }
        if (!string.Equals(Path.GetFileName(full), "ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
        {
            error = L.T("请选择 ffmpeg.exe。");
            return false;
        }
        var check = Run(full, new[] { "-version" }, 15000);
        if (check.code != 0)
        {
            error = L.T("所选文件不是可用的 FFmpeg（无法运行 -version）。");
            return false;
        }
        var cfg = AppState.Config ?? (AppState.Config = new AppConfig());
        cfg.FfmpegPath = full;
        ConfigService.Save(cfg);
        Init();
        return true;
    }

    /// <summary>清除手动指定/下载设置的 FFmpeg 路径，恢复自动检测。</summary>
    public static void ClearCustomPath()
    {
        if (AppState.Config != null && !string.IsNullOrWhiteSpace(AppState.Config.FfmpegPath))
        {
            AppState.Config.FfmpegPath = "";
            ConfigService.Save(AppState.Config);
        }
        Init();
    }

    /// <summary>固定位置的候选列表（环境变量、程序目录、下载目录、常见安装位置与 PATH），不做任何递归扫盘。</summary>
    private static List<string> ExplicitCandidates(string fileName, string ffmpegPath)
    {
        var list = new List<string>();
        void Add(string path)
        {
            if (!string.IsNullOrWhiteSpace(path)) list.Add(path);
        }
        bool isProbe = fileName.StartsWith("ffprobe", StringComparison.OrdinalIgnoreCase);
        Add(Environment.GetEnvironmentVariable(isProbe ? "BAPS_FFPROBE" : "BAPS_FFMPEG"));
        string baseDir = AppContext.BaseDirectory;
        Add(Path.Combine(baseDir, fileName));
        Add(Path.Combine(baseDir, DownloadFolderName, fileName));
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(local))
        {
            Add(Path.Combine(local, "BeamPaintMotion", DownloadFolderName, fileName));
            // 兼容改名前后已下载过 FFmpeg 的旧配置目录。
            Add(Path.Combine(local, "BeamAnimationPaintStudio", DownloadFolderName, fileName));
            Add(Path.Combine(local, "Microsoft", "WinGet", "Links", fileName));
        }
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile))
            Add(Path.Combine(profile, "scoop", "shims", fileName));
        string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (!string.IsNullOrEmpty(common))
            Add(Path.Combine(common, "chocolatey", "bin", fileName));
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrEmpty(pf))
        {
            Add(Path.Combine(pf, "TRCCCAP", fileName));
            Add(Path.Combine(pf, "ffmpeg", "bin", fileName));
        }
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrEmpty(pf86))
        {
            Add(Path.Combine(pf86, "TRCCCAP", fileName));
            Add(Path.Combine(pf86, "ffmpeg", "bin", fileName));
        }
        Add(@"C:\ffmpeg\bin\" + fileName);
        if (isProbe && !string.IsNullOrEmpty(ffmpegPath))
        {
            try
            {
                string dir = Path.GetDirectoryName(ffmpegPath);
                if (!string.IsNullOrEmpty(dir)) Add(Path.Combine(dir, fileName));
            }
            catch { }
        }
        return list;
    }

    /// <summary>本机是否已有可用的 ffmpeg.exe。</summary>
    public static bool HasFfmpeg => !string.IsNullOrWhiteSpace(FfmpegPath) && File.Exists(FfmpegPath);

    /// <summary>下载目标：优先程序安装目录下的 ffmpeg 子文件夹；不可写时回退到 LocalAppData。</summary>
    private static string ResolveDownloadDir()
    {
        try
        {
            string target = Path.Combine(AppContext.BaseDirectory, DownloadFolderName);
            Directory.CreateDirectory(target);
            string probe = Path.Combine(target, ".write-test-" + Guid.NewGuid().ToString("N"));
            File.WriteAllBytes(probe, Array.Empty<byte>());
            File.Delete(probe);
            return target;
        }
        catch { }
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string fallback = Path.Combine(local, "BeamPaintMotion", DownloadFolderName);
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    /// <summary>
    /// 本机找不到 FFmpeg 时，从 GitHub 下载静态构建到程序安装目录并启用。
    /// 多个调用共享同一次下载；失败后下次调用会重试。
    /// </summary>
    public static Task<bool> EnsureAsync(Action<string> status = null)
    {
        lock (EnsureGate)
        {
            if (HasFfmpeg) return Task.FromResult(true);
            Init();
            if (HasFfmpeg) return Task.FromResult(true);
            if (_ensureTask == null || _ensureTask.IsFaulted || (_ensureTask.IsCompleted && !_ensureTask.Result))
            {
                LastError = "";
                _ensureTask = DownloadAsync(status);
            }
            return _ensureTask;
        }
    }

    /// <summary>
    /// 强制下载一份由软件管理的 FFmpeg（即使当前已有系统或手动指定的 FFmpeg），下载完成后设为当前使用。
    /// </summary>
    public static Task<bool> ForceDownloadAsync(Action<string> status = null)
    {
        lock (EnsureGate)
        {
            if (_ensureTask != null && !_ensureTask.IsCompleted) return _ensureTask;
            LastError = "";
            _ensureTask = DownloadAsync(status);
            return _ensureTask;
        }
    }

    private static async Task<bool> DownloadAsync(Action<string> status)
    {
        IsDownloading = true;
        try
        {
            string dir = ResolveDownloadDir();
            string ffmpegExe = Path.Combine(dir, "ffmpeg.exe");
            string ffprobeExe = Path.Combine(dir, "ffprobe.exe");
            if (!await DownloadAssetAsync(FfmpegAsset, FfmpegSha256, ffmpegExe, "FFmpeg", status))
                return false;
            // ffprobe 可选；下载失败不影响 ffmpeg 使用（Probe 有 ffmpeg 兜底）。
            try { await DownloadAssetAsync(FfprobeAsset, FfprobeSha256, ffprobeExe, "ffprobe", status); } catch { }
            // 重新下载后把下载的这一份写进配置，保证立即切换使用（覆盖系统或其他手动路径）。
            try
            {
                var cfg = AppState.Config ?? (AppState.Config = new AppConfig());
                cfg.FfmpegPath = Path.GetFullPath(ffmpegExe);
                ConfigService.Save(cfg);
            }
            catch { }
            Init();
            if (!HasFfmpeg)
            {
                LastError = L.T("下载完成但未能启用 FFmpeg。");
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return false;
        }
        finally
        {
            IsDownloading = false;
        }
    }

    private static async Task<bool> DownloadAssetAsync(string assetName, string expectedSha256, string destPath, string label, Action<string> status)
    {
        string url = DownloadBaseUrl + assetName;
        string tmpGz = destPath + ".download";
        string tmpOut = destPath + ".tmp";
        try
        {
            string dir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                long total = response.Content.Headers.ContentLength ?? -1;
                using var net = await response.Content.ReadAsStreamAsync();
                using var output = File.Create(tmpGz);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                byte[] buffer = new byte[81920];
                long done = 0;
                int lastPct = -1;
                int read;
                while ((read = await net.ReadAsync(buffer, 0, buffer.Length)) > 0)
                {
                    await output.WriteAsync(buffer, 0, read);
                    hash.AppendData(buffer, 0, read);
                    done += read;
                    if (total > 0)
                    {
                        int pct = (int)(done * 100 / total);
                        if (pct >= lastPct + 5 || pct == 100)
                        {
                            lastPct = pct;
                            status?.Invoke(L.F("正在下载 {0}… {1}%", label, pct));
                        }
                    }
                }
                await output.FlushAsync();
                string actual = Convert.ToHexString(hash.GetHashAndReset());
                if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    LastError = L.T("下载文件校验失败。");
                    return false;
                }
            }
            using (var gz = new GZipStream(File.OpenRead(tmpGz), CompressionMode.Decompress))
            using (var outFs = File.Create(tmpOut))
            {
                await gz.CopyToAsync(outFs);
            }
            File.Move(tmpOut, destPath, true);
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return false;
        }
        finally
        {
            try { if (File.Exists(tmpGz)) File.Delete(tmpGz); } catch { }
            try { if (File.Exists(tmpOut)) File.Delete(tmpOut); } catch { }
        }
    }

    private static string FindTool(string fileName, IEnumerable<string> explicitCandidates)
    {
        foreach (var c in explicitCandidates)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(c) && File.Exists(c)) return Path.GetFullPath(c);
            }
            catch { }
        }
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(Path.PathSeparator))
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                var p = Path.Combine(dir.Trim('"'), fileName);
                if (File.Exists(p)) return Path.GetFullPath(p);
            }
            catch { }
        }
        return "";
    }

    public static (int code, string stdout, string stderr) Run(
        string exe,
        IEnumerable<string> args,
        int timeoutMs = 0,
        Action<int> processStarted = null,
        Action<double> progressSeconds = null)
    {
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            return (-1, "", L.F("找不到可执行文件：{0}", exe));
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = new Process { StartInfo = psi };
        try
        {
            p.Start();
        }
        catch (Exception ex)
        {
            return (-1, "", L.F("启动失败：{0}", ex.Message));
        }
        try { processStarted?.Invoke(p.Id); } catch { }
        Task<string> outTask;
        if (progressSeconds != null)
        {
            // 使用 FFmpeg 的机器可读进度输出（-progress pipe:1），逐行解析 out_time_us。
            outTask = Task.Run(async () =>
            {
                var sb = new StringBuilder();
                try
                {
                    string line;
                    while ((line = await p.StandardOutput.ReadLineAsync()) != null)
                    {
                        sb.AppendLine(line);
                        if (line.StartsWith("out_time_us=", StringComparison.Ordinal) &&
                            long.TryParse(line.Substring("out_time_us=".Length).Trim(), out long microseconds))
                        {
                            try { progressSeconds(microseconds / 1_000_000.0); } catch { }
                        }
                    }
                }
                catch { }
                return sb.ToString();
            });
        }
        else
        {
            outTask = p.StandardOutput.ReadToEndAsync();
        }
        var errTask = p.StandardError.ReadToEndAsync();
        bool exited;
        if (timeoutMs > 0)
        {
            exited = p.WaitForExit(timeoutMs);
            if (!exited)
            {
                try { p.Kill(true); } catch { }
                return (-1, "", L.T("操作超时。"));
            }
        }
        else
        {
            p.WaitForExit();
        }
        string stdout = "", stderr = "";
        try { stdout = outTask.GetAwaiter().GetResult(); } catch { }
        try { stderr = errTask.GetAwaiter().GetResult(); } catch { }
        return (p.ExitCode, stdout, stderr);
    }

    public static bool Probe(string file, out double duration, out int width, out int height)
    {
        duration = 0; width = 0; height = 0;
        if (!string.IsNullOrEmpty(FfprobePath))
        {
            var r = Run(FfprobePath, new[]
            {
                "-v", "error", "-select_streams", "v:0",
                "-show_entries", "stream=width,height,duration:format=duration",
                "-of", "json", file,
            }, 30000);
            if (r.code == 0)
            {
                try
                {
                    var root = JsonNode.Parse(r.stdout);
                    if (root != null)
                    {
                        var streams = root["streams"] as JsonArray;
                        if (streams != null && streams.Count > 0)
                        {
                            var s = streams[0];
                            width = IntFromNode(s?["width"]);
                            height = IntFromNode(s?["height"]);
                            var d = s?["duration"]?.GetValue<string>();
                            if (!string.IsNullOrEmpty(d)) double.TryParse(d, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out duration);
                        }
                        if (duration <= 0)
                        {
                            var fd = root["format"]?["duration"]?.GetValue<string>();
                            if (!string.IsNullOrEmpty(fd))
                            {
                                double v;
                                if (double.TryParse(fd, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) duration = v;
                            }
                        }
                        if (width > 0 && height > 0) return true;
                    }
                }
                catch { }
            }
        }
        // Fallback: only ffmpeg is present on some machines (no ffprobe).
        if (string.IsNullOrEmpty(FfmpegPath)) return false;
        var rr = Run(FfmpegPath, new[] { "-hide_banner", "-i", file }, 30000);
        string text = rr.stderr ?? "";
        try
        {
            var dm = System.Text.RegularExpressions.Regex.Match(text, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
            if (dm.Success)
            {
                double hrs = double.Parse(dm.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                double min = double.Parse(dm.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                double sec = double.Parse(dm.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
                duration = hrs * 3600 + min * 60 + sec;
            }
            var vm = System.Text.RegularExpressions.Regex.Match(text, @"Video:.*?(\d{2,5})x(\d{2,5})");
            if (vm.Success)
            {
                width = int.Parse(vm.Groups[1].Value);
                height = int.Parse(vm.Groups[2].Value);
            }
        }
        catch { }
        return width > 0 && height > 0;
    }

    private static int IntFromNode(JsonNode n)
    {
        if (n == null) return 0;
        try { return n.GetValue<int>(); }
        catch
        {
            try { return int.Parse(n.ToString()); }
            catch { return 0; }
        }
    }

    public static bool ExtractFrame(string videoPath, string outputPng, double atSeconds = 0.0)
    {
        if (string.IsNullOrEmpty(FfmpegPath)) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPng))!);
            if (File.Exists(outputPng)) File.Delete(outputPng);
            var t = atSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            var r = Run(FfmpegPath, new[]
            {
                "-y", "-hide_banner", "-loglevel", "error",
                "-ss", t, "-i", videoPath, "-frames:v", "1",
                "-vf", "scale=640:-2,format=rgba", "-an", outputPng,
            }, 60000);
            return r.code == 0 && File.Exists(outputPng);
        }
        catch { return false; }
    }

    /// <summary>判断视频流是否带 alpha（透明）通道，支持 MOV/ProRes 4444、RGBA 等格式。</summary>
    public static bool HasAlphaChannel(string videoPath)
    {
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return false;
        try
        {
            if (!string.IsNullOrEmpty(FfprobePath))
            {
                var r = Run(FfprobePath, new[]
                {
                    "-v", "error", "-select_streams", "v:0",
                    "-show_entries", "stream=pix_fmt:stream_tags=alpha_mode",
                    "-of", "default=nw=1", videoPath,
                }, 30000);
                if (r.code == 0)
                {
                    bool sawPixelFormat = false;
                    bool alphaMode = false;
                    foreach (var raw in (r.stdout ?? "").Split('\n'))
                    {
                        string line = raw.Trim();
                        if (line.StartsWith("pix_fmt=", StringComparison.Ordinal))
                        {
                            sawPixelFormat = true;
                            if (IsAlphaPixelFormat(line.Substring("pix_fmt=".Length))) return true;
                        }
                        else
                        {
                            int eq = line.IndexOf('=');
                            if (eq > 0)
                            {
                                string key = line.Substring(0, eq).Trim();
                                string val = line.Substring(eq + 1).Trim();
                                if (key.EndsWith("alpha_mode", StringComparison.OrdinalIgnoreCase) &&
                                    (val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase)))
                                    alphaMode = true;
                            }
                        }
                    }
                    if (alphaMode) return true;
                    if (sawPixelFormat) return false;
                }
            }
            if (string.IsNullOrEmpty(FfmpegPath)) return false;
            var rr = Run(FfmpegPath, new[] { "-hide_banner", "-i", videoPath }, 30000);
            string text = rr.stderr ?? "";
            var m = Regex.Match(text, @"Video:[^\r\n]*?,\s*([A-Za-z0-9_]+)");
            if (m.Success && IsAlphaPixelFormat(m.Groups[1].Value)) return true;
            return Regex.IsMatch(text, @"alpha_mode\s*[=:]\s*1\b", RegexOptions.IgnoreCase);
        }
        catch { return false; }
    }

    private static bool IsAlphaPixelFormat(string fmt)
    {
        fmt = (fmt ?? "").Trim().ToLowerInvariant();
        if (fmt.Length == 0) return false;
        return fmt.StartsWith("yuva") || fmt.StartsWith("ya") || fmt.StartsWith("gbrap") ||
               fmt.StartsWith("rgba") || fmt.StartsWith("bgra") || fmt.StartsWith("argb") ||
               fmt.StartsWith("abgr") || fmt.StartsWith("ayuv") || fmt.StartsWith("vuya") ||
               fmt.StartsWith("uyva");
    }

    /// <summary>列出预览帧文件（JPG/PNG，按文件名排序）。</summary>
    public static string[] ListPreviewFrames(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return Array.Empty<string>();
        try
        {
            var list = new List<string>();
            foreach (var f in Directory.EnumerateFiles(dir))
            {
                string ext = Path.GetExtension(f);
                if (ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".png", StringComparison.OrdinalIgnoreCase))
                    list.Add(f);
            }
            list.Sort(StringComparer.Ordinal);
            return list.ToArray();
        }
        catch { return Array.Empty<string>(); }
    }

    /// <summary>编辑器实时预览用的视频帧率。</summary>
    public const double PreviewFps = 12;

    /// <summary>
    /// 把视频抽成低分辨率帧序列，供编辑器实时预览使用（最多取前 180 秒）。
    /// 普通视频用 JPEG；带 alpha 通道的视频（如透明 MOV）用 PNG 保留透明背景。
    /// 目标目录里已有对应格式的帧时直接复用；成功返回帧数，失败返回 false 并给出错误。
    /// </summary>
    public static bool ExtractPreviewFrames(string videoPath, string outDir, out int frameCount, out string error)
    {
        frameCount = 0;
        error = "";
        if (string.IsNullOrEmpty(FfmpegPath))
        {
            error = L.T("未找到 FFmpeg（ffmpeg.exe），无法准备视频预览帧。");
            return false;
        }
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath))
        {
            error = L.F("视频文件不存在：{0}", videoPath ?? "");
            return false;
        }
        try
        {
            bool isGif = Path.GetExtension(videoPath).Equals(".gif", StringComparison.OrdinalIgnoreCase);
            bool useAlpha = !isGif && HasAlphaChannel(videoPath);
            string desiredExt = useAlpha ? ".png" : ".jpg";
            if (Directory.Exists(outDir))
            {
                int existing = 0;
                foreach (var f in ListPreviewFrames(outDir))
                {
                    if (Path.GetExtension(f).Equals(desiredExt, StringComparison.OrdinalIgnoreCase))
                    {
                        existing++;
                    }
                    else
                    {
                        // 旧版本/旧素材留下的其它格式预览帧不能混用，删除后按当前素材重新生成。
                        try { File.Delete(f); } catch { }
                    }
                }
                if (existing > 0)
                {
                    frameCount = existing;
                    return true;
                }
            }
            else
            {
                Directory.CreateDirectory(outDir);
            }
            string pattern = Path.Combine(outDir, "%05d" + desiredExt);
            var args = new List<string>
            {
                "-y", "-hide_banner", "-loglevel", "error",
                "-i", videoPath, "-t", "180",
                "-vf", "fps=12,scale=480:-2:flags=bicubic" + (useAlpha ? ",format=rgba" : ""),
            };
            if (useAlpha)
            {
                args.Add("-pix_fmt"); args.Add("rgba");
            }
            else
            {
                args.Add("-q:v"); args.Add("5");
            }
            args.Add("-an");
            args.Add(pattern);
            var r = Run(FfmpegPath, args, 600000);
            int count = 0;
            foreach (var f in ListPreviewFrames(outDir))
                if (Path.GetExtension(f).Equals(desiredExt, StringComparison.OrdinalIgnoreCase)) count++;
            if (r.code != 0 || count == 0)
            {
                try
                {
                    foreach (var f in ListPreviewFrames(outDir)) File.Delete(f);
                }
                catch { }
                string tail = (r.stderr ?? "").Trim();
                if (tail.Length > 400) tail = tail.Substring(tail.Length - 400);
                error = L.F("无法准备视频预览帧（FFmpeg 退出码 {0}）：{1}", r.code, tail);
                return false;
            }
            frameCount = count;
            return true;
        }
        catch (Exception ex)
        {
            error = L.F("无法准备视频预览帧：{0}", ex.Message);
            return false;
        }
    }
}

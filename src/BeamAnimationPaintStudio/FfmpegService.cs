using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;

namespace Baps;

public static class FfmpegService
{
    public static string FfmpegPath { get; private set; } = "";
    public static string FfprobePath { get; private set; } = "";

    public static void Init()
    {
        FfmpegPath = FindTool("ffmpeg.exe", new[]
        {
            Environment.GetEnvironmentVariable("BAPS_FFMPEG"),
            Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe"),
            @"C:\Program Files\TRCCCAP\ffmpeg.exe",
            @"C:\Program Files (x86)\TRCCCAP\ffmpeg.exe",
            @"C:\ffmpeg\bin\ffmpeg.exe",
            @"C:\Program Files\ffmpeg\bin\ffmpeg.exe",
        });
        FfprobePath = FindTool("ffprobe.exe", new[]
        {
            Environment.GetEnvironmentVariable("BAPS_FFPROBE"),
            Path.Combine(AppContext.BaseDirectory, "ffprobe.exe"),
            string.IsNullOrEmpty(FfmpegPath) ? null : Path.Combine(Path.GetDirectoryName(FfmpegPath) ?? "", "ffprobe.exe"),
            @"C:\Program Files\TRCCCAP\ffprobe.exe",
            @"C:\Program Files (x86)\TRCCCAP\ffprobe.exe",
            @"C:\ffmpeg\bin\ffprobe.exe",
            @"C:\Program Files\ffmpeg\bin\ffprobe.exe",
        });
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

    public static (int code, string stdout, string stderr) Run(string exe, IEnumerable<string> args, int timeoutMs = 0)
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
        var outTask = p.StandardOutput.ReadToEndAsync();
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
                "-vf", "scale=640:-2", "-an", outputPng,
            }, 60000);
            return r.code == 0 && File.Exists(outputPng);
        }
        catch { return false; }
    }

    /// <summary>编辑器实时预览用的视频帧率。</summary>
    public const double PreviewFps = 12;

    /// <summary>
    /// 把视频抽成低分辨率 JPEG 帧序列，供编辑器实时预览使用（最多取前 180 秒）。
    /// 目标目录里已有帧时直接复用；成功返回帧数，失败返回 false 并给出错误。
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
            if (Directory.Exists(outDir))
            {
                int existing = Directory.GetFiles(outDir, "*.jpg").Length;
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
            string pattern = Path.Combine(outDir, "%05d.jpg");
            var r = Run(FfmpegPath, new[]
            {
                "-y", "-hide_banner", "-loglevel", "error",
                "-i", videoPath, "-t", "180",
                "-vf", "fps=12,scale=480:-2:flags=bicubic",
                "-q:v", "5", "-an", pattern,
            }, 600000);
            int count = Directory.GetFiles(outDir, "*.jpg").Length;
            if (r.code != 0 || count == 0)
            {
                try
                {
                    foreach (var f in Directory.GetFiles(outDir, "*.jpg")) File.Delete(f);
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

using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Baps;

public class ExportResult
{
    public bool Ok { get; set; }
    public string Error { get; set; } = "";
    public string ModDir { get; set; } = "";
    public string ZipPath { get; set; } = "";
    public string VideoPath { get; set; } = "";
    public string GlowVideoPath { get; set; } = "";
    public string Log { get; set; } = "";
    public List<string> Warnings { get; set; } = new();
}

public class ExportProgress
{
    public string Stage { get; set; } = "";
    public double Percent { get; set; }
    public int FfmpegPid { get; set; }
}

public static class ModBuilder
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp",
    };

    private static readonly string[] GenericExcludeTokens =
    {
        "interior", "seat", "gauge", "steering", "glass", "wheel", "tire", "rim",
        "aftermarket", "widebody", "modparts", "extra", "light", "carpet", "trim",
        "tarp", "frame", "cargo", "exhaust", "engine", "fuel",
    };

    private static readonly Regex MaterialKeyRegex = new(
        @"^(?<prefix>[^.]+\.skin(?:_[^.]+)?)\.(?<skin>.+)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static ExportResult Export(
        Project project,
        string projectDir,
        string gameDir,
        string outputDir,
        Action<string> log = null,
        Action<ExportProgress> progress = null)
    {
        var res = new ExportResult();
        void Log(string s)
        {
            res.Log += s + "\n";
            try { log?.Invoke(s); } catch { }
        }
        void Report(string stage, double percent, int ffmpegPid = 0)
        {
            if (progress == null) return;
            try
            {
                progress(new ExportProgress
                {
                    Stage = stage ?? "",
                    Percent = Math.Clamp(percent, 0.0, 100.0),
                    FfmpegPid = ffmpegPid,
                });
            }
            catch { }
        }

        try
        {
            if (project == null) throw new Exception(L.T("没有打开工程。"));
            if (string.IsNullOrWhiteSpace(outputDir)) throw new Exception(L.T("请选择输出目录。"));
            string vid = (project.VehicleId ?? "").Trim();
            if (!Regex.IsMatch(vid, "^[A-Za-z0-9_]+$"))
                throw new Exception(L.F("车辆 ID 无效（只允许字母、数字和下划线）：{0}", vid));
            var catalogRules = CatalogService.GetRules(vid, project.VariantId);
            bool knownOfficial = catalogRules != null && catalogRules.Count > 0;
            bool gameOk = !string.IsNullOrWhiteSpace(gameDir) &&
                          Directory.Exists(Path.Combine(gameDir, "content", "vehicles"));
            if (!gameOk && knownOfficial)
                throw new Exception(L.T("游戏目录无效，无法生成模组。"));
            if (string.IsNullOrWhiteSpace(FfmpegService.FfmpegPath))
            {
                FfmpegService.Init();
                if (string.IsNullOrWhiteSpace(FfmpegService.FfmpegPath))
                    throw new Exception(L.T("未找到 FFmpeg（ffmpeg.exe），无法转码视频。"));
            }

            string modId = MakeModId(project.ModId);
            string skinName = MakeSkinName(project.SkinName, modId);
            string tag = "@" + skinName + "_livery";
            string glowTag = "@" + skinName + "_glow";
            string partName = vid + "_skin_" + skinName;
            project.ModId = modId;
            project.SkinName = skinName;
            // 导出的模组文件夹与压缩包使用工程名称（去掉 Windows 文件名非法字符）。
            string exportName = MakeExportName(project.Name, modId);

            string uvPath = Path.Combine(projectDir, project.UvFile ?? "");
            if (!File.Exists(uvPath))
                throw new Exception(L.F("找不到工程 UV 文件：{0}", uvPath));

            // Validate visible layers and compute total duration.
            bool anyVisible = false;
            int glowLayerCount = 0;
            foreach (var layer in project.Layers ?? new List<Layer>())
            {
                layer.Missing = string.IsNullOrWhiteSpace(layer.SourcePath) || !File.Exists(layer.SourcePath);
                if (!layer.Visible)
                {
                    Log(L.F("跳过不可见图层：{0}", layer.Name ?? ""));
                    continue;
                }
                anyVisible = true;
                if (layer.Emissive) glowLayerCount++;
                if (layer.Missing)
                {
                    string shown = string.IsNullOrWhiteSpace(layer.SourcePath) ? L.T("（无路径）") : layer.SourcePath;
                    throw new Exception(L.F("图层“{0}”的源文件不存在：\n{1}\n请重新指定素材或移除该图层。", layer.Name ?? "", shown));
                }
                string ext = Path.GetExtension(layer.SourcePath);
                if (!ImageExts.Contains(ext) && !VideoExts.Contains(ext))
                    throw new Exception(L.F("图层“{0}”的素材格式不受支持：{1}", layer.Name ?? "", ext));
                if (layer.Speed <= 0)
                    throw new Exception(L.F("图层“{0}”的速度必须大于 0。", layer.Name ?? ""));
                layer.Opacity = Math.Clamp(layer.Opacity, 0, 1);
                if (layer.Length <= 0)
                    throw new Exception(L.F("图层“{0}”的长度必须大于 0 秒。", layer.Name ?? ""));
                if (layer.Length > 1800)
                    throw new Exception(L.F("图层“{0}”的显示时长超过 30 分钟。", layer.Name ?? ""));
                if (Timing.IsTimed(layer))
                {
                    if (layer.TrimStart >= layer.BaseDuration)
                        throw new Exception(L.F("图层“{0}”的原素材起点超过了素材时长。", layer.Name ?? ""));
                }
                if (Math.Max(0, layer.Start) + layer.Length > 1800.0001)
                    throw new Exception(L.F("图层“{0}”的结束时间超过 30 分钟，请调整开始时间/速度/时长。", layer.Name ?? ""));
            }
            if (!anyVisible) throw new Exception(L.T("工程中没有可见图层，无法导出。"));
            bool hasGlow = glowLayerCount > 0;
            if (project.TimelineDuration > 1800)
                throw new Exception(L.T("导出时长超过 30 分钟，请检查素材时长和图层速度。"));
            double total = Timing.Total(project);
            Report(L.T("准备导出…"), 2);

            // Output geometry and encoding parameters.
            int fps = project.Export?.Fps ?? 30;
            fps = Math.Clamp(fps, 1, 120);
            double mbps = project.Export?.BitrateMbps ?? 4.0;
            if (mbps <= 0) mbps = 4.0;
            mbps = Math.Clamp(mbps, 0.2, 200);
            int cw = project.CanvasWidth > 0 ? project.CanvasWidth : 1024;
            int ch = project.CanvasHeight > 0 ? project.CanvasHeight : 1024;
            int w = project.Export?.ResolutionWidth ?? 0;
            int h = project.Export?.ResolutionHeight ?? 0;
            if (w <= 0 && h <= 0)
            {
                w = cw;
                h = ch;
            }
            else if (w <= 0)
            {
                w = (int)Math.Round(h * (double)cw / Math.Max(1, ch));
            }
            else if (h <= 0)
            {
                h = (int)Math.Round(w * (double)ch / Math.Max(1, cw));
            }
            w = Even(Math.Clamp(w, 64, 4096));
            h = Even(Math.Clamp(h, 64, 4096));

            string outRoot = Path.GetFullPath(outputDir);
            Directory.CreateDirectory(outRoot);
            string modDir = Path.GetFullPath(Path.Combine(outRoot, exportName));
            if (!modDir.StartsWith(outRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new Exception(L.T("输出路径无效。"));
            if (Directory.Exists(modDir))
            {
                Log(L.F("输出目录已存在，覆盖：{0}", modDir));
                Directory.Delete(modDir, true);
            }
            Directory.CreateDirectory(modDir);
            string vehiclesDir = Path.Combine(modDir, "vehicles", vid);
            string htmlPath = Path.Combine(vehiclesDir, skinName + ".html");
            string jbeamPath = Path.Combine(vehiclesDir, skinName + ".jbeam");
            string materialsPath = Path.Combine(vehiclesDir, skinName + ".materials.json");
            string luaPath = Path.Combine(modDir, "lua", "vehicle", "extensions", "auto", skinName + ".lua");
            string videoName = modId + ".webm";
            string videoPath = Path.Combine(vehiclesDir, videoName);
            string glowHtmlName = skinName + "_glow.html";
            string glowHtmlPath = Path.Combine(vehiclesDir, glowHtmlName);
            string glowVideoName = modId + "_glow.webm";
            string glowVideoPath = Path.Combine(vehiclesDir, glowVideoName);
            Directory.CreateDirectory(vehiclesDir);
            Directory.CreateDirectory(Path.GetDirectoryName(luaPath)!);

            Log(L.F("开始导出：{0} / {1} / {2}", project.Name, project.VehicleName, project.VariantLabel ?? ""));
            Log(L.F("视频参数：{0}x{1} @ {2}fps，码率 {3} Mbps，时长 {4}s", w, h, fps, mbps.ToString("0.###", Inv), total.ToString("0.###", Inv)));
            if (hasGlow)
                Log(L.F("动态发光：{0} 个图层将额外导出黑底原色发光纹理。", glowLayerCount));
            foreach (var layer in project.Layers ?? new List<Layer>())
            {
                if (!layer.Visible) continue;
                if (Timing.End(layer) > total + 0.0001)
                    Log(L.F("提示：图层“{0}”结束于 {1} 秒，超过项目时长 {2} 秒，超出部分不会导出。", layer.Name ?? "", Timing.End(layer).ToString("0.###", Inv), total.ToString("0.###", Inv)));
            }
            double baseEndPct = hasGlow ? 58.0 : 88.0;
            double glowEndPct = 88.0;
            Log(L.T("转码中（FFmpeg VP9）…"));

            string EncodeVideoPass(bool glowPass, string targetPath, out int exitCode)
            {
                string passStage = glowPass ? L.T("转码发光纹理中（FFmpeg VP9）…") : L.T("转码中（FFmpeg VP9）…");
                double passStartPct = glowPass ? baseEndPct : 2.0;
                double passEndPct = glowPass ? glowEndPct : baseEndPct;
                int ffmpegPid = 0;
                int decodeThreads = GetThreadLimit("BAPS_DECODE_THREADS", 2);
                int filterThreads = GetThreadLimit("BAPS_FILTER_THREADS", 2);
                int encodeThreads = GetThreadLimit("BAPS_ENCODE_THREADS", 4);
                string passGraph = BuildFilterGraph(project, w, h, fps, glowPass, out var passInputs);
                var passArgs = new List<string> { "-y", "-hide_banner", "-loglevel", "error" };
                if (glowPass)
                {
                    passArgs.Add("-f"); passArgs.Add("lavfi");
                    passArgs.Add("-i"); passArgs.Add("color=c=black:s=" + w + "x" + h + ":r=" + fps.ToString(Inv));
                }
                else
                {
                    passArgs.Add("-loop"); passArgs.Add("1"); passArgs.Add("-framerate"); passArgs.Add(fps.ToString(Inv));
                    passArgs.Add("-threads"); passArgs.Add(decodeThreads.ToString(Inv));
                    passArgs.Add("-t"); passArgs.Add((total + 0.5).ToString("0.###", Inv));
                    passArgs.Add("-i"); passArgs.Add(uvPath);
                }
                passArgs.AddRange(passInputs);
                passArgs.Add("-filter_threads"); passArgs.Add(filterThreads.ToString(Inv));
                passArgs.Add("-filter_complex_threads"); passArgs.Add(filterThreads.ToString(Inv));
                passArgs.Add("-filter_complex"); passArgs.Add(passGraph);
                passArgs.Add("-map"); passArgs.Add("[vout]");
                passArgs.Add("-t"); passArgs.Add(total.ToString("0.###", Inv));
                passArgs.Add("-r"); passArgs.Add(fps.ToString(Inv));
                passArgs.Add("-c:v"); passArgs.Add("libvpx-vp9");
                passArgs.Add("-b:v"); passArgs.Add((mbps * 1000).ToString("0.###", Inv) + "k");
                passArgs.Add("-pix_fmt"); passArgs.Add("yuv420p");
                passArgs.Add("-an");
                passArgs.Add("-deadline"); passArgs.Add("good");
                passArgs.Add("-cpu-used"); passArgs.Add("2");
                passArgs.Add("-threads"); passArgs.Add(encodeThreads.ToString(Inv));
                if (progress != null)
                {
                    passArgs.Add("-progress"); passArgs.Add("pipe:1");
                }
                passArgs.Add(targetPath);
                Action<int> onStarted = progress == null ? null : id =>
                {
                    Volatile.Write(ref ffmpegPid, id);
                    Report(passStage, passStartPct, id);
                };
                Action<double> onProgress = progress == null ? null : seconds =>
                {
                    double local = total > 0 ? Math.Clamp(seconds / total, 0, 1) : 0;
                    Report(passStage, passStartPct + (passEndPct - passStartPct) * local, Volatile.Read(ref ffmpegPid));
                };
                Report(passStage, passStartPct);
                var passRun = FfmpegService.Run(FfmpegService.FfmpegPath, passArgs, 0, onStarted, onProgress);
                Volatile.Write(ref ffmpegPid, 0);
                exitCode = passRun.code;
                if (passRun.code != 0 || !File.Exists(targetPath) || new FileInfo(targetPath).Length == 0)
                {
                    string err = (passRun.stderr ?? "").Trim();
                    if (err.Length > 1500) err = err.Substring(err.Length - 1500);
                    return err;
                }
                Report(passStage, passEndPct);
                return null;
            }

            string baseErr = EncodeVideoPass(false, videoPath, out int baseCode);
            if (baseErr != null)
                throw new Exception(L.F("FFmpeg 转码失败（退出码 {0}）。\n{1}", baseCode, baseErr));
            Log(L.F("视频已生成：{0}（{1} KiB）", videoPath, new FileInfo(videoPath).Length / 1024));
            if (hasGlow)
            {
                Log(L.T("转码发光纹理中（FFmpeg VP9）…"));
                string glowErr = EncodeVideoPass(true, glowVideoPath, out int glowCode);
                if (glowErr != null)
                    throw new Exception(L.F("FFmpeg 转码发光视频失败（退出码 {0}）。\n{1}", glowCode, glowErr));
                Log(L.F("发光视频已生成：{0}（{1} KiB）", glowVideoPath, new FileInfo(glowVideoPath).Length / 1024));
            }

            Report(L.T("正在生成模组文件…"), 88);

            // Materials, cloned from the official vehicle package.
            string materialsJson = BuildMaterials(project, gameDir, skinName, tag, glowTag, hasGlow, res.Warnings, Log);
            WriteText(materialsPath, materialsJson);
            if (!knownOfficial)
                res.Warnings.Add(L.F("自定义/未收录车辆：皮肤部件名与材质键按惯例生成（{0}）。若游戏内未出现该皮肤，请在对应的车辆 mod 中核对皮肤部件命名与材质前缀。", partName));

            // Paint part.
            string modAuthor = string.IsNullOrWhiteSpace(project.Author) ? "Beam PaintMotion" : project.Author.Trim();
            string modVersion = string.IsNullOrWhiteSpace(project.ModVersion) ? "0.1.0" : project.ModVersion.Trim();
            string modDescription = string.IsNullOrWhiteSpace(project.Description)
                ? ("Animated paint for " + project.VehicleName + " (" + project.VehicleId + ")").Trim()
                : project.Description.Trim();
            var info = new JsonObject
            {
                ["authors"] = modAuthor,
                ["name"] = string.IsNullOrWhiteSpace(project.Name) ? "BAPS Video Paint" : project.Name,
                ["value"] = 10000,
            };
            string skinSlot = "paint_design";
            if (catalogRules != null)
            {
                foreach (var rule in catalogRules)
                {
                    if (!string.IsNullOrWhiteSpace(rule?.SkinSlot))
                    {
                        skinSlot = rule.SkinSlot.Trim();
                        break;
                    }
                }
            }
            var part = new JsonObject
            {
                ["information"] = info,
                ["slotType"] = skinSlot,
                ["globalSkin"] = skinName,
            };
            // Vehicles whose body defines a dedicated paint-skin slot (for example
            // Vivace Ardente, Miramar Ute and MD-Series School Bus) expect the official
            // paint_design skinType in addition to the variant-specific slotType.
            // Without these fields the part is chosen but its globalSkin is not applied.
            if (!string.Equals(skinSlot, "paint_design", StringComparison.OrdinalIgnoreCase))
                part["skinType"] = "paint_design";
            var jbeam = new JsonObject { [partName] = part };
            WriteText(jbeamPath, jbeam.ToJsonString(JsonUtil.WriteOpts));

            // HTML page (video -> canvas -> htmlTexture).
            double glowMul = hasGlow ? ComputeGlowBrightnessScale(project) : 1.0;
            string html = LoadTemplate("paint.html");
            html = html.Replace("__TITLE__", System.Net.WebUtility.HtmlEncode(project.Name ?? "BAPS"))
                .Replace("__VIDEO__", videoName)
                .Replace("__W__", w.ToString(Inv))
                .Replace("__H__", h.ToString(Inv))
                .Replace("__PERIOD__", total.ToString("0.###", Inv))
                .Replace("__GLOW_MUL__", "1")
                .Replace("__DEBUG__", (project.Export?.Debug ?? false) ? "true" : "false");
            WriteText(htmlPath, html);
            if (hasGlow)
            {
                string glowHtml = LoadTemplate("paint.html")
                    .Replace("__TITLE__", System.Net.WebUtility.HtmlEncode((project.Name ?? "BAPS") + " glow"))
                    .Replace("__VIDEO__", glowVideoName)
                    .Replace("__W__", w.ToString(Inv))
                    .Replace("__H__", h.ToString(Inv))
                    .Replace("__PERIOD__", total.ToString("0.###", Inv))
                    .Replace("__GLOW_MUL__", glowMul.ToString("0.######", Inv))
                    .Replace("__DEBUG__", (project.Export?.Debug ?? false) ? "true" : "false");
                WriteText(glowHtmlPath, glowHtml);
            }

            // Lua extension.
            string glowLuaConsts = hasGlow
                ? "local GLOW_TEX_TAG = \"" + glowTag + "\"\n" +
                  "local GLOW_TEX_URL = \"local://local/vehicles/" + vid + "/" + glowHtmlName + "\"\n"
                : "";
            string glowLuaInit = hasGlow
                ? "    if M.isRightSkin and not M.isGlowInit then\n" +
                  "        htmlTexture.create(GLOW_TEX_TAG, GLOW_TEX_URL, TEX_SIZE_W, TEX_SIZE_H, TEX_FPS, \"automatic\")\n" +
                  "        M.isGlowInit = true\n" +
                  "        print(\"[BAPS] htmlTexture.create(\" .. GLOW_TEX_TAG .. \", \" .. GLOW_TEX_URL .. \")\")\n" +
                  "    end\n"
                : "";
            string lua = LoadTemplate("paint.lua");
            lua = lua.Replace("__TAG__", tag)
                .Replace("__VEHID__", vid)
                .Replace("__SKIN__", skinName)
                .Replace("__W__", w.ToString(Inv))
                .Replace("__H__", h.ToString(Inv))
                .Replace("__FPS__", fps.ToString(Inv))
                .Replace("__PARTNAME__", partName)
                .Replace("__GLOW_CONSTS__", glowLuaConsts)
                .Replace("__GLOW_INIT__", glowLuaInit);
            WriteText(luaPath, lua);

            // mod_info.json and README.
            var modTags = new JsonArray();
            foreach (string tagName in SplitModTags(project.Tags)) modTags.Add(tagName);
            if (modTags.Count == 0) modTags.Add("Paint");
            var modInfo = new JsonObject
            {
                ["name"] = string.IsNullOrWhiteSpace(project.Name) ? "BAPS Video Paint" : project.Name,
                ["author"] = modAuthor,
                ["version"] = modVersion,
                ["description"] = modDescription,
                ["tags"] = modTags,
                ["directDownload"] = project.DirectDownload,
                ["downloadURL"] = (project.DownloadUrl ?? "").Trim(),
            };
            WriteText(Path.Combine(modDir, "mod_info.json"), modInfo.ToJsonString(JsonUtil.WriteOpts));

            var readme = new StringBuilder();
            readme.AppendLine(L.T("Beam PaintMotion 生成的动画涂装模组"));
            readme.AppendLine("==============================================");
            readme.AppendLine();
            readme.AppendLine(L.F("工程：{0}", project.Name));
            readme.AppendLine(L.F("作者：{0}", modAuthor));
            readme.AppendLine(L.F("版本：{0}", modVersion));
            readme.AppendLine(L.F("车辆：{0}（{1}） / {2}", project.VehicleName, project.VehicleId, project.VariantLabel ?? ""));
            readme.AppendLine(L.F("皮肤：{0}（选择喷漆时可见，部件名 {1}）", skinName, partName));
            readme.AppendLine(L.F("调试叠加：{0}", (project.Export?.Debug ?? false) ? L.T("开启") : L.T("关闭")));
            readme.AppendLine(L.F("工程总时长：{0} 秒；不可见图层不会导出；不透明度按工程设置处理。", total.ToString("0.###", Inv)));
            readme.AppendLine(L.F("视频：{0}x{1} @{2}fps，{3} Mbps，VP9 WebM，静音", w, h, fps, mbps.ToString("0.###", Inv)));
            if (hasGlow)
                readme.AppendLine(L.F("动态发光：{0} 个图层，另导出发光视频 {1}（黑底原色，保留素材颜色，明暗由各层的发光亮度决定）", glowLayerCount, glowVideoName));
            readme.AppendLine();
            readme.AppendLine(L.T("安装：把本文件夹（或 zip）复制到 BeamNG.drive 用户目录的 mods 文件夹，"));
            readme.AppendLine(L.T("      例如 <用户数据目录>\\mods\\unpacked\\，然后在车辆配置里选择该皮肤。"));
            readme.AppendLine(L.T("车辆 UV 来源：游戏自身 content\\vehicles 中的官方车辆数据（未随本软件分发）。"));
            readme.AppendLine(L.F("游戏版本：{0}", project.GameVersion ?? ""));
            WriteText(Path.Combine(modDir, "README.txt"), readme.ToString());

            Log(L.F("生成模组文件：{0}", modDir));

            // Zip package.
            string zipPath = Path.Combine(outRoot, exportName + ".zip");
            try
            {
                Report(L.T("正在打包…"), 96);
                if (File.Exists(zipPath)) File.Delete(zipPath);
                ZipFile.CreateFromDirectory(modDir, zipPath, CompressionLevel.Optimal, false);
                Log(L.F("已打包：{0}", zipPath));
            }
            catch (Exception ex)
            {
                res.Warnings.Add(L.F("打包 zip 失败（模组文件夹仍可用）：{0}", ex.Message));
            }

            res.Ok = true;
            res.ModDir = modDir;
            res.ZipPath = File.Exists(zipPath) ? zipPath : "";
            res.VideoPath = videoPath;
            res.GlowVideoPath = hasGlow ? glowVideoPath : "";
            Report(L.T("导出完成。"), 100);
            Log(L.T("导出完成。"));
            return res;
        }
        catch (Exception ex)
        {
            res.Ok = false;
            res.Error = ex.Message;
            Log(L.F("导出失败：{0}", ex.Message));
            return res;
        }
    }

    public static void ResolveOutputSize(Project project, out int w, out int h)
    {
        int cw = project?.CanvasWidth > 0 ? project.CanvasWidth : 1024;
        int ch = project?.CanvasHeight > 0 ? project.CanvasHeight : 1024;
        int rw = project?.Export?.ResolutionWidth ?? 0;
        int rh = project?.Export?.ResolutionHeight ?? 0;
        if (rw <= 0 && rh <= 0) { rw = cw; rh = ch; }
        else if (rw <= 0) rw = (int)Math.Round(rh * (double)cw / Math.Max(1, ch));
        else if (rh <= 0) rh = (int)Math.Round(rw * (double)ch / Math.Max(1, cw));
        w = Even(Math.Clamp(rw, 64, 4096));
        h = Even(Math.Clamp(rh, 64, 4096));
    }

    public static double RecommendedMbps(int width, int height, int fps)
    {
        double v = width * (double)height * Math.Max(1, fps) * 0.08 / 1000000.0;
        return Math.Round(Math.Clamp(v, 0.5, 80.0), 1);
    }

    private static string ResolveVehicleZip(Project project, string gameDir, out string tempZip,
        List<string> warnings, Action<string> log)
    {
        tempZip = null;
        string vid = (project.VehicleId ?? "").Trim();
        string src = (project.VehicleSource ?? "").Trim().Trim('"');
        if (src.Length > 0)
        {
            if (File.Exists(src)) return src;
            if (Directory.Exists(src))
            {
                tempZip = Path.Combine(Path.GetTempPath(), "baps_vehicle_" + Guid.NewGuid().ToString("N") + ".zip");
                ZipFile.CreateFromDirectory(src, tempZip);
                warnings?.Add(L.F("自定义车辆包是文件夹，已临时打包为 zip 用于生成材质：{0}", src));
                log?.Invoke(L.F("自定义车辆包（文件夹）已临时打包：{0}", src));
                return tempZip;
            }
            throw new Exception(L.F("工程指定的车辆包不存在：\n{0}\n请在工程中重新指定车辆包，或把该车辆包放回原位置。", src));
        }
        bool gameOk = !string.IsNullOrWhiteSpace(gameDir) &&
                      Directory.Exists(Path.Combine(gameDir, "content", "vehicles"));
        if (gameOk)
        {
            string official = Path.Combine(gameDir, "content", "vehicles", vid + ".zip");
            if (File.Exists(official)) return official;
        }
        var roots = new List<string>();
        string env = Environment.GetEnvironmentVariable("BAPS_BEAMNG_USERDATA");
        if (!string.IsNullOrWhiteSpace(env))
        {
            roots.Add(Path.Combine(env, "current"));
            roots.Add(env);
        }
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(local))
        {
            string ud = Path.Combine(local, "BeamNG.drive");
            if (Directory.Exists(ud))
            {
                roots.Add(Path.Combine(ud, "current"));
                try
                {
                    foreach (var d in Directory.GetDirectories(ud))
                        roots.Add(Path.Combine(d, "current"));
                }
                catch { }
            }
        }
        foreach (var r in roots)
        {
            if (string.IsNullOrWhiteSpace(r)) continue;
            string unpacked = Path.Combine(r, "mods", "unpacked");
            string dir = Path.Combine(unpacked, vid);
            if (Directory.Exists(dir))
            {
                tempZip = Path.Combine(Path.GetTempPath(), "baps_vehicle_" + Guid.NewGuid().ToString("N") + ".zip");
                ZipFile.CreateFromDirectory(dir, tempZip);
                warnings?.Add(L.F("从 BeamNG 用户目录找到解包的车辆 mod 并临时打包：{0}", dir));
                log?.Invoke(L.F("使用用户目录车辆 mod：{0}", dir));
                return tempZip;
            }
            string z = Path.Combine(r, "mods", vid + ".zip");
            if (File.Exists(z)) return z;
            string zu = Path.Combine(unpacked, vid + ".zip");
            if (File.Exists(zu)) return zu;
        }
        throw new Exception(L.F("找不到车辆包：车辆 ID {0}\n请执行以下任一操作：\n1) 在工程中重新指定车辆包（zip 或解包文件夹）；\n2) 把官方车辆 zip 放在 <游戏目录>\\content\\vehicles\\{0}.zip；\n3) 把 mod 的车辆文件夹解压到 BeamNG 用户目录的 mods\\unpacked\\{0}。", vid));
    }

    public static ExportResult RenderPreview(Project project, string projectDir, string outputPath, Action<string> log = null)
    {
        var res = new ExportResult();
        void Log(string s)
        {
            res.Log += s + "\n";
            try { log?.Invoke(s); } catch { }
        }
        try
        {
            if (project == null) throw new Exception(L.T("没有打开工程。"));
            if (string.IsNullOrWhiteSpace(outputPath)) throw new Exception(L.T("没有指定预览输出路径。"));
            if (string.IsNullOrWhiteSpace(FfmpegService.FfmpegPath))
            {
                FfmpegService.Init();
                if (string.IsNullOrWhiteSpace(FfmpegService.FfmpegPath))
                    throw new Exception(L.T("未找到 FFmpeg（ffmpeg.exe），无法生成预览动画。"));
            }
            string uvPath = Path.Combine(projectDir, project.UvFile ?? "");
            if (!File.Exists(uvPath)) throw new Exception(L.F("找不到工程 UV 文件：{0}", uvPath));
            bool anyVisible = false;
            foreach (var layer in project.Layers ?? new List<Layer>())
            {
                if (!layer.Visible) continue;
                anyVisible = true;
                if (string.IsNullOrWhiteSpace(layer.SourcePath) || !File.Exists(layer.SourcePath))
                    throw new Exception(L.F("图层“{0}”的源文件不存在，无法生成预览。", layer.Name ?? ""));
                string ext = Path.GetExtension(layer.SourcePath);
                if (!ImageExts.Contains(ext) && !VideoExts.Contains(ext))
                    throw new Exception(L.F("图层“{0}”的素材格式不受支持：{1}", layer.Name ?? "", ext));
                if (layer.Speed <= 0)
                    throw new Exception(L.F("图层“{0}”的速度必须大于 0。", layer.Name ?? ""));
                if (layer.Length <= 0)
                    throw new Exception(L.F("图层“{0}”的长度必须大于 0 秒。", layer.Name ?? ""));
            }
            if (!anyVisible) throw new Exception(L.T("工程中没有可见图层，无法生成预览。"));
            double total = Timing.Total(project);
            if (total > 300)
            {
                total = 300;
                res.Warnings.Add(L.T("预览动画仅生成前 300 秒，完整时长请以实际导出为准。"));
            }
            int cw = project.CanvasWidth > 0 ? project.CanvasWidth : 1024;
            int ch = project.CanvasHeight > 0 ? project.CanvasHeight : 1024;
            int ph = 360;
            int pw = Even(Math.Clamp((int)Math.Round(ph * (double)cw / Math.Max(1, ch)), 64, 2560));
            int fps = 30;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
            string graph = BuildFilterGraph(project, pw, ph, fps, false, out var inputs);
            var args = new List<string> { "-y", "-hide_banner", "-loglevel", "error" };
            args.Add("-loop"); args.Add("1"); args.Add("-framerate"); args.Add(fps.ToString(Inv));
            args.Add("-i"); args.Add(uvPath);
            args.AddRange(inputs);
            args.Add("-filter_complex"); args.Add(graph);
            args.Add("-map"); args.Add("[vout]");
            args.Add("-t"); args.Add(total.ToString("0.###", Inv));
            args.Add("-r"); args.Add(fps.ToString(Inv));
            args.Add("-c:v"); args.Add("libx264");
            args.Add("-preset"); args.Add("veryfast");
            args.Add("-crf"); args.Add("26");
            args.Add("-pix_fmt"); args.Add("yuv420p");
            args.Add("-movflags"); args.Add("+faststart");
            args.Add("-an");
            args.Add(outputPath);
            Log(L.F("生成预览动画（{0}x{1}，前 {2} 秒）…", pw, ph, total.ToString("0.###", Inv)));
            var run = FfmpegService.Run(FfmpegService.FfmpegPath, args, 0);
            if (run.code != 0 || !File.Exists(outputPath) || new FileInfo(outputPath).Length == 0)
            {
                string err = (run.stderr ?? "").Trim();
                if (err.Length > 1500) err = err.Substring(err.Length - 1500);
                throw new Exception(L.F("生成预览失败（FFmpeg 退出码 {0}）。\n{1}", run.code, err));
            }
            res.Ok = true;
            res.VideoPath = outputPath;
            Log(L.F("预览已生成：{0}", outputPath));
        }
        catch (Exception ex)
        {
            res.Ok = false;
            res.Error = ex.Message;
            Log(L.F("预览生成失败：{0}", ex.Message));
        }
        return res;
    }

    private static readonly HashSet<string> VideoExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".webm", ".mp4", ".mov", ".mkv", ".avi", ".m4v", ".ogv",
    };

    /// <summary>把工程里的标签文本（逗号/分号/换行分隔）拆成去重后的标签列表。</summary>
    private static List<string> SplitModTags(string input)
    {
        var list = new List<string>();
        foreach (string raw in Regex.Split(input ?? "", @"[,;，；\r\n]+"))
        {
            string t = raw.Trim();
            if (t.Length == 0) continue;
            bool exists = false;
            foreach (string x in list)
                if (string.Equals(x, t, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
            if (!exists) list.Add(t);
        }
        return list;
    }

    private static string MakeModId(string input)
    {
        var s = Regex.Replace(input ?? "", "[^A-Za-z0-9_]", "");
        if (string.IsNullOrWhiteSpace(s) || !char.IsLetter(s[0]))
            s = "baps_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
        if (s.Length > 40) s = s.Substring(0, 40);
        return s.ToLowerInvariant();
    }

    private static string MakeSkinName(string input, string modId)
    {
        var s = Regex.Replace(input ?? "", "[^A-Za-z0-9_]", "");
        if (string.IsNullOrWhiteSpace(s) || !char.IsLetter(s[0])) s = "baps_" + modId;
        if (s.Length > 48) s = s.Substring(0, 48);
        return s.ToLowerInvariant();
    }

    /// <summary>导出文件夹/压缩包名：工程名去掉非法字符，空则退回模组 ID。</summary>
    private static string MakeExportName(string projectName, string fallback)
    {
        string s = (projectName ?? "").Trim();
        foreach (char c in Path.GetInvalidFileNameChars())
            s = s.Replace(c, '_');
        s = Regex.Replace(s, @"\s+", " ").Trim().TrimEnd('.', ' ');
        if (s.Length > 80) s = s.Substring(0, 80).TrimEnd('.', ' ');
        if (s.Length == 0) s = fallback;
        string baseName = s.Split('.')[0].Trim().ToUpperInvariant();
        if (baseName == "CON" || baseName == "PRN" || baseName == "AUX" || baseName == "NUL" ||
            Regex.IsMatch(baseName, @"^(COM|LPT)[1-9]$"))
            s = "_" + s;
        return s;
    }

    /// <summary>导出面板/日志显示的导出文件名（不含 .zip 扩展名）。</summary>
    public static string ResolveExportBaseName(Project project)
    {
        string modId = project != null && !string.IsNullOrWhiteSpace(project.ModId) ? project.ModId : "baps_mod";
        return MakeExportName(project?.Name, modId);
    }

    private static int Even(int v)
    {
        v = Math.Max(2, v);
        if ((v & 1) != 0) v++;
        return v;
    }

    /// <summary>取可见发光图层中最大的发光亮度。发光视频按该值归一化以保留暗部精度，网页播放时再按该值在 canvas 中压暗。</summary>
    private static double ComputeGlowBrightnessScale(Project project)
    {
        double max = 0;
        foreach (var layer in project?.Layers ?? new List<Layer>())
        {
            if (layer == null || !layer.Visible || !layer.Emissive) continue;
            double b = Layer.NormalizeEmissiveBrightness(layer.EmissiveBrightness);
            if (b > max) max = b;
        }
        return max > 0 ? max : 1.0;
    }

    // 多图层/多视频时 FFmpeg 默认会按 CPU 数量开大量解码和滤镜线程；限制峰值内存，
    // 同时保留环境变量便于在低内存机器或性能旋钮上继续调优。
    private static int GetThreadLimit(string name, int fallback)
    {
        string raw = Environment.GetEnvironmentVariable(name);
        return int.TryParse(raw, out int value) && value >= 1 && value <= 128 ? value : fallback;
    }

    private static string BuildFilterGraph(Project project, int w, int h, int fps, bool glowPass, out List<string> inputArgs)
    {
        double glowScale = ComputeGlowBrightnessScale(project);
        int decodeThreads = GetThreadLimit("BAPS_DECODE_THREADS", 2);
        double projectTotal = Timing.Total(project);
        var layers = new List<Layer>();
        foreach (var l in project.Layers ?? new List<Layer>())
        {
            if (l == null || !l.Visible) continue;
            if (glowPass && !l.Emissive) continue;
            layers.Add(l);
            // 映射模式（图层属性）：在该图层紧上方插入镜像副本，保持原图层的叠放顺序。
            if (SymmetryUtil.IsMapActive(l))
            {
                var mirrored = SymmetryUtil.MirroredLayer(l, keepId: false);
                if (mirrored != null)
                {
                    mirrored.Visible = true;
                    layers.Add(mirrored);
                }
            }
        }
        inputArgs = new List<string>();
        var sb = new StringBuilder();
        if (glowPass)
            sb.Append("[0:v]format=rgba[bg];");
        else
            sb.Append("[0:v]scale=").Append(w).Append(':').Append(h).Append(":flags=lanczos,setsar=1,format=rgba[bg];");
        for (int i = 0; i < layers.Count; i++)
        {
            var layer = layers[i];
            string ext = Path.GetExtension(layer.SourcePath ?? "").ToLowerInvariant();
            bool animated = !(ImageExts.Contains(ext) && !ext.Equals(".gif", StringComparison.OrdinalIgnoreCase));
            double layerSpeed = layer.Speed > 0 ? layer.Speed : 1.0;
            // 输入无限循环时给出有限上限，避免滤镜图在长导出中无限预读而持续增加内存。
            double inputCap = Math.Clamp(Math.Max(0, layer.TrimStart) + projectTotal * Math.Max(1.0, layerSpeed) + 0.5, 0.1, 1802.0);
            if (!animated)
            {
                inputArgs.Add("-loop"); inputArgs.Add("1");
                inputArgs.Add("-framerate"); inputArgs.Add(fps.ToString(Inv));
                inputArgs.Add("-threads"); inputArgs.Add(decodeThreads.ToString(Inv));
                inputArgs.Add("-t"); inputArgs.Add(inputCap.ToString("0.###", Inv));
                inputArgs.Add("-i"); inputArgs.Add(layer.SourcePath);
            }
            else if (layer.Loop)
            {
                inputArgs.Add("-stream_loop"); inputArgs.Add("-1");
                inputArgs.Add("-threads"); inputArgs.Add(decodeThreads.ToString(Inv));
                inputArgs.Add("-t"); inputArgs.Add(inputCap.ToString("0.###", Inv));
                inputArgs.Add("-i"); inputArgs.Add(layer.SourcePath);
            }
            else
            {
                // 播完停在最后一帧：只读入一次，源素材播完后由 tpad 克隆最后一帧。
                inputArgs.Add("-threads"); inputArgs.Add(decodeThreads.ToString(Inv));
                inputArgs.Add("-t"); inputArgs.Add(inputCap.ToString("0.###", Inv));
                inputArgs.Add("-i"); inputArgs.Add(layer.SourcePath);
            }
            int lw = Math.Max(2, (int)Math.Round(w * Math.Max(0.0001, layer.Width)));
            int lh = Math.Max(2, (int)Math.Round(h * Math.Max(0.0001, layer.Height)));
            int x = (int)Math.Round(w * layer.X);
            int y = (int)Math.Round(h * layer.Y);
            double speed = layer.Speed > 0 ? layer.Speed : 1.0;
            double start = Math.Max(0, layer.Start);
            double end = Timing.End(layer);
            bool timed = Timing.IsTimed(layer);
            double opacity = Math.Clamp(layer.Opacity, 0, 1);
            double rotation = double.IsNaN(layer.Rotation) || double.IsInfinity(layer.Rotation) ? 0 : layer.Rotation;
            double rad = rotation * Math.PI / 180.0;
            int rotW = lw, rotH = lh;

            sb.Append('[').Append(i + 1).Append(":v]scale=").Append(lw).Append(':').Append(lh)
                .Append(":flags=lanczos,setsar=1,fps=").Append(fps.ToString(Inv)).Append(",format=rgba");
            if (layer.FlipH) sb.Append(",hflip");
            if (layer.FlipV) sb.Append(",vflip");
            // FFmpeg 的 rotate 正角度为顺时针，与编辑器 RotateTransform 的方向一致。
            if (Math.Abs(rotation) > 0.0001)
            {
                rotW = Math.Max(2, (int)Math.Ceiling(Math.Abs(lw * Math.Cos(rad)) + Math.Abs(lh * Math.Sin(rad))));
                rotH = Math.Max(2, (int)Math.Ceiling(Math.Abs(lw * Math.Sin(rad)) + Math.Abs(lh * Math.Cos(rad))));
                sb.Append(",rotate=").Append(rad.ToString("0.######", Inv))
                    .Append(":ow=").Append(rotW).Append(":oh=").Append(rotH)
                    .Append(":fillcolor=black@0");
            }
            if (timed && layer.TrimStart > 0.0001)
                sb.Append(",trim=start=").Append(Math.Min(layer.TrimStart, layer.BaseDuration).ToString("0.####", Inv));
            if (timed && Math.Abs(speed - 1.0) > 0.0001)
                sb.Append(",setpts=(PTS-STARTPTS)/").Append(speed.ToString("0.####", Inv));
            else if (timed && layer.TrimStart > 0.0001)
                sb.Append(",setpts=PTS-STARTPTS");
            if (animated && !layer.Loop)
            {
                double pad = Math.Clamp(start + Math.Max(0, layer.Length) + 1.0, 0.1, 1802);
                sb.Append(",tpad=stop_mode=clone:stop_duration=").Append(pad.ToString("0.###", Inv));
            }
            if (glowPass)
            {
                // 发光 pass：直接显示勾选图层（保留原素材颜色），亮度由本层“发光亮度”压暗；
                // 图层自身透明度与不透明度照常参与合成，不再生成灰度剪影。
                // 以最亮的发光图层为 1.0 归一化，避免低亮度图层在 8-bit 视频里被压成极暗像素；
                // 最终亮度在网页 canvas 绘制时按各层发光亮度压暗（材质保持 10000 nits）。
                double brightness = Math.Clamp(
                    Layer.NormalizeEmissiveBrightness(layer.EmissiveBrightness) / glowScale, 0.0, 1.0);
                var mixer = new List<string>();
                if (brightness < 0.999)
                {
                    string b = brightness.ToString("0.######", Inv);
                    mixer.Add("rr=" + b);
                    mixer.Add("gg=" + b);
                    mixer.Add("bb=" + b);
                }
                if (opacity < 0.999)
                    mixer.Add("aa=" + opacity.ToString("0.###", Inv));
                if (mixer.Count > 0)
                    sb.Append(",colorchannelmixer=").Append(string.Join(":", mixer));
                sb.Append("[l").Append(i).Append("];");
            }
            else
            {
                if (opacity < 0.999)
                    sb.Append(",colorchannelmixer=aa=").Append(opacity.ToString("0.###", Inv));
                sb.Append("[l").Append(i).Append("];");
            }

            int ox = x, oy = y;
            if (rotW != lw || rotH != lh)
            {
                ox = (int)Math.Round(x + lw / 2.0 - rotW / 2.0);
                oy = (int)Math.Round(y + lh / 2.0 - rotH / 2.0);
            }

            string prev = i == 0 ? "bg" : "v" + (i - 1);
            sb.Append('[').Append(prev).Append("][l").Append(i).Append("]overlay=x=").Append(ox)
                .Append(":y=").Append(oy).Append(":shortest=0");
            var conds = new List<string>();
            if (start > 0.0001) conds.Add("gte(t," + start.ToString("0.###", Inv) + ")");
            if (end > 0) conds.Add("lt(t," + end.ToString("0.###", Inv) + ")");
            if (conds.Count > 0)
                sb.Append(":enable='").Append(string.Join("*", conds)).Append('\'');
            sb.Append("[v").Append(i).Append("];");
        }
        sb.Append('[').Append(layers.Count == 0 ? "bg" : "v" + (layers.Count - 1)).Append("]format=yuv420p[vout]");
        return sb.ToString();
    }

    private static string LoadTemplate(string fileName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "data", "templates", fileName);
        if (!File.Exists(path)) throw new Exception(L.F("缺少模板文件：{0}", path));
        return File.ReadAllText(path, Encoding.UTF8);
    }

    private static void WriteText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    // ---------- Materials ----------

    private static string BuildMaterials(Project project, string gameDir, string skinName, string tag,
        string glowTag, bool hasGlow, List<string> warnings, Action<string> log)
    {
        string vehicleZip = ResolveVehicleZip(project, gameDir, out string tempZip, warnings, log);
        try
        {
        var rules = CatalogService.GetRules(project.VehicleId, project.VariantId);
        if (rules == null || rules.Count == 0) rules = DiscoverGenericRules(vehicleZip, warnings);
        if (rules == null || rules.Count == 0)
            throw new Exception(L.F("无法为车辆 {0} 找到可用的车身材质模板。", project.VehicleId));

        var root = new JsonObject();
        foreach (var rule in rules)
        {
            if (rule == null || string.IsNullOrWhiteSpace(rule.Prefix)) continue;
            string prefix = rule.Prefix.Trim();
            string sourceZip = string.Equals(rule.Source, "common", StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(gameDir, "content", "vehicles", "common.zip")
                : vehicleZip;
            var best = FindBestMaterial(sourceZip, prefix, warnings, !rule.Dynamic);
            if (best == null)
            {
                warnings.Add(L.F("找不到材质前缀 {0}（{1}），已跳过。", prefix, Path.GetFileName(sourceZip)));
                continue;
            }
            int liveryStageIndex = 1;
            var template = best;
            if (rule.Dynamic)
            {
                // Some vehicles (for example the Vivace Ardente) keep the factory livery in
                // stage 0 and the plain body paint in stage 1. Cloning such a skin and replacing
                // stage 1 would leave the factory livery visible. In that case build from the
                // plain body material and paint the livery into the material's paint stage.
                var plain = FindBaseMaterial(sourceZip, prefix);
                int paintStage = plain != null ? FindPaletteStageIndex(plain.Mat) : -1;
                if (plain != null && paintStage >= 0 &&
                    SameTexture(StageBaseColor(best.Mat, 1), StageBaseColor(plain.Mat, 1)))
                {
                    template = plain;
                    liveryStageIndex = paintStage;
                }
            }
            string newKey = prefix + "." + skinName;
            var clone = (JsonObject)JsonNode.Parse(template.Mat.ToJsonString());
            JsonUtil.SetString(clone, "name", newKey);
            JsonUtil.SetString(clone, "mapTo", newKey);
            var stages = EnsureArray(clone, "Stages");
            while (stages.Count < 2) stages.Add(new JsonObject());
            if (stages[1] is not JsonObject stage1)
            {
                stage1 = new JsonObject();
                stages[1] = stage1;
            }
            if (rule.Dynamic)
            {
                while (stages.Count <= liveryStageIndex) stages.Add(new JsonObject());
                if (stages[liveryStageIndex] is not JsonObject liveryStage)
                {
                    liveryStage = new JsonObject();
                    stages[liveryStageIndex] = liveryStage;
                }
                JsonUtil.SetString(liveryStage, "baseColorMap", tag);
                SetNode(liveryStage, "diffuseMapUseUV", 1);
                RemoveKey(liveryStage, "colorPaletteMap");
                RemoveKey(liveryStage, "colorPaletteMapUseUV");
                // Drop any remaining dynamic-texture placeholders (e.g. @DynamicTextureMetallic);
                // they belong to the game's paint system, not to our video skin.
                foreach (var prop in liveryStage.ToList())
                {
                    if (string.Equals(prop.Key, "baseColorMap", StringComparison.OrdinalIgnoreCase)) continue;
                    if (prop.Value is JsonValue v && v.TryGetValue<string>(out var sv) &&
                        sv.StartsWith("@", StringComparison.Ordinal))
                    {
                        RemoveKey(liveryStage, prop.Key);
                        RemoveKey(liveryStage, prop.Key + "UseUV");
                    }
                }
            }
            if (rule.Dynamic && hasGlow)
            {
                // 按已验证的 BeamNG 0.41 动态发光材质结构写入；只有确实存在发光图层时才添加这些字段。
                if (stages[0] is not JsonObject stage0)
                {
                    stage0 = new JsonObject();
                    stages[0] = stage0;
                }
                while (stages.Count <= liveryStageIndex) stages.Add(new JsonObject());
                if (stages[liveryStageIndex] is not JsonObject glowStage)
                {
                    glowStage = new JsonObject();
                    stages[liveryStageIndex] = glowStage;
                }
                SetNode(stage0, "emissive", true);
                SetNode(stage0, "glow", true);
                if (!ReferenceEquals(stage1, stage0))
                {
                    SetNode(stage1, "emissive", null);
                    SetNode(stage1, "glow", null);
                }
                // 发光采样必须跟随涂装层：Vivace Ardente 的涂装在 stage0，
                // 若把 emissiveMap 固定写在 stage1 会落到基础车身层，夜间不会发光。
                // 基础 ETK800 等涂装在 stage1 的车辆保持已验证的 stage0 开关 + stage1 发光图布局。
                SetNode(glowStage, "emissiveFactor",
                    new JsonArray(JsonValue.Create(1), JsonValue.Create(1), JsonValue.Create(1)));
                // 发光视频按最大发光亮度归一化以保留暗部细节；各层亮度在网页 canvas 绘制时
                // 按同一比例压暗，材质沿用已验证的 10000 nits。
                SetNode(glowStage, "emissiveIntensityNits", 10000);
                JsonUtil.SetString(glowStage, "emissiveMap", glowTag);
                SetNode(glowStage, "emissiveMapUseUV", 1);
                // 清掉其他阶段从模板继承的发光采样字段，避免重复或错层发光。
                for (int si = 0; si < stages.Count; si++)
                {
                    if (si == liveryStageIndex) continue;
                    if (stages[si] is not JsonObject other) continue;
                    RemoveKey(other, "emissiveFactor");
                    RemoveKey(other, "emissiveIntensityNits");
                    RemoveKey(other, "emissiveMap");
                    RemoveKey(other, "emissiveMapUseUV");
                }
            }
            double active = GetNumber(clone, "activeLayers");
            if (active < 2) SetNode(clone, "activeLayers", 2);
            if (!root.ContainsKey(newKey)) root[newKey] = clone;
            log?.Invoke(L.F("材质：{0} ← {1}{2}", newKey, template.Key, rule.Dynamic ? L.T("（动态）") : L.T("（静态克隆）")));
        }
        if (root.Count == 0) throw new Exception(L.F("未能生成任何材质（车辆 {0}）。", project.VehicleId));
        return root.ToJsonString(JsonUtil.WriteOpts);
        }
        finally
        {
            if (tempZip != null)
            {
                try { File.Delete(tempZip); } catch { }
            }
        }
    }

    private static List<MaterialRule> DiscoverGenericRules(string vehicleZip, List<string> warnings)
    {
        var rules = new List<MaterialRule>();
        try
        {
            using var zip = ZipFile.OpenRead(vehicleZip);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in zip.Entries)
            {
                if (!e.FullName.EndsWith(".materials.json", StringComparison.OrdinalIgnoreCase)) continue;
                JsonNode root;
                try
                {
                    var text = JsonUtil.ReadZipEntry(zip, e.FullName);
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    root = JsonUtil.ParseLenient(text);
                }
                catch { continue; }
                if (root is not JsonObject obj) continue;
                foreach (var kv in obj)
                {
                    if (kv.Value is not JsonObject m) continue;
                    var match = MaterialKeyRegex.Match(kv.Key);
                    if (!match.Success) continue;
                    string prefix = match.Groups["prefix"].Value;
                    if (seen.Contains(prefix)) continue;
                    string lower = prefix.ToLowerInvariant();
                    bool excluded = false;
                    foreach (var token in GenericExcludeTokens)
                        if (lower.Contains(token)) { excluded = true; break; }
                    if (excluded) continue;
                    if (MaterialScore(m) < 6) continue;
                    if (IsDynamicSource(e.FullName, kv.Key, m)) continue;
                    seen.Add(prefix);
                    rules.Add(new MaterialRule { Source = "vehicle", Prefix = prefix, Dynamic = true });
                }
            }
        }
        catch (Exception ex)
        {
            warnings.Add(L.F("通用材质探测失败：{0}", ex.Message));
        }
        if (rules.Count > 6)
        {
            warnings.Add(L.F("通用探测找到 {0} 个材质前缀，仅取前 6 个：{1}", rules.Count,
                string.Join(", ", rules.Take(6).Select(r => r.Prefix))));
            rules = rules.Take(6).ToList();
        }
        return rules;
    }

    private class FoundMaterial
    {
        public JsonObject Mat;
        public string Key = "";
        public int Score;
    }

    private static FoundMaterial FindBestMaterial(string zipPath, string prefix, List<string> warnings, bool preferPlain = false)
    {
        if (!File.Exists(zipPath)) return null;
        FoundMaterial bestSkin = null;
        FoundMaterial bestPlain = null;
        FoundMaterial bestAny = null;
        string want = prefix + ".";
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            foreach (var e in zip.Entries)
            {
                if (!e.FullName.EndsWith(".materials.json", StringComparison.OrdinalIgnoreCase)) continue;
                JsonNode parsed;
                try
                {
                    var text = JsonUtil.ReadZipEntry(zip, e.FullName);
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    parsed = JsonUtil.ParseLenient(text);
                }
                catch { continue; }
                if (parsed is not JsonObject obj) continue;
                bool skinFile = e.Name.IndexOf("skin", StringComparison.OrdinalIgnoreCase) >= 0;
                foreach (var kv in obj)
                {
                    if (kv.Value is not JsonObject m) continue;
                    if (!kv.Key.StartsWith(want, StringComparison.OrdinalIgnoreCase)) continue;
                    int score = MaterialScore(m);
                    // A static clone (e.g. the van body next to a video cargo box) should keep the
                    // official base paint: prefer materials that have no livery baseColorMap.
                    if (preferPlain) score += Stage1BaseColor(m) == "" ? 8 : 0;
                    bool dynamicSource = IsDynamicSource(e.FullName, kv.Key, m);
                    var cand = new FoundMaterial { Mat = m, Key = kv.Key, Score = score };
                    if (bestAny == null || score > bestAny.Score) bestAny = cand;
                    if (!dynamicSource)
                    {
                        if (bestPlain == null || score > bestPlain.Score) bestPlain = cand;
                        if (skinFile && (bestSkin == null || score > bestSkin.Score)) bestSkin = cand;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            warnings.Add(L.F("读取 {0} 失败：{1}", Path.GetFileName(zipPath), ex.Message));
        }
        return bestSkin ?? bestPlain ?? bestAny;
    }

    private static bool IsDynamicSource(string entryName, string key, JsonObject material)
    {
        if (entryName.IndexOf("dynamicDecal", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (key.IndexOf("dynamicTexture", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        var stages = JsonUtil.GetArray(material, "Stages");
        if (stages != null && stages.Count > 1 && stages[1] is JsonObject s1)
        {
            foreach (var prop in s1)
            {
                if (prop.Value is JsonValue v && v.TryGetValue<string>(out var sv) &&
                    sv.StartsWith("@DynamicTexture", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    private static int MaterialScore(JsonNode m)
    {
        int score = 0;
        var stages = JsonUtil.GetArray(m, "Stages");
        if (stages != null && stages.Count > 1 && stages[1] is JsonObject s1)
        {
            var bcm = JsonUtil.GetString(s1, "baseColorMap", "");
            if (!string.IsNullOrWhiteSpace(bcm)) score += 2;
            double uv = GetNumber(s1, "diffuseMapUseUV");
            if (Math.Abs(uv - 1.0) < 0.001) score += 4;
        }
        return score;
    }

    private static string Stage1BaseColor(JsonNode m)
    {
        return StageBaseColor(m, 1);
    }

    private static string StageBaseColor(JsonNode m, int index)
    {
        var stages = JsonUtil.GetArray(m, "Stages");
        if (stages != null && index >= 0 && index < stages.Count && stages[index] is JsonObject s)
            return JsonUtil.GetString(s, "baseColorMap", "") ?? "";
        return "";
    }

    private static bool SameTexture(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        return string.Equals(a.Trim().TrimStart('/'), b.Trim().TrimStart('/'), StringComparison.OrdinalIgnoreCase);
    }

    private static int FindPaletteStageIndex(JsonNode m)
    {
        var stages = JsonUtil.GetArray(m, "Stages");
        if (stages == null) return -1;
        for (int i = 0; i < stages.Count; i++)
        {
            if (stages[i] is JsonObject s && !string.IsNullOrWhiteSpace(JsonUtil.GetString(s, "colorPaletteMap", "")))
                return i;
        }
        return -1;
    }

    private static FoundMaterial FindBaseMaterial(string zipPath, string prefix)
    {
        if (!File.Exists(zipPath)) return null;
        string pre = prefix;
        int skinIdx = prefix.IndexOf(".skin", StringComparison.OrdinalIgnoreCase);
        if (skinIdx > 0) pre = prefix.Substring(0, skinIdx);
        if (string.IsNullOrWhiteSpace(pre)) return null;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { pre };
        if (!pre.EndsWith("_main", StringComparison.OrdinalIgnoreCase)) names.Add(pre + "_main");
        FoundMaterial fallback = null;
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            foreach (var e in zip.Entries)
            {
                if (!e.FullName.EndsWith(".materials.json", StringComparison.OrdinalIgnoreCase)) continue;
                JsonNode parsed;
                try
                {
                    var text = JsonUtil.ReadZipEntry(zip, e.FullName);
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    parsed = JsonUtil.ParseLenient(text);
                }
                catch { continue; }
                if (parsed is not JsonObject obj) continue;
                foreach (var kv in obj)
                {
                    if (kv.Value is not JsonObject m) continue;
                    if (!names.Contains(kv.Key)) continue;
                    if (FindPaletteStageIndex(m) < 0) continue;
                    if (string.IsNullOrWhiteSpace(StageBaseColor(m, 1))) continue;
                    var found = new FoundMaterial { Mat = m, Key = kv.Key };
                    if (string.Equals(kv.Key, pre, StringComparison.OrdinalIgnoreCase)) return found;
                    fallback ??= found;
                }
            }
        }
        catch { }
        return fallback;
    }

    private static JsonArray EnsureArray(JsonObject obj, string key)
    {
        var arr = JsonUtil.GetArray(obj, key);
        if (arr == null)
        {
            arr = new JsonArray();
            SetNode(obj, key, arr);
        }
        return arr;
    }

    private static void SetNode(JsonObject obj, string key, JsonNode value)
    {
        string existing = null;
        foreach (var kv in obj)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) { existing = kv.Key; break; }
        }
        if (existing != null) obj.Remove(existing);
        obj[key] = value;
    }

    private static void RemoveKey(JsonObject obj, string key)
    {
        string existing = null;
        foreach (var kv in obj)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) { existing = kv.Key; break; }
        }
        if (existing != null) obj.Remove(existing);
    }

    private static double GetNumber(JsonNode node, string key)
    {
        if (node is JsonObject obj)
        {
            foreach (var kv in obj)
            {
                if (!string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) continue;
                if (kv.Value == null) return 0;
                try { return kv.Value.GetValue<double>(); }
                catch
                {
                    try { return double.Parse(kv.Value.ToString(), Inv); }
                    catch { return 0; }
                }
            }
        }
        return 0;
    }
}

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
    public string Log { get; set; } = "";
    public List<string> Warnings { get; set; } = new();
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

    public static ExportResult Export(Project project, string projectDir, string gameDir, string outputDir, Action<string> log = null)
    {
        var res = new ExportResult();
        void L(string s)
        {
            res.Log += s + "\n";
            try { log?.Invoke(s); } catch { }
        }

        try
        {
            if (project == null) throw new Exception("没有打开工程。");
            if (string.IsNullOrWhiteSpace(gameDir) ||
                !Directory.Exists(Path.Combine(gameDir, "content", "vehicles")))
                throw new Exception("游戏目录无效，无法生成模组。");
            if (string.IsNullOrWhiteSpace(outputDir)) throw new Exception("请选择输出目录。");
            if (string.IsNullOrWhiteSpace(FfmpegService.FfmpegPath))
            {
                FfmpegService.Init();
                if (string.IsNullOrWhiteSpace(FfmpegService.FfmpegPath))
                    throw new Exception("未找到 FFmpeg（ffmpeg.exe），无法转码视频。");
            }

            string modId = MakeModId(project.ModId);
            string skinName = MakeSkinName(project.SkinName, modId);
            string tag = "@" + skinName + "_livery";
            string partName = project.VehicleId + "_skin_" + skinName;
            project.ModId = modId;
            project.SkinName = skinName;

            string uvPath = Path.Combine(projectDir, project.UvFile ?? "");
            if (!File.Exists(uvPath))
                throw new Exception("找不到工程 UV 文件：" + uvPath);

            // Validate layers and compute total duration.
            double total = 0;
            bool anyTimed = false;
            foreach (var layer in project.Layers ?? new List<Layer>())
            {
                layer.Missing = string.IsNullOrWhiteSpace(layer.SourcePath) || !File.Exists(layer.SourcePath);
                if (layer.Missing)
                {
                    string shown = string.IsNullOrWhiteSpace(layer.SourcePath) ? "（无路径）" : layer.SourcePath;
                    throw new Exception("图层“" + (layer.Name ?? "") + "”的源文件不存在：\n" + shown +
                        "\n请重新指定素材或移除该图层。");
                }
                string ext = Path.GetExtension(layer.SourcePath);
                if (!ImageExts.Contains(ext) && !VideoExts.Contains(ext))
                    throw new Exception("图层“" + (layer.Name ?? "") + "”的素材格式不受支持：" + ext);
                if (layer.BaseDuration > 0 && layer.Speed > 0)
                {
                    anyTimed = true;
                    double end = Math.Max(0, layer.Start) + layer.BaseDuration / layer.Speed;
                    if (end > total) total = end;
                }
            }
            if (!anyTimed || total <= 0) total = 1.0;
            if (total > 1800) throw new Exception("导出时长超过 30 分钟，请检查素材时长和图层速度。");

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
            string modDir = Path.GetFullPath(Path.Combine(outRoot, modId));
            if (!modDir.StartsWith(outRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new Exception("输出路径无效。");
            if (Directory.Exists(modDir))
            {
                L("输出目录已存在，覆盖：" + modDir);
                Directory.Delete(modDir, true);
            }
            Directory.CreateDirectory(modDir);
            string vehiclesDir = Path.Combine(modDir, "vehicles", project.VehicleId);
            string htmlPath = Path.Combine(vehiclesDir, skinName + ".html");
            string jbeamPath = Path.Combine(vehiclesDir, skinName + ".jbeam");
            string materialsPath = Path.Combine(vehiclesDir, skinName + ".materials.json");
            string luaPath = Path.Combine(modDir, "lua", "vehicle", "extensions", "auto", skinName + ".lua");
            string videoName = modId + ".webm";
            string videoPath = Path.Combine(vehiclesDir, videoName);
            Directory.CreateDirectory(vehiclesDir);
            Directory.CreateDirectory(Path.GetDirectoryName(luaPath)!);

            L("开始导出：" + project.Name + " / " + project.VehicleName + " / " + (project.VariantLabel ?? ""));
            L("视频参数：" + w + "x" + h + " @ " + fps + "fps，码率 " + mbps.ToString("0.###", Inv) + " Mbps，时长 " + total.ToString("0.###", Inv) + "s");
            L("转码中（FFmpeg VP9）…");

            string graph = BuildFilterGraph(project, w, h, fps, total, out var inputs);
            var args = new List<string> { "-y", "-hide_banner", "-loglevel", "error" };
            args.Add("-loop"); args.Add("1"); args.Add("-framerate"); args.Add(fps.ToString(Inv));
            args.Add("-i"); args.Add(uvPath);
            args.AddRange(inputs);
            args.Add("-filter_complex"); args.Add(graph);
            args.Add("-map"); args.Add("[vout]");
            args.Add("-t"); args.Add(total.ToString("0.###", Inv));
            args.Add("-r"); args.Add(fps.ToString(Inv));
            args.Add("-c:v"); args.Add("libvpx-vp9");
            args.Add("-b:v"); args.Add((mbps * 1000).ToString("0.###", Inv) + "k");
            args.Add("-pix_fmt"); args.Add("yuv420p");
            args.Add("-an");
            args.Add("-deadline"); args.Add("good");
            args.Add("-cpu-used"); args.Add("2");
            args.Add(videoPath);
            var run = FfmpegService.Run(FfmpegService.FfmpegPath, args, 0);
            if (run.code != 0 || !File.Exists(videoPath) || new FileInfo(videoPath).Length == 0)
            {
                string err = (run.stderr ?? "").Trim();
                if (err.Length > 1500) err = err.Substring(err.Length - 1500);
                throw new Exception("FFmpeg 转码失败（退出码 " + run.code + "）。\n" + err);
            }
            L("视频已生成：" + videoPath + "（" + (new FileInfo(videoPath).Length / 1024) + " KiB）");

            // Materials, cloned from the official vehicle package.
            string materialsJson = BuildMaterials(project, gameDir, skinName, tag, res.Warnings, L);
            WriteText(materialsPath, materialsJson);

            // Paint part.
            var info = new JsonObject
            {
                ["authors"] = "BeamAnimationPaintStudio",
                ["name"] = string.IsNullOrWhiteSpace(project.Name) ? "BAPS Video Paint" : project.Name,
                ["value"] = 10000,
            };
            var part = new JsonObject
            {
                ["information"] = info,
                ["slotType"] = "paint_design",
                ["globalSkin"] = skinName,
            };
            var jbeam = new JsonObject { [partName] = part };
            WriteText(jbeamPath, jbeam.ToJsonString(JsonUtil.WriteOpts));

            // HTML page (video -> canvas -> htmlTexture).
            string html = LoadTemplate("paint.html");
            html = html.Replace("__TITLE__", System.Net.WebUtility.HtmlEncode(project.Name ?? "BAPS"))
                .Replace("__VIDEO__", videoName)
                .Replace("__W__", w.ToString(Inv))
                .Replace("__H__", h.ToString(Inv))
                .Replace("__DEBUG__", (project.Export?.Debug ?? false) ? "true" : "false");
            WriteText(htmlPath, html);

            // Lua extension.
            string lua = LoadTemplate("paint.lua");
            lua = lua.Replace("__TAG__", tag)
                .Replace("__VEHID__", project.VehicleId)
                .Replace("__SKIN__", skinName)
                .Replace("__W__", w.ToString(Inv))
                .Replace("__H__", h.ToString(Inv))
                .Replace("__FPS__", fps.ToString(Inv))
                .Replace("__PARTNAME__", partName);
            WriteText(luaPath, lua);

            // mod_info.json and README.
            var modInfo = new JsonObject
            {
                ["name"] = string.IsNullOrWhiteSpace(project.Name) ? "BAPS Video Paint" : project.Name,
                ["author"] = "BeamAnimationPaintStudio",
                ["version"] = "0.1.0",
                ["description"] = ("Animated paint for " + project.VehicleName + " (" + project.VehicleId + ")").Trim(),
                ["tags"] = new JsonArray("Paint"),
            };
            WriteText(Path.Combine(modDir, "mod_info.json"), modInfo.ToJsonString(JsonUtil.WriteOpts));

            var readme = new StringBuilder();
            readme.AppendLine("BeamAnimationPaintStudio 生成的动画涂装模组");
            readme.AppendLine("==============================================");
            readme.AppendLine();
            readme.AppendLine("工程：" + project.Name);
            readme.AppendLine("车辆：" + project.VehicleName + "（" + project.VehicleId + "） / " + (project.VariantLabel ?? ""));
            readme.AppendLine("皮肤：" + skinName + "（选择喷漆时可见，部件名 " + partName + "）");
            readme.AppendLine("调试叠加：" + ((project.Export?.Debug ?? false) ? "开启" : "关闭"));
            readme.AppendLine("视频：" + w + "x" + h + " @" + fps + "fps，" + mbps.ToString("0.###", Inv) + " Mbps，VP9 WebM，静音");
            readme.AppendLine();
            readme.AppendLine("安装：把本文件夹（或 zip）复制到 BeamNG.drive 用户目录的 mods 文件夹，");
            readme.AppendLine("      例如 <用户数据目录>\\mods\\unpacked\\，然后在车辆配置里选择该皮肤。");
            readme.AppendLine("车辆 UV 来源：游戏自身 content\\vehicles 中的官方车辆数据（未随本软件分发）。");
            readme.AppendLine("游戏版本：" + (project.GameVersion ?? ""));
            WriteText(Path.Combine(modDir, "README.txt"), readme.ToString());

            L("生成模组文件：" + modDir);

            // Zip package.
            string zipPath = Path.Combine(outRoot, modId + ".zip");
            try
            {
                if (File.Exists(zipPath)) File.Delete(zipPath);
                ZipFile.CreateFromDirectory(modDir, zipPath, CompressionLevel.Optimal, false);
                L("已打包：" + zipPath);
            }
            catch (Exception ex)
            {
                res.Warnings.Add("打包 zip 失败（模组文件夹仍可用）：" + ex.Message);
            }

            res.Ok = true;
            res.ModDir = modDir;
            res.ZipPath = File.Exists(zipPath) ? zipPath : "";
            res.VideoPath = videoPath;
            L("导出完成。");
            return res;
        }
        catch (Exception ex)
        {
            res.Ok = false;
            res.Error = ex.Message;
            L("导出失败：" + ex.Message);
            return res;
        }
    }

    private static readonly HashSet<string> VideoExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".webm", ".mp4", ".mov", ".mkv", ".avi", ".m4v", ".ogv",
    };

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

    private static int Even(int v)
    {
        v = Math.Max(2, v);
        if ((v & 1) != 0) v++;
        return v;
    }

    private static string BuildFilterGraph(Project project, int w, int h, int fps, double total, out List<string> inputArgs)
    {
        var layers = project.Layers ?? new List<Layer>();
        inputArgs = new List<string>();
        var sb = new StringBuilder();
        sb.Append("[0:v]scale=").Append(w).Append(':').Append(h).Append(":flags=lanczos,setsar=1,format=rgba[bg];");
        for (int i = 0; i < layers.Count; i++)
        {
            var layer = layers[i];
            string ext = Path.GetExtension(layer.SourcePath).ToLowerInvariant();
            if (ImageExts.Contains(ext) && !ext.Equals(".gif", StringComparison.OrdinalIgnoreCase))
            {
                inputArgs.Add("-loop"); inputArgs.Add("1");
                inputArgs.Add("-framerate"); inputArgs.Add(fps.ToString(Inv));
                inputArgs.Add("-i"); inputArgs.Add(layer.SourcePath);
            }
            else
            {
                inputArgs.Add("-stream_loop"); inputArgs.Add("-1");
                inputArgs.Add("-i"); inputArgs.Add(layer.SourcePath);
            }
            int lw = Math.Max(2, (int)Math.Round(w * Math.Max(0.0001, layer.Width)));
            int lh = Math.Max(2, (int)Math.Round(h * Math.Max(0.0001, layer.Height)));
            int x = (int)Math.Round(w * layer.X);
            int y = (int)Math.Round(h * layer.Y);
            double speed = layer.Speed > 0 ? layer.Speed : 1.0;
            double start = Math.Max(0, layer.Start);
            sb.Append('[').Append(i + 1).Append(":v]scale=").Append(lw).Append(':').Append(lh)
                .Append(":flags=lanczos,setsar=1,fps=").Append(fps.ToString(Inv)).Append(",format=rgba");
            if (Math.Abs(speed - 1.0) > 0.0001)
                sb.Append(",setpts=(PTS-STARTPTS)/").Append(speed.ToString("0.####", Inv));
            sb.Append("[l").Append(i).Append("];");
            string prev = i == 0 ? "bg" : "v" + (i - 1);
            sb.Append('[').Append(prev).Append("][l").Append(i).Append("]overlay=x=").Append(x)
                .Append(":y=").Append(y).Append(":shortest=0");
            if (start > 0.0001)
                sb.Append(":enable='gte(t,").Append(start.ToString("0.###", Inv)).Append(")'");
            sb.Append("[v").Append(i).Append("];");
        }
        sb.Append('[').Append(layers.Count == 0 ? "bg" : "v" + (layers.Count - 1)).Append("]format=yuv420p[vout]");
        return sb.ToString();
    }

    private static string LoadTemplate(string fileName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "data", "templates", fileName);
        if (!File.Exists(path)) throw new Exception("缺少模板文件：" + path);
        return File.ReadAllText(path, Encoding.UTF8);
    }

    private static void WriteText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    // ---------- Materials ----------

    private static string BuildMaterials(Project project, string gameDir, string skinName, string tag,
        List<string> warnings, Action<string> log)
    {
        string vehicleZip = Path.Combine(gameDir, "content", "vehicles", project.VehicleId + ".zip");
        if (!File.Exists(vehicleZip)) throw new Exception("找不到车辆包：" + vehicleZip);

        var rules = CatalogService.GetRules(project.VehicleId, project.VariantId);
        if (rules == null || rules.Count == 0) rules = DiscoverGenericRules(vehicleZip, warnings);
        if (rules == null || rules.Count == 0)
            throw new Exception("无法为车辆 " + project.VehicleId + " 找到可用的车身材质模板。");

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
                warnings.Add("找不到材质前缀 " + prefix + "（" + Path.GetFileName(sourceZip) + "），已跳过。");
                continue;
            }
            string newKey = prefix + "." + skinName;
            var clone = (JsonObject)JsonNode.Parse(best.Mat.ToJsonString());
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
                JsonUtil.SetString(stage1, "baseColorMap", tag);
                SetNode(stage1, "diffuseMapUseUV", 1);
                RemoveKey(stage1, "colorPaletteMap");
                RemoveKey(stage1, "colorPaletteMapUseUV");
                // Drop any remaining dynamic-texture placeholders (e.g. @DynamicTextureMetallic);
                // they belong to the game's paint system, not to our video skin.
                foreach (var prop in stage1.ToList())
                {
                    if (string.Equals(prop.Key, "baseColorMap", StringComparison.OrdinalIgnoreCase)) continue;
                    if (prop.Value is JsonValue v && v.TryGetValue<string>(out var sv) &&
                        sv.StartsWith("@", StringComparison.Ordinal))
                    {
                        RemoveKey(stage1, prop.Key);
                        RemoveKey(stage1, prop.Key + "UseUV");
                    }
                }
            }
            double active = GetNumber(clone, "activeLayers");
            if (active < 2) SetNode(clone, "activeLayers", 2);
            if (!root.ContainsKey(newKey)) root[newKey] = clone;
            log?.Invoke("材质：" + newKey + " ← " + best.Key + (rule.Dynamic ? "（动态）" : "（静态克隆）"));
        }
        if (root.Count == 0) throw new Exception("未能生成任何材质（车辆 " + project.VehicleId + "）。");
        return root.ToJsonString(JsonUtil.WriteOpts);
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
            warnings.Add("通用材质探测失败：" + ex.Message);
        }
        if (rules.Count > 6)
        {
            warnings.Add("通用探测找到 " + rules.Count + " 个材质前缀，仅取前 6 个：" +
                string.Join(", ", rules.Take(6).Select(r => r.Prefix)));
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
            warnings.Add("读取 " + Path.GetFileName(zipPath) + " 失败：" + ex.Message);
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
        var stages = JsonUtil.GetArray(m, "Stages");
        if (stages != null && stages.Count > 1 && stages[1] is JsonObject s1)
            return JsonUtil.GetString(s1, "baseColorMap", "") ?? "";
        return "";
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

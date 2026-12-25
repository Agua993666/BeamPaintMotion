using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Baps;

public static class TranslationService
{
    private static string _loadedDir = "";
    private static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Regex Pair = new(
        "\"((?:[^\"\\\\]|\\\\.)+)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"",
        RegexOptions.Compiled);

    private static string Unescape(string s)
    {
        return s.Replace("\\\\", "\\").Replace("\\\"", "\"").Replace("\\n", "\n").Replace("\\t", "\t");
    }

    private static void EnsureLoaded(string gameDir)
    {
        if (!string.IsNullOrEmpty(_loadedDir) && string.Equals(_loadedDir, gameDir, StringComparison.OrdinalIgnoreCase)) return;
        Map.Clear();
        _loadedDir = gameDir ?? "";
        if (string.IsNullOrEmpty(gameDir)) return;
        foreach (var name in new[] { "main.translation.json", "vehiclesGenerated.translation.json" })
        {
            try
            {
                var p = Path.Combine(gameDir, "locales", "translations", "en-US", name);
                if (!File.Exists(p)) continue;
                var text = File.ReadAllText(p);
                foreach (Match m in Pair.Matches(text))
                {
                    var k = Unescape(m.Groups[1].Value);
                    if (!Map.ContainsKey(k)) Map[k] = Unescape(m.Groups[2].Value);
                }
            }
            catch { }
        }
    }

    public static string Resolve(string gameDir, string key, string fallback)
    {
        if (string.IsNullOrWhiteSpace(key)) return fallback ?? "";
        EnsureLoaded(gameDir);
        if (Map.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v)) return v;
        return fallback ?? key;
    }
}

public static class VehicleScanner
{
    private static readonly HashSet<string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Car", "Truck", "Heavy Machinery",
    };

    private static readonly string[] ExcludeTokens =
    {
        "interior", "seat", "gauge", "steering", "glass", "wheel", "tire", "rim",
        "aftermarket", "widebody", "modparts", "extra",
    };

    public static List<ScannedVehicle> Scan(string gameDir, out string error)
    {
        error = "";
        var result = new List<ScannedVehicle>();
        if (string.IsNullOrWhiteSpace(gameDir)) { error = L.T("游戏目录为空。"); return result; }
        var vehiclesDir = Path.Combine(gameDir, "content", "vehicles");
        if (!Directory.Exists(vehiclesDir)) { error = L.T("找不到 content\\vehicles。"); return result; }
        string[] zips;
        try { zips = Directory.GetFiles(vehiclesDir, "*.zip"); }
        catch (Exception ex) { error = L.F("无法读取游戏车型目录：{0}", ex.Message); return result; }

        foreach (var zipPath in zips)
        {
            var id = Path.GetFileNameWithoutExtension(zipPath);
            if (string.Equals(id, "common", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                using var zip = ZipFile.OpenRead(zipPath);
                ScannedVehicle sv = null;
                // A vehicle may expose several info_*.json variants; info.json carries the base type.
                var infoEntry = zip.Entries.FirstOrDefault(e =>
                    string.Equals(e.FullName.Replace('\\', '/'), "vehicles/" + id + "/info.json", StringComparison.OrdinalIgnoreCase));
                if (infoEntry == null)
                {
                    infoEntry = zip.Entries.FirstOrDefault(e =>
                        e.FullName.Replace('\\', '/').EndsWith("/info.json", StringComparison.OrdinalIgnoreCase));
                }
                if (infoEntry == null) continue;
                string infoText;
                using (var s = infoEntry.Open())
                using (var r = new StreamReader(s))
                    infoText = r.ReadToEnd();
                var info = JsonUtil.ParseLenient(infoText);
                var type = JsonUtil.GetString(info, "Type", "");
                if (!AllowedTypes.Contains(type)) continue; // trailers and non-drivable content stay out
                var nameKey = JsonUtil.GetString(info, "Name", "");
                var defaultPc = JsonUtil.GetString(info, "default_pc", "");
                var known = CatalogService.FindVehicle(id);
                var display = known != null && !string.IsNullOrWhiteSpace(known.Name)
                    ? known.Name
                    : TranslationService.Resolve(gameDir, nameKey, id);
                sv = new ScannedVehicle
                {
                    Id = id,
                    Name = display,
                    Category = type,
                    Known = known != null,
                };

                var knownEntries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (known != null)
                {
                    foreach (var cv in known.Variants)
                    {
                        var entryName = "vehicles/" + id + "/" + cv.Uv.Replace('\\', '/');
                        var e = FindEntry(zip, entryName);
                        if (e == null) continue;
                        knownEntries.Add(e.FullName);
                        sv.Variants.Add(new ScannedVariant
                        {
                            Id = cv.Id,
                            Label = cv.Label,
                            UvEntry = e.FullName,
                            Default = cv.Default,
                            Kind = string.IsNullOrEmpty(cv.Kind) ? "body" : cv.Kind,
                        });
                    }
                }

                // Discover any additional UV layouts (new variants, new vehicles not in the catalog).
                foreach (var e in zip.Entries)
                {
                    var full = e.FullName.Replace('\\', '/');
                    var prefix = "vehicles/" + id + "/";
                    if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (knownEntries.Contains(e.FullName)) continue;
                    if (!IsUvEntry(full)) continue;
                    var baseName = Path.GetFileNameWithoutExtension(full);
                    var vid = MakeVariantId(baseName);
                    if (sv.Variants.Any(v => string.Equals(v.Id, vid, StringComparison.OrdinalIgnoreCase))) continue;
                    sv.Variants.Add(new ScannedVariant
                    {
                        Id = vid,
                        Label = baseName,
                        UvEntry = e.FullName,
                        Default = false,
                        Kind = "body",
                    });
                }

                if (sv.Variants.Count == 0)
                {
                    sv.Variants.Add(new ScannedVariant { Id = "base", Label = L.T("（未识别 UV）"), UvEntry = "", Default = true });
                }
                if (!sv.Variants.Any(v => v.Default))
                {
                    var preferred = sv.Variants.FirstOrDefault(v => string.Equals(v.Id, defaultPc, StringComparison.OrdinalIgnoreCase));
                    if (preferred == null) preferred = sv.Variants.FirstOrDefault(v => v.Kind == "body") ?? sv.Variants[0];
                    preferred.Default = true;
                }
                // Default variant must be first and available where possible.
                var ordered = sv.Variants.OrderByDescending(v => v.Default).ThenByDescending(v => v.UvEntry.Length > 0).ThenBy(v => v.Label).ToList();
                sv.Variants = ordered;
                result.Add(sv);
            }
            catch
            {
                // A damaged/partial zip must not stop scanning the rest of the game.
            }
        }
        result = result.OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(v => v.Id).ToList();
        return result;
    }

    private static ZipArchiveEntry FindEntry(ZipArchive zip, string entryName)
    {
        var norm = entryName.Replace('\\', '/');
        var e = zip.GetEntry(norm);
        if (e != null) return e;
        foreach (var x in zip.Entries)
            if (string.Equals(x.FullName.Replace('\\', '/'), norm, StringComparison.OrdinalIgnoreCase)) return x;
        return null;
    }

    private static bool IsUvEntry(string full)
    {
        var ext = Path.GetExtension(full).ToLowerInvariant();
        if (ext != ".png" && ext != ".jpg" && ext != ".jpeg") return false;
        var file = Path.GetFileNameWithoutExtension(full).ToLowerInvariant();
        if (!file.Contains("uv")) return false;
        var lower = full.ToLowerInvariant();
        foreach (var token in ExcludeTokens)
            if (lower.Contains(token)) return false;
        return true;
    }

    private static string MakeVariantId(string name)
    {
        var s = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
        if (string.IsNullOrEmpty(s)) s = "variant";
        if (char.IsDigit(s[0])) s = "v_" + s;
        return s;
    }

    public static bool ExtractUv(string gameDir, string vehicleId, string uvEntry, string destPath, out string error)
    {
        error = "";
        var zipPath = Path.Combine(gameDir, "content", "vehicles", vehicleId + ".zip");
        if (!File.Exists(zipPath)) { error = L.F("找不到 {0}。", zipPath); return false; }
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var e = FindEntry(zip, uvEntry);
            if (e == null) { error = L.F("在压缩包中找不到 UV 条目：{0}", uvEntry); return false; }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destPath))!);
            e.ExtractToFile(destPath, true);
            return true;
        }
        catch (Exception ex)
        {
            error = L.F("提取 UV 失败：{0}", ex.Message);
            return false;
        }
    }
}

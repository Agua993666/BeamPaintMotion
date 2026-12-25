using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Baps;

public class SteamLookup
{
    public bool Ok { get; set; }
    public string GameDir { get; set; } = "";
    public string BuildId { get; set; } = "";
    public string Error { get; set; } = "";
}

public static class SteamLocator
{
    public const string AppId = "284160";
    private const string ManifestName = "appmanifest_" + AppId + ".acf";

    private static readonly Regex PairRegex = new(
        "\"((?:[^\"\\\\]|\\\\.)*)\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"",
        RegexOptions.Compiled);

    private static readonly Regex PathRegex = new(
        "\"path\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static string Normalize(string path)
    {
        try { return Path.GetFullPath(path).TrimEnd('\\', '/'); }
        catch { return (path ?? "").Trim().TrimEnd('\\', '/'); }
    }

    private static string Unescape(string s)
    {
        return s.Replace("\\\\", "\\").Replace("\\\"", "\"");
    }

    private static Dictionary<string, string> ParsePairs(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(text)) return result;
        foreach (Match m in PairRegex.Matches(text))
        {
            var k = Unescape(m.Groups[1].Value);
            var v = Unescape(m.Groups[2].Value);
            if (!result.ContainsKey(k)) result[k] = v;
        }
        return result;
    }

    private static List<string> FindSteamRoots()
    {
        var roots = new List<string>();
        void Add(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return;
            var n = Normalize(p);
            if (!roots.Any(r => string.Equals(r, n, StringComparison.OrdinalIgnoreCase))) roots.Add(n);
        }

        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            Add(k?.GetValue("SteamPath") as string);
        }
        catch { }
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam");
            Add(k?.GetValue("InstallPath") as string);
        }
        catch { }
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Valve\Steam");
            Add(k?.GetValue("InstallPath") as string);
        }
        catch { }
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam"));
        return roots;
    }

    private static List<string> ParseLibraryFolders(string steamRoot)
    {
        var libs = new List<string>();
        try
        {
            var vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf)) return libs;
            var text = File.ReadAllText(vdf);
            foreach (Match m in PathRegex.Matches(text))
            {
                var p = Normalize(Unescape(m.Groups[1].Value));
                if (!string.IsNullOrWhiteSpace(p) && !libs.Any(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase)))
                    libs.Add(p);
            }
        }
        catch { }
        return libs;
    }

    private static List<string> CollectLibraries()
    {
        var libs = new List<string>();
        void Add(string p)
        {
            var n = Normalize(p);
            if (string.IsNullOrWhiteSpace(n)) return;
            if (!libs.Any(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase))) libs.Add(n);
        }

        var roots = FindSteamRoots();
        foreach (var root in roots)
        {
            Add(root);
            foreach (var lib in ParseLibraryFolders(root)) Add(lib);
        }
        return libs;
    }

    public static SteamLookup AutoLocate()
    {
        var notInstalled = new List<string>();
        foreach (var lib in CollectLibraries())
        {
            var manifestPath = Path.Combine(lib, "steamapps", ManifestName);
            if (!File.Exists(manifestPath)) continue;
            try
            {
                var kv = ParsePairs(File.ReadAllText(manifestPath));
                if (kv.TryGetValue("appid", out var appid) && appid != AppId) continue;
                kv.TryGetValue("installdir", out var installDir);
                kv.TryGetValue("buildid", out var buildId);
                kv.TryGetValue("StateFlags", out var stateText);
                int state = 0;
                int.TryParse(stateText, out state);
                if (string.IsNullOrWhiteSpace(installDir))
                {
                    notInstalled.Add(L.F("{0}（清单缺少 installdir）", lib));
                    continue;
                }
                if ((state & 4) == 0)
                {
                    notInstalled.Add(L.F("{0}（StateFlags={1}，未处于完全安装状态）", lib, stateText));
                    continue;
                }
                var gameDir = Path.Combine(lib, "steamapps", "common", installDir);
                if (!Directory.Exists(gameDir) || !Directory.Exists(Path.Combine(gameDir, "content", "vehicles")))
                {
                    notInstalled.Add(L.F("{0}（缺少 content\\vehicles）", gameDir));
                    continue;
                }
                return new SteamLookup { Ok = true, GameDir = Normalize(gameDir), BuildId = buildId ?? "" };
            }
            catch (Exception ex)
            {
                notInstalled.Add(L.F("{0}（读取清单失败：{1}）", lib, ex.Message));
            }
        }
        var msg = L.F("未找到完整安装的 Steam 版 BeamNG.drive（AppID {0}）。", AppId);
        if (notInstalled.Count > 0) msg += " " + L.F("已发现但不合格的库：{0}", string.Join("; ", notInstalled));
        return new SteamLookup { Ok = false, Error = msg };
    }

    public static SteamLookup ValidateManual(string dir)
    {
        string full;
        try { full = Normalize(dir); } catch { return new SteamLookup { Ok = false, Error = L.T("目录路径无效。") }; }
        if (!Directory.Exists(full)) return new SteamLookup { Ok = false, Error = L.T("所选目录不存在。") };
        if (!Directory.Exists(Path.Combine(full, "content", "vehicles")))
            return new SteamLookup { Ok = false, Error = L.T("所选目录不是 BeamNG.drive 安装目录（缺少 content\\vehicles）。") };

        var common = Directory.GetParent(full);
        if (common == null || !string.Equals(common.Name, "common", StringComparison.OrdinalIgnoreCase))
            return new SteamLookup { Ok = false, Error = L.T("所选目录不是 Steam 库中的安装位置（路径应形如 <Steam库>\\steamapps\\common\\BeamNG.drive）。") };
        var steamapps = common.Parent;
        if (steamapps == null || !string.Equals(steamapps.Name, "steamapps", StringComparison.OrdinalIgnoreCase))
            return new SteamLookup { Ok = false, Error = L.T("所选目录不是 Steam 库中的安装位置（缺少 steamapps 父目录）。") };
        var manifestPath = Path.Combine(steamapps.FullName, ManifestName);
        if (!File.Exists(manifestPath))
            return new SteamLookup { Ok = false, Error = L.F("未找到 Steam 清单 appmanifest_{0}.acf，无法确认该目录来自 Steam 安装。", AppId) };

        Dictionary<string, string> kv;
        try { kv = ParsePairs(File.ReadAllText(manifestPath)); }
        catch (Exception ex) { return new SteamLookup { Ok = false, Error = L.F("读取 Steam 清单失败：{0}", ex.Message) }; }

        if (kv.TryGetValue("appid", out var appid) && appid != AppId)
            return new SteamLookup { Ok = false, Error = L.F("Steam 清单的 AppID 不是 {0}。", AppId) };
        kv.TryGetValue("installdir", out var installDir);
        if (string.IsNullOrWhiteSpace(installDir) || !string.Equals(installDir, Path.GetFileName(full), StringComparison.OrdinalIgnoreCase))
            return new SteamLookup { Ok = false, Error = L.T("Steam 清单的 installdir 与所选目录不一致。") };
        kv.TryGetValue("StateFlags", out var stateText);
        int state = 0; int.TryParse(stateText, out state);
        if ((state & 4) == 0)
            return new SteamLookup { Ok = false, Error = L.F("Steam 清单显示游戏未处于完全安装状态（StateFlags={0}）。", stateText) };

        var lib = Normalize(steamapps.Parent!.FullName);
        var roots = FindSteamRoots();
        if (roots.Count > 0)
        {
            var listed = false;
            foreach (var root in roots)
            {
                if (string.Equals(root, lib, StringComparison.OrdinalIgnoreCase)) { listed = true; break; }
                var libs = ParseLibraryFolders(root);
                if (libs.Any(x => string.Equals(x, lib, StringComparison.OrdinalIgnoreCase))) { listed = true; break; }
            }
            if (!listed)
                return new SteamLookup { Ok = false, Error = L.T("该目录不在当前 Steam 客户端的库列表中（libraryfolders.vdf），请先让 Steam 识别该库。") };
        }

        kv.TryGetValue("buildid", out var buildId);
        return new SteamLookup { Ok = true, GameDir = full, BuildId = buildId ?? "" };
    }

    public static string GetGameVersion(string gameDir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(gameDir)) return "";
            var leaf = Path.GetFileName(Normalize(gameDir));
            var steamapps = Directory.GetParent(Directory.GetParent(Normalize(gameDir))!.FullName)!.FullName;
            var manifest = Path.Combine(steamapps, ManifestName);
            if (File.Exists(manifest))
            {
                var kv = ParsePairs(File.ReadAllText(manifest));
                if (kv.TryGetValue("buildid", out var b)) return b ?? "";
            }
        }
        catch { }
        return "";
    }
}

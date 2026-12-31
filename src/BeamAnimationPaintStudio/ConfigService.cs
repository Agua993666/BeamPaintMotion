using System.IO;

namespace Baps;

public static class ConfigService
{
    private const int MaxRecent = 60;

    public static string ConfigDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeamPaintMotion");

    /// <summary>改名前的配置目录，仅用于首次启动时迁移旧配置。</summary>
    private static string LegacyConfigDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeamAnimationPaintStudio");

    public static string ConfigFile => Path.Combine(ConfigDir, "config.json");

    public static AppConfig Load()
    {
        try
        {
            // 首次以新名字启动时，把旧配置复制到新目录，保留语言、主题、游戏目录和最近工程。
            string legacyConfig = Path.Combine(LegacyConfigDir, "config.json");
            if (!File.Exists(ConfigFile) && File.Exists(legacyConfig))
            {
                Directory.CreateDirectory(ConfigDir);
                File.Copy(legacyConfig, ConfigFile, true);
            }
            if (File.Exists(ConfigFile))
            {
                var cfg = JsonUtil.Read<AppConfig>(ConfigFile);
                if (cfg.RecentProjects == null) cfg.RecentProjects = new List<RecentProject>();
                return cfg;
            }
        }
        catch { }
        return new AppConfig();
    }

    public static void Save(AppConfig cfg)
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            JsonUtil.Write(ConfigFile, cfg);
        }
        catch { }
    }

    public static bool SavedPathValid(AppConfig cfg)
    {
        if (cfg == null || string.IsNullOrWhiteSpace(cfg.GameDir)) return false;
        try
        {
            return Directory.Exists(cfg.GameDir)
                && Directory.Exists(Path.Combine(cfg.GameDir, "content", "vehicles"));
        }
        catch { return false; }
    }

    /// <summary>记录工程到“已保存的工程”列表（按工程文件路径去重，最近保存/打开的排在最前）。</summary>
    public static void RememberProject(Project p, string projectFile)
    {
        if (p == null || string.IsNullOrWhiteSpace(projectFile)) return;
        var cfg = AppState.Config;
        if (cfg == null) return;
        if (cfg.RecentProjects == null) cfg.RecentProjects = new List<RecentProject>();
        string full;
        try { full = Path.GetFullPath(projectFile); } catch { full = projectFile; }

        var entry = cfg.RecentProjects.FirstOrDefault(x =>
            string.Equals(x.Path, full, StringComparison.OrdinalIgnoreCase));
        if (entry != null) cfg.RecentProjects.Remove(entry);
        cfg.RecentProjects.Insert(0, new RecentProject
        {
            Path = full,
            Name = p.Name ?? "",
            Vehicle = (p.VehicleName ?? "") + (string.IsNullOrWhiteSpace(p.VehicleId) ? "" : " (" + p.VehicleId + ")"),
            Variant = p.VariantLabel ?? "",
            SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
        });
        while (cfg.RecentProjects.Count > MaxRecent)
            cfg.RecentProjects.RemoveAt(cfg.RecentProjects.Count - 1);
        cfg.LastProject = full;
        Save(cfg);
    }

    public static void RemoveRecent(string projectFile)
    {
        var cfg = AppState.Config;
        if (cfg?.RecentProjects == null || string.IsNullOrWhiteSpace(projectFile)) return;
        string full;
        try { full = Path.GetFullPath(projectFile); } catch { full = projectFile; }
        int removed = cfg.RecentProjects.RemoveAll(x =>
            string.Equals(x.Path, full, StringComparison.OrdinalIgnoreCase));
        if (removed > 0)
        {
            // 删除工程后不要让“上次打开的工程”继续指向它，避免退出/下次启动时被重新关联。
            if (string.Equals(cfg.LastProject, full, StringComparison.OrdinalIgnoreCase))
                cfg.LastProject = "";
            Save(cfg);
        }
    }

    /// <summary>
    /// 启动时把默认工程目录（我的文档\BeamPaintMotion 以及改名前的 我的文档\BeamAnimationPaintStudio）里
    /// 已有的 project.baps 补进最近工程列表，使升级前保存的工程也能在首页看到。
    /// </summary>
    public static void RefreshRecentFromDisk(AppConfig cfg)
    {
        if (cfg == null) return;
        if (cfg.RecentProjects == null) cfg.RecentProjects = new List<RecentProject>();
        bool changed = false;
        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        foreach (string folder in new[] { "BeamPaintMotion", "BeamAnimationPaintStudio" })
        {
            try
            {
                string root = Path.Combine(docs, folder);
                if (Directory.Exists(root))
                {
                    foreach (var file in Directory.EnumerateFiles(root, ProjectService.ProjectFileName, SearchOption.AllDirectories))
                    {
                        changed |= AddFromDisk(cfg, file);
                    }
                }
            }
            catch { }
        }
        try
        {
            if (!string.IsNullOrWhiteSpace(cfg.LastProject) && File.Exists(cfg.LastProject))
                changed |= AddFromDisk(cfg, cfg.LastProject);
        }
        catch { }

        if (changed)
        {
            cfg.RecentProjects = cfg.RecentProjects
                .OrderByDescending(x => x.SavedAt ?? "", StringComparer.Ordinal)
                .Take(MaxRecent).ToList();
            Save(cfg);
        }
    }

    private static bool AddFromDisk(AppConfig cfg, string file)
    {
        string full;
        try { full = Path.GetFullPath(file); } catch { return false; }
        if (cfg.RecentProjects.Any(x => string.Equals(x.Path, full, StringComparison.OrdinalIgnoreCase))) return false;
        try
        {
            var p = JsonUtil.Read<Project>(full);
            if (p == null) return false;
            cfg.RecentProjects.Add(new RecentProject
            {
                Path = full,
                Name = p.Name ?? "",
                Vehicle = (p.VehicleName ?? "") + (string.IsNullOrWhiteSpace(p.VehicleId) ? "" : " (" + p.VehicleId + ")"),
                Variant = p.VariantLabel ?? "",
                SavedAt = File.GetLastWriteTime(full).ToString("yyyy-MM-dd HH:mm:ss"),
            });
            return true;
        }
        catch { return false; }
    }
}

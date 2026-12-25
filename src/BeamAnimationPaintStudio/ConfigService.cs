using System.IO;

namespace Baps;

public static class ConfigService
{
    public static string ConfigDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeamAnimationPaintStudio");

    public static string ConfigFile => Path.Combine(ConfigDir, "config.json");

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigFile)) return JsonUtil.Read<AppConfig>(ConfigFile);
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
}

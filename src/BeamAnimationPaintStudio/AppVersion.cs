using System;
using System.Reflection;

namespace Baps;

/// <summary>应用版本信息：比较版本时只看主/次/修订号，忽略 +commit 构建元数据。</summary>
public static class AppVersion
{
    public static string Full { get; } = ResolveFull();

    /// <summary>界面显示用版本，例如 0.1.0。</summary>
    public static string Display { get; } = ResolveDisplay();

    /// <summary>用于更新比较的数值版本。</summary>
    public static Version Numeric { get; } = ResolveNumeric();

    private static string ResolveFull()
    {
        try
        {
            return Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? "";
        }
        catch
        {
            return "";
        }
    }

    private static string ResolveDisplay()
    {
        string v = Full.Trim();
        if (v.Length == 0)
        {
            var n = Numeric;
            return n.Major + "." + n.Minor + "." + Math.Max(n.Build, 0);
        }
        int plus = v.IndexOf('+');
        if (plus >= 0) v = v[..plus];
        return v.Trim();
    }

    private static Version ResolveNumeric()
    {
        try
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version;
            if (v != null) return new Version(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0));
        }
        catch { }
        return new Version(0, 0, 0);
    }
}

using System.Collections.Generic;

namespace Baps;

/// <summary>
/// 极简中英双语：以中文原文（或中文格式模板）作为键，查找英文翻译；缺失时回退中文。
/// </summary>
public static partial class L
{
    public static string Lang = "zh";

    public static bool IsEn => string.Equals(Lang, "en", System.StringComparison.OrdinalIgnoreCase);

    public static string T(string zh)
    {
        if (zh == null) return "";
        if (IsEn && En.TryGetValue(zh, out var en)) return en;
        return zh;
    }

    public static string F(string zhFormat, params object[] args)
    {
        var fmt = T(zhFormat);
        try { return string.Format(System.Globalization.CultureInfo.InvariantCulture, fmt, args); }
        catch { return fmt; }
    }

    private static readonly Dictionary<string, string> En = BuildEn();
}

using System;

namespace Baps;

/// <summary>
/// 统一的图层时长/工程总时长规则，编辑器、导出与预览共用。
/// 所有图层都使用显式长度（秒）与显式项目时长，不再有“0=自动”规则。
/// </summary>
public static class Timing
{
    public static double Positive(double v, double fallback) =>
        double.IsNaN(v) || double.IsInfinity(v) ? fallback : Math.Max(0, v);

    /// <summary>动图/视频才有自然时长（BaseDuration &gt; 0），仅用于旧工程迁移与界面提示。</summary>
    public static bool IsTimed(Layer l) => l != null && l.BaseDuration > 0 && l.Speed > 0;

    /// <summary>按原速素材时长、裁剪起点与倍速计算的素材自然长度（旧版自动长度规则，迁移用）。</summary>
    public static double NaturalDuration(Layer l)
    {
        if (l == null || l.BaseDuration <= 0) return 0;
        double speed = l.Speed > 0 ? l.Speed : 1;
        double trim = Math.Max(0, Math.Min(l.TrimStart, l.BaseDuration));
        return Math.Max(0, (l.BaseDuration - trim) / speed);
    }

    /// <summary>图层显式长度（秒）。</summary>
    public static double Duration(Layer l) => l == null ? 0 : Math.Max(0, l.Length);

    public static bool HasDuration(Layer l) => l != null && l.Length > 0;

    /// <summary>图层结束时间（秒）。</summary>
    public static double End(Layer l)
    {
        if (l == null) return 0;
        return Math.Max(0, l.Start) + Duration(l);
    }

    /// <summary>可见图层中最晚的结束时间；没有可见图层返回 0。</summary>
    public static double MaxLayerEnd(Project p)
    {
        if (p == null) return 0;
        double end = 0;
        foreach (var l in p.Layers ?? new System.Collections.Generic.List<Layer>())
        {
            if (!l.Visible) continue;
            end = Math.Max(end, End(l));
        }
        return end;
    }

    /// <summary>
    /// 工程总时长（显式项目时长）；旧数据或零时长时退回到可见图层最晚结束时间。
    /// </summary>
    public static double Total(Project p)
    {
        if (p == null) return 1.0;
        double total = p.TimelineDuration > 0 ? p.TimelineDuration : MaxLayerEnd(p);
        if (total <= 0) return 1.0;
        return Math.Min(1800, total);
    }
}

using System;

namespace Baps;

/// <summary>
/// 统一的图层时长/工程总时长规则，编辑器、导出与预览共用。
/// </summary>
public static class Timing
{
    public static double Positive(double v, double fallback) => double.IsNaN(v) || double.IsInfinity(v) ? fallback : Math.Max(0, v);

    /// <summary>动图/视频才有自然时长（BaseDuration &gt; 0）。</summary>
    public static bool IsTimed(Layer l) => l != null && l.BaseDuration > 0 && l.Speed > 0;

    /// <summary>按原速素材时长、裁剪起点与倍速计算的自动长度。</summary>
    public static double NaturalDuration(Layer l)
    {
        if (l == null || l.BaseDuration <= 0) return 0;
        double speed = l.Speed > 0 ? l.Speed : 1;
        double trim = Math.Max(0, Math.Min(l.TrimStart, l.BaseDuration));
        return Math.Max(0, (l.BaseDuration - trim) / speed);
    }

    /// <summary>图层实际占用的时长；静态素材返回 0（由 Length 或工程总时长决定）。</summary>
    public static double Duration(Layer l)
    {
        if (l == null) return 0;
        if (l.Length > 0) return l.Length;
        return NaturalDuration(l);
    }

    public static bool HasDuration(Layer l) => l != null && (l.Length > 0 || IsTimed(l));

    public static double End(Layer l)
    {
        if (l == null) return 0;
        return HasDuration(l) ? Math.Max(0, l.Start) + Duration(l) : double.PositiveInfinity;
    }

    /// <summary>工程总时长：优先手动 TimelineDuration，否则为可见且有长度图层的最晚结束时间。</summary>
    public static double Total(Project p)
    {
        if (p == null) return 1.0;
        if (p.TimelineDuration > 0) return Math.Min(1800, p.TimelineDuration);
        double total = 0;
        foreach (var l in p.Layers ?? new System.Collections.Generic.List<Layer>())
        {
            if (!l.Visible) continue;
            if (HasDuration(l)) total = Math.Max(total, End(l));
        }
        if (total <= 0) return 1.0;
        return Math.Min(1800, total);
    }

    /// <summary>工程自然总时长（不含手动 TimelineDuration），用于界面提示。</summary>
    public static double NaturalTotal(Project p)
    {
        if (p == null) return 1.0;
        double total = 0;
        foreach (var l in p.Layers ?? new System.Collections.Generic.List<Layer>())
        {
            if (!l.Visible) continue;
            if (HasDuration(l)) total = Math.Max(total, End(l));
        }
        return total > 0 ? Math.Min(1800, total) : 1.0;
    }
}

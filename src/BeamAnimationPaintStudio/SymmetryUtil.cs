using System;

namespace Baps;

/// <summary>
/// 对称线工具：按对称线把图层映射到另一侧的几何与翻转/旋转规则，供编辑器预览与导出共用。
/// </summary>
public static class SymmetryUtil
{
    public const string AxisHorizontal = "horizontal";
    public const string AxisVertical = "vertical";
    public const string ModeMap = "map";
    public const string ModeClone = "clone";

    /// <summary>规范化对称设置（空值/非法值回退默认），并返回同一个对象。</summary>
    public static SymmetrySettings Normalize(SymmetrySettings s)
    {
        s ??= new SymmetrySettings();
        s.Axis = string.Equals(s.Axis, AxisHorizontal, StringComparison.OrdinalIgnoreCase) ? AxisHorizontal : AxisVertical;
        s.Mode = string.Equals(s.Mode, ModeClone, StringComparison.OrdinalIgnoreCase) ? ModeClone : ModeMap;
        if (double.IsNaN(s.Position) || double.IsInfinity(s.Position)) s.Position = 0.5;
        s.Position = Math.Clamp(s.Position, 0.0, 1.0);
        return s;
    }

    /// <summary>规范化单层的对称标记，非法值返回空串。</summary>
    public static string NormalizeMode(string mode)
    {
        if (string.Equals(mode, ModeClone, StringComparison.OrdinalIgnoreCase)) return ModeClone;
        if (string.Equals(mode, ModeMap, StringComparison.OrdinalIgnoreCase)) return ModeMap;
        return "";
    }

    public static string NormalizeAxis(string axis) =>
        string.Equals(axis, AxisHorizontal, StringComparison.OrdinalIgnoreCase) ? AxisHorizontal : AxisVertical;

    /// <summary>对称线已创建且当前为映射模式。</summary>
    public static bool IsMapActive(Project project)
    {
        var s = project?.Symmetry;
        return s != null && s.Enabled && Normalize(s).Mode == ModeMap;
    }

    /// <summary>
    /// 返回按对称线映射后的图层副本（不修改源图层）。
    /// 垂直对称线（左右镜像）：X' = 2p - X - W，FlipH 取反；水平对称线（上下镜像）：Y' = 2p - Y - H，FlipV 取反；旋转角取反。
    /// keepId=true 时复用源图层 Id，让编辑器的镜像预览与本体共享同一份素材缓存。
    /// </summary>
    public static Layer MirroredLayer(Layer src, SymmetrySettings settings, bool keepId)
    {
        if (src == null) return null;
        var s = Normalize(settings);
        double p = s.Position;
        var copy = new Layer
        {
            Id = keepId ? src.Id : Guid.NewGuid().ToString("N"),
            Name = src.Name,
            SourcePath = src.SourcePath,
            X = src.X,
            Y = src.Y,
            Width = src.Width,
            Height = src.Height,
            Start = src.Start,
            Speed = src.Speed,
            BaseDuration = src.BaseDuration,
            Length = src.Length,
            TrimStart = src.TrimStart,
            Opacity = src.Opacity,
            Rotation = src.Rotation,
            FlipH = src.FlipH,
            FlipV = src.FlipV,
            Loop = src.Loop,
            Visible = src.Visible,
            Locked = src.Locked,
            PreviewPath = src.PreviewPath,
            Missing = src.Missing,
            Symmetry = "",
        };
        if (s.Axis == AxisHorizontal)
        {
            copy.Y = 2 * p - src.Y - src.Height;
            copy.FlipV = !src.FlipV;
        }
        else
        {
            copy.X = 2 * p - src.X - src.Width;
            copy.FlipH = !src.FlipH;
        }
        copy.Rotation = NormalizeRotation(-src.Rotation);
        return copy;
    }

    public static double NormalizeRotation(double deg)
    {
        if (double.IsNaN(deg) || double.IsInfinity(deg)) return 0;
        deg %= 360.0;
        if (deg > 180.0) deg -= 360.0;
        if (deg <= -180.0) deg += 360.0;
        return deg;
    }
}

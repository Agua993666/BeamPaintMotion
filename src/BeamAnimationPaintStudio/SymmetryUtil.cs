using System;

namespace Baps;

/// <summary>
/// 图层对称属性：按图层自己的对称线把图层映射/克隆到另一侧的几何与翻转/旋转规则，供编辑器预览与导出共用。
/// 映射（"map"）是图层属性；克隆是一次性动作，克隆出的新图层与源图层没有关联。
/// </summary>
public static class SymmetryUtil
{
    public const string AxisHorizontal = "horizontal";
    public const string AxisVertical = "vertical";
    public const string ModeMap = "map";

    /// <summary>规范化逻辑层的对称模式，非法值返回空串（无对称）。</summary>
    public static string NormalizeMode(string mode) =>
        string.Equals(mode, ModeMap, StringComparison.OrdinalIgnoreCase) ? ModeMap : "";

    public static string NormalizeAxis(string axis) =>
        string.Equals(axis, AxisHorizontal, StringComparison.OrdinalIgnoreCase) ? AxisHorizontal : AxisVertical;

    public static double NormalizePosition(double pos)
    {
        if (double.IsNaN(pos) || double.IsInfinity(pos)) return 0.5;
        return Math.Clamp(pos, 0.0, 1.0);
    }

    /// <summary>规范化一个图层上的对称属性。</summary>
    public static void NormalizeLayer(Layer l)
    {
        if (l == null) return;
        l.Symmetry = NormalizeMode(l.Symmetry);
        l.SymmetryAxis = NormalizeAxis(l.SymmetryAxis);
        l.SymmetryPosition = NormalizePosition(l.SymmetryPosition);
    }

    /// <summary>该图层当前处于映射模式（镜像随本体联动）。</summary>
    public static bool IsMapActive(Layer layer) => layer != null && NormalizeMode(layer.Symmetry) == ModeMap;

    /// <summary>按图层自身的方向与位置镜像。</summary>
    public static Layer MirroredLayer(Layer src, bool keepId) =>
        MirroredLayer(src, src?.SymmetryAxis, src?.SymmetryPosition ?? 0.5, keepId);

    /// <summary>
    /// 返回按给定对称线镜像后的图层副本（不修改源图层）。
    /// 垂直对称线（左右镜像）：X' = 2p - X - W，FlipH 取反；水平对称线（上下镜像）：Y' = 2p - Y - H，FlipV 取反；旋转角取反。
    /// 返回的副本关闭对称模式（克隆结果不再是映射层）。keepId=true 时复用源图层 Id，供编辑器的镜像预览共享素材缓存。
    /// </summary>
    public static Layer MirroredLayer(Layer src, string axis, double position, bool keepId)
    {
        if (src == null) return null;
        string ax = NormalizeAxis(axis);
        double p = NormalizePosition(position);
        var copy = new Layer
        {
            Id = keepId ? src.Id : Guid.NewGuid().ToString("N"),
            Name = src.Name,
            SourcePath = src.SourcePath,
            SourceAspect = src.SourceAspect,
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
            Emissive = src.Emissive,
            EmissiveBrightness = src.EmissiveBrightness,
            PreviewPath = src.PreviewPath,
            Missing = src.Missing,
            Symmetry = "",
            SymmetryAxis = ax,
            SymmetryPosition = p,
        };
        if (ax == AxisHorizontal)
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

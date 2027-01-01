using System.Text.Json.Serialization;

namespace Baps;

public class CatalogVariant
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string Uv { get; set; } = "";
    public bool Default { get; set; }
    public string Kind { get; set; } = "body";
}

public class CatalogVehicle
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string DefaultPc { get; set; } = "";
    public bool MultiUv { get; set; }
    public List<CatalogVariant> Variants { get; set; } = new();
}

public class VehicleCatalog
{
    public List<CatalogVehicle> Vehicles { get; set; } = new();
}

public class MaterialRule
{
    public string Source { get; set; } = "vehicle";
    public string Prefix { get; set; } = "";
    public bool Dynamic { get; set; } = true;
    public string SkinSlot { get; set; } = "";
}

public class MaterialMappingData
{
    public Dictionary<string, Dictionary<string, List<MaterialRule>>> Vehicles { get; set; } = new();
}

public class ScannedVariant
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string UvEntry { get; set; } = "";
    public bool Default { get; set; }
    public string Kind { get; set; } = "body";
    public bool UvAvailable => !string.IsNullOrEmpty(UvEntry);
    public override string ToString() => Label;
}

public class ScannedVehicle
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public bool Known { get; set; }
    public List<ScannedVariant> Variants { get; set; } = new();
    public override string ToString() => Name + "  (" + Id + ")";
}

public class Layer
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string SourcePath { get; set; } = "";
    /// <summary>素材首次导入（或重新指定）时的原始像素宽高比（宽/高）；0 表示旧工程尚未记录，需要时从源文件补全。</summary>
    public double SourceAspect { get; set; } = 0.0;
    public double X { get; set; } = 0.25;
    public double Y { get; set; } = 0.25;
    public double Width { get; set; } = 0.5;
    public double Height { get; set; } = 0.5;
    public double Start { get; set; } = 0.0;
    public double Speed { get; set; } = 1.0;
    public double BaseDuration { get; set; } = 0.0;
    public double Length { get; set; } = 0.0;
    public double TrimStart { get; set; } = 0.0;
    public double Opacity { get; set; } = 1.0;
    public double Rotation { get; set; } = 0.0;
    public bool FlipH { get; set; } = false;
    public bool FlipV { get; set; } = false;
    public bool Loop { get; set; } = true;
    public bool Visible { get; set; } = true;
    public bool Locked { get; set; } = false;
    /// <summary>动态发光：勾选后该图层以原素材颜色写入黑底发光纹理（亮度由发光亮度压暗）；未勾选图层在发光纹理中不发光。</summary>
    public bool Emissive { get; set; } = false;
    /// <summary>动态发光的每层亮度（0.01–1.0，禁止为 0）：1.0=保持原色亮度，越小越暗。</summary>
    public double EmissiveBrightness { get; set; } = 1.0;
    public string PreviewPath { get; set; } = "";
    /// <summary>对称模式：""=无；"map"=映射（按本层对称线把本层镜像到另一侧并随本体联动）。克隆是一次性动作，不保存为模式。</summary>
    public string Symmetry { get; set; } = "";
    /// <summary>本层对称线方向："vertical"=垂直对称线（左右镜像，位置为画布 X 比例）；"horizontal"=水平对称线（上下镜像，位置为画布 Y 比例）。</summary>
    public string SymmetryAxis { get; set; } = "vertical";
    /// <summary>本层对称线位置，0..1（沿法线方向的画布比例）。</summary>
    public double SymmetryPosition { get; set; } = 0.5;
    [JsonIgnore] public bool Missing { get; set; }

    public const double EmissiveBrightnessMin = 0.01;
    public const double EmissiveBrightnessMax = 1.0;

    /// <summary>把发光亮度限制在合法范围；NaN/无穷/小于等于 0 回落到最小亮度（禁止 0）。</summary>
    public static double NormalizeEmissiveBrightness(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < EmissiveBrightnessMin) return EmissiveBrightnessMin;
        if (value > EmissiveBrightnessMax) return EmissiveBrightnessMax;
        return value;
    }

    /// <summary>规范化原始宽高比；无效值（NaN、无穷、非正数）返回 0，表示未知。</summary>
    public static double NormalizeSourceAspect(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0) return 0;
        return value;
    }

    /// <summary>
    /// 按住 Shift 拖动右下角手柄时的宽高计算：保持素材原始像素宽高比，按鼠标位移更大的轴决定尺寸，
    /// 并把归一化宽高限制在 0.02–1.0。sourceAspect 无效时回落到拖动开始时的宽高比。
    /// </summary>
    public static (double Width, double Height) ComputeAspectResize(
        double initWidth, double initHeight, double localDx, double localDy,
        double stageWidth, double stageHeight, double sourceAspect)
    {
        stageWidth = Math.Max(1e-9, stageWidth);
        stageHeight = Math.Max(1e-9, stageHeight);
        initWidth = Math.Max(1e-9, initWidth);
        initHeight = Math.Max(1e-9, initHeight);

        // 归一化宽高比例：图层像素宽高比 = 宽/高 × (画布宽/画布高)，因此 w/h = 原始比例 × (画布高/画布宽)。
        double ratio = (sourceAspect > 0 && double.IsFinite(sourceAspect))
            ? sourceAspect * stageHeight / stageWidth
            : initWidth / initHeight;
        if (!(ratio > 0) || double.IsInfinity(ratio)) ratio = 1.0;
        // 归一化宽高各自最小 0.02、最大 1.0，可实现的宽高比范围是 0.02–50。
        ratio = Math.Clamp(ratio, 0.02, 50.0);

        double w, h;
        if (Math.Abs(localDx) >= Math.Abs(localDy))
        {
            double minW = Math.Max(0.02, 0.02 * ratio);
            double maxW = Math.Min(1.0, ratio);
            w = Math.Clamp(initWidth + localDx / stageWidth, minW, maxW);
            h = w / ratio;
        }
        else
        {
            double minH = Math.Max(0.02, 0.02 / ratio);
            double maxH = Math.Min(1.0, 1.0 / ratio);
            h = Math.Clamp(initHeight + localDy / stageHeight, minH, maxH);
            w = h * ratio;
        }
        return (Math.Clamp(w, 0.02, 1.0), Math.Clamp(h, 0.02, 1.0));
    }
}

public class ExportSettings
{
    public int Fps { get; set; } = 30;
    public double BitrateMbps { get; set; } = 4.0;
    public int ResolutionWidth { get; set; } = 2048;
    public int ResolutionHeight { get; set; } = 0;
    public bool Debug { get; set; } = false;
}

public class Project
{
    public int FormatVersion { get; set; } = 3;
    public string Name { get; set; } = "";
    public string VehicleId { get; set; } = "";
    public string VariantId { get; set; } = "";
    public string VehicleName { get; set; } = "";
    public string VariantLabel { get; set; } = "";
    public string Kind { get; set; } = "body";
    public string UvFile { get; set; } = "uv/uv.png";
    public int CanvasWidth { get; set; } = 1024;
    public int CanvasHeight { get; set; } = 1024;
    public string GameVersion { get; set; } = "";
    /// <summary>模组作者（mod_info.json 的 author 与 jbeam information.authors）；留空时回退为 Beam PaintMotion。</summary>
    public string Author { get; set; } = "";
    /// <summary>模组版本（mod_info.json 的 version）；留空时回退为 0.1.0。</summary>
    public string ModVersion { get; set; } = "";
    /// <summary>模组描述（mod_info.json 的 description）；留空时按车辆自动生成。</summary>
    public string Description { get; set; } = "";
    /// <summary>模组标签（mod_info.json 的 tags），用逗号或分号分隔。</summary>
    public string Tags { get; set; } = "";
    /// <summary>mod_info.json 的 directDownload。</summary>
    public bool DirectDownload { get; set; } = false;
    /// <summary>mod_info.json 的 downloadURL。</summary>
    public string DownloadUrl { get; set; } = "";
    public string UvSourceZip { get; set; } = "";
    public string UvSourceEntry { get; set; } = "";
    public string SkinName { get; set; } = "";
    public string ModId { get; set; } = "";
    public string VehicleSource { get; set; } = "";
    /// <summary>工程总时长（秒）。0 仅用于旧版工程缺失该字段时触发迁移；新建工程由创建面板设为 5.0。</summary>
    public double TimelineDuration { get; set; } = 0.0;
    public List<Layer> Layers { get; set; } = new();
    public ExportSettings Export { get; set; } = new();
}

public class RecentProject
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public string Vehicle { get; set; } = "";
    public string Variant { get; set; } = "";
    public string SavedAt { get; set; } = "";
}

public class AppConfig
{
    public string GameDir { get; set; } = "";
    /// <summary>用户手动指定或软件下载的 FFmpeg 可执行文件路径；为空时自动检测（程序目录下载、系统安装位置与 PATH）。</summary>
    public string FfmpegPath { get; set; } = "";
    public bool SteamValid { get; set; }
    public string BuildId { get; set; } = "";
    public string SavedAt { get; set; } = "";
    public string LastProject { get; set; } = "";
    public string Language { get; set; } = "zh";
    /// <summary>界面主题："light"（浅色 Fluent）、"dark"（深色 Fluent）或 "system"（默认，跟随 Windows 应用模式）。</summary>
    public string Theme { get; set; } = "system";
    public bool NavPaneCollapsed { get; set; }
    /// <summary>启动时恢复上次窗口大小与位置（false = 每次按显示器工作区 80% 大小居中）。</summary>
    public bool WindowRemember { get; set; }
    public int WindowX { get; set; }
    public int WindowY { get; set; }
    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    /// <summary>启动时自动检查 GitHub 上的新版本并在后台静默下载；默认开启。</summary>
    public bool AutoCheckUpdates { get; set; } = true;
    public List<RecentProject> RecentProjects { get; set; } = new();
}

public static class AppState
{
    public static VehicleCatalog Catalog = new();
    public static MaterialMappingData Materials = new();
    public static AppConfig Config = new();
    public static Project Project;
    public static string ProjectDir = "";
    public static string ProjectFile = "";
    public static readonly string AppTitle = "Beam PaintMotion";
}

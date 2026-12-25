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
    public string PreviewPath { get; set; } = "";
    /// <summary>对称选择标记：""=不参与对称；"map"=映射模式选中；"clone"=克隆模式选中（已生成独立克隆图层）。</summary>
    public string Symmetry { get; set; } = "";
    [JsonIgnore] public bool Missing { get; set; }
}

public class SymmetrySettings
{
    /// <summary>是否已创建对称线（映射模式仅在此时生效）。</summary>
    public bool Enabled { get; set; } = false;
    /// <summary>"vertical"=垂直对称线（左右镜像，位置为画布 X 比例）；"horizontal"=水平对称线（上下镜像，位置为画布 Y 比例）。</summary>
    public string Axis { get; set; } = "vertical";
    /// <summary>对称线位置，0..1（沿法线方向的画布比例）。</summary>
    public double Position { get; set; } = 0.5;
    /// <summary>"map"=映射模式；"clone"=克隆模式。</summary>
    public string Mode { get; set; } = "map";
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
    public int FormatVersion { get; set; } = 2;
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
    public string UvSourceZip { get; set; } = "";
    public string UvSourceEntry { get; set; } = "";
    public string SkinName { get; set; } = "";
    public string ModId { get; set; } = "";
    public string VehicleSource { get; set; } = "";
    /// <summary>工程总时长（秒）。0 仅用于旧版工程缺失该字段时触发迁移；新建工程由创建面板设为 5.0。</summary>
    public double TimelineDuration { get; set; } = 0.0;
    public List<Layer> Layers { get; set; } = new();
    public ExportSettings Export { get; set; } = new();
    /// <summary>对称线设置（对称工具）。</summary>
    public SymmetrySettings Symmetry { get; set; } = new();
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
    public bool SteamValid { get; set; }
    public string BuildId { get; set; } = "";
    public string SavedAt { get; set; } = "";
    public string LastProject { get; set; } = "";
    public string Language { get; set; } = "zh";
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
    public static readonly string AppTitle = "BeamAnimationPaintStudio";
}

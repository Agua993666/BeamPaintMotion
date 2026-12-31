using System.IO;

namespace Baps;

public static class ProjectService
{
    public const string ProjectFileName = "project.baps";
    public const int CurrentFormatVersion = 3;

    public static void Save(Project project, string projectDir)
    {
        if (project == null) throw new ArgumentNullException(nameof(project));
        if (project.Layers == null) project.Layers = new List<Layer>();
        if (project.Export == null) project.Export = new ExportSettings();
        JsonUtil.Write(Path.Combine(projectDir, ProjectFileName), project);
        // 保存时同步生成一份静态封面（cover.png），主页卡片直接加载这张小图。
        CoverService.Generate(project, projectDir);
    }

    public static Project Load(string projectFile)
    {
        var project = JsonUtil.Read<Project>(projectFile);
        if (project.Layers == null) project.Layers = new List<Layer>();
        if (project.Export == null) project.Export = new ExportSettings();
        Migrate(project);
        foreach (var layer in project.Layers)
        {
            layer.Missing = string.IsNullOrWhiteSpace(layer.SourcePath) || !File.Exists(layer.SourcePath);
        }
        return project;
    }

    /// <summary>
    /// 旧版工程迁移：把“0=自动”的图层长度与自动工程时长换算成固定的显式数值。
    /// </summary>
    public static void Migrate(Project project)
    {
        if (project == null) return;
        if (project.Layers == null) project.Layers = new List<Layer>();

        if (project.FormatVersion < CurrentFormatVersion)
        {
            // 旧规则：TimelineDuration>0 为手动总时长，否则由“可见、有长度”的图层决定（静态 Length=0 视为无限长，不计入）。
            double oldTotal = project.TimelineDuration > 0 ? Math.Min(1800, project.TimelineDuration) : 0;
            if (oldTotal <= 0)
            {
                foreach (var l in project.Layers)
                {
                    if (l == null || !l.Visible) continue;
                    double end;
                    if (l.Length > 0) end = Math.Max(0, l.Start) + l.Length;
                    else if (Timing.IsTimed(l)) end = Math.Max(0, l.Start) + Timing.NaturalDuration(l);
                    else continue;
                    oldTotal = Math.Max(oldTotal, end);
                }
            }
            if (oldTotal <= 0) oldTotal = 1.0;
            project.TimelineDuration = Math.Clamp(oldTotal, 0.05, 1800);
        }

        // 全量修复（含旧工程换算结果）：总时长与每层长度都必须为明确的正数。
        if (project.TimelineDuration <= 0 || double.IsNaN(project.TimelineDuration) || double.IsInfinity(project.TimelineDuration))
        {
            double total = 0;
            foreach (var l in project.Layers)
            {
                if (l == null || !l.Visible) continue;
                if (l.Length > 0) total = Math.Max(total, Math.Max(0, l.Start) + l.Length);
                else if (Timing.IsTimed(l)) total = Math.Max(total, Math.Max(0, l.Start) + Timing.NaturalDuration(l));
            }
            project.TimelineDuration = Math.Clamp(total, 0.05, 1800);
        }
        project.TimelineDuration = Math.Clamp(project.TimelineDuration, 0.05, 1800);

        foreach (var l in project.Layers)
        {
            if (l == null) continue;
            if (l.Length <= 0 || double.IsNaN(l.Length) || double.IsInfinity(l.Length))
            {
                if (Timing.IsTimed(l))
                    l.Length = Math.Max(0.05, Timing.NaturalDuration(l));
                else
                    l.Length = Math.Max(0.05, project.TimelineDuration - Math.Max(0, l.Start));
            }
            l.Length = Math.Clamp(l.Length, 0.05, 1800);
        }

        foreach (var l in project.Layers)
        {
            if (l == null) continue;
            l.EmissiveBrightness = Layer.NormalizeEmissiveBrightness(l.EmissiveBrightness);
            l.SourceAspect = Layer.NormalizeSourceAspect(l.SourceAspect);
            SymmetryUtil.NormalizeLayer(l);
        }

        project.FormatVersion = CurrentFormatVersion;
    }

    public static bool UvExists(Project project, string projectDir)
    {
        if (project == null || string.IsNullOrWhiteSpace(project.UvFile)) return false;
        return File.Exists(Path.Combine(projectDir, project.UvFile));
    }
}

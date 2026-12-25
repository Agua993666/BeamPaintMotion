using System.IO;

namespace Baps;

public static class ProjectService
{
    public const string ProjectFileName = "project.baps";

    public static void Save(Project project, string projectDir)
    {
        if (project == null) throw new ArgumentNullException(nameof(project));
        if (project.Layers == null) project.Layers = new List<Layer>();
        if (project.Export == null) project.Export = new ExportSettings();
        JsonUtil.Write(Path.Combine(projectDir, ProjectFileName), project);
    }

    public static Project Load(string projectFile)
    {
        var project = JsonUtil.Read<Project>(projectFile);
        if (project.Layers == null) project.Layers = new List<Layer>();
        if (project.Export == null) project.Export = new ExportSettings();
        foreach (var layer in project.Layers)
        {
            layer.Missing = string.IsNullOrWhiteSpace(layer.SourcePath) || !File.Exists(layer.SourcePath);
        }
        return project;
    }

    public static bool UvExists(Project project, string projectDir)
    {
        if (project == null || string.IsNullOrWhiteSpace(project.UvFile)) return false;
        return File.Exists(Path.Combine(projectDir, project.UvFile));
    }
}

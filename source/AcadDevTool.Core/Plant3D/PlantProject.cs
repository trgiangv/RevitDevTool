#if AUTOCAD2024_OR_GREATER
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.ProcessPower.PlantInstance;
using Autodesk.ProcessPower.ProjectManager;
using Autodesk.ProcessPower.ProjectManager.Migration;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace AcadDevTool.Core.Plant3D;

/// <summary>
/// The Plant 3D project that the host has open. Call it only in Plant 3D. Other hosts do not have its
/// assemblies, so no Plant type may appear in a public signature or a field here.
/// </summary>
public static class PlantProject
{
    public static PlantProjectResult Open(PlantProjectFile file)
    {
        var projectFile = file.Path;
        if (!IsOpen(projectFile))
        {
            if (PnPProjectMigrationHelper.IsVersionRequireMigration(file.Version))
                return new PlantProjectResult(false, $"The project was made by an older version of Plant 3D. Plant 3D asks in a dialog before it migrates a project, and older versions cannot open it afterwards. The user must open it in Project Manager: {projectFile}");

            var drawings = Drawings(File.Exists).Values.SelectMany(paths => paths).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var open = AcApp.DocumentManager.Cast<Document>().Select(document => document.Name).Where(drawings.Contains).ToList();
            if (open.Count > 0)
                return new PlantProjectResult(false, $"Close the drawings of the current project first: {string.Join(", ", open)}");

            PlantProjectManager.OpenProject(projectFile);

            if (!IsOpen(projectFile))
                return new PlantProjectResult(false, $"The project did not open: {projectFile}");
        }

        return new PlantProjectResult(true, $"Opened the project '{PlantApplication.CurrentProject.Name}'.", projectFile, Drawings(File.Exists), Drawings(path => !File.Exists(path)));
    }

    public static bool IsOpen(string projectFile) =>
        PlantApplication.CurrentProject is { } project
        && string.Equals(Folder(project.ProjectFolderPath), Folder(Path.GetDirectoryName(projectFile)!), StringComparison.OrdinalIgnoreCase);

    /// <summary>The drawing file of the current project, or null when the project does not list the path.</summary>
    internal static PnPProjectDrawing? FindDrawing(string path)
    {
        foreach (Project part in PlantApplication.CurrentProject.ProjectParts)
        {
            foreach (var drawing in part.GetPnPDrawingFiles())
            {
                if (string.Equals(part.GetLocalResolvedFilePath(drawing), path, StringComparison.OrdinalIgnoreCase))
                    return drawing;
            }
        }

        return null;
    }

    private static string Folder(string path) => Path.GetFullPath(path).TrimEnd('\\');

    private static Dictionary<string, List<string>> Drawings(Func<string, bool> include)
    {
        var drawings = new Dictionary<string, List<string>>();
        if (PlantApplication.CurrentProject is not { } project)
            return drawings;

        foreach (Project part in project.ProjectParts)
        {
            var paths = new List<string>();
            foreach (var drawing in part.GetPnPDrawingFiles())
            {
                var path = part.GetLocalResolvedFilePath(drawing);
                if (include(path))
                    paths.Add(path);
            }

            if (paths.Count > 0)
                drawings[project.ProjectPartName(part)] = paths;
        }

        return drawings;
    }
}
#endif

using Autodesk.AutoCAD.ApplicationServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace DevTools.Mcp.Acad.Plant;

/// <summary>
/// The Plant 3D project that the host has open. Plant 3D loads the assemblies behind it, and no
/// reference package covers every supported year, so members are bound at run time.
/// </summary>
internal static class PlantProject
{
    private static Func<object?>? _current;
    private static Action<string>? _open;
    private static Func<string, bool>? _needsMigration;

    public static PlantProjectResult Open(PlantProjectFile file)
    {
        var projectFile = file.Path;
        if (!IsOpen(projectFile))
        {
            if (NeedsMigration(file.Version))
                return new PlantProjectResult(false, $"The project was made by an older version of Plant 3D. Plant 3D asks in a dialog before it migrates a project, and older versions cannot open it afterwards. The user must open it in Project Manager: {projectFile}");

            var drawings = Drawings(File.Exists).Values.SelectMany(paths => paths).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var open = AcApp.DocumentManager.Cast<Document>().Select(document => document.Name).Where(drawings.Contains).ToList();
            if (open.Count > 0)
                return new PlantProjectResult(false, $"Close the drawings of the current project first: {string.Join(", ", open)}");

            _open ??= Bind<Action<string>>("PnPProjectManagerUI", "Autodesk.ProcessPower.ProjectManagerUI.Commands", "OpenProjectFileNoPrompt", typeof(string));
            _open(projectFile);

            if (!IsOpen(projectFile))
                return new PlantProjectResult(false, $"The project did not open: {projectFile}");
        }

        return new PlantProjectResult(true, $"Opened the project '{Current()!.Name}'.", projectFile, Drawings(File.Exists), Drawings(path => !File.Exists(path)));
    }

    public static bool IsOpen(string projectFile) =>
        Current() is { } project
        && string.Equals(Folder((string)project.ProjectFolderPath), Folder(Path.GetDirectoryName(projectFile)!), StringComparison.OrdinalIgnoreCase);

    /// <summary>The drawing file object of the current project, or null when the project does not list the path.</summary>
    public static object? FindDrawing(string path)
    {
        foreach (var part in Current()!.ProjectParts)
        {
            foreach (var drawing in part.GetPnPDrawingFiles())
            {
                if (string.Equals((string)part.GetLocalResolvedFilePath(drawing), path, StringComparison.OrdinalIgnoreCase))
                    return drawing;
            }
        }

        return null;
    }

    /// <summary>The cloud service of the current project, with the interface that its members are read through.</summary>
    public static (Type Type, object Server) DocumentServer()
    {
        object project = Current()!;
        var service = project.GetType().GetProperty("DocumentService") ?? throw new MissingMemberException("PlantProject", "DocumentService");
        return (service.PropertyType, service.GetValue(project)!);
    }

    private static string Folder(string path) => Path.GetFullPath(path).TrimEnd('\\');

    private static Dictionary<string, List<string>> Drawings(Func<string, bool> include)
    {
        var drawings = new Dictionary<string, List<string>>();
        if (Current() is not { } project)
            return drawings;

        foreach (var part in project.ProjectParts)
        {
            var paths = new List<string>();
            foreach (var drawing in part.GetPnPDrawingFiles())
            {
                var path = (string)part.GetLocalResolvedFilePath(drawing);
                if (include(path))
                    paths.Add(path);
            }

            if (paths.Count > 0)
                drawings[(string)project.ProjectPartName(part)] = paths;
        }

        return drawings;
    }

    private static bool NeedsMigration(string version)
    {
        _needsMigration ??= Bind<Func<string, bool>>("PnPProjectManagerMgd", "Autodesk.ProcessPower.ProjectManager.Migration.PnPProjectMigrationHelper", "IsVersionRequireMigration", typeof(string));
        return _needsMigration(version);
    }

    private static dynamic? Current()
    {
        _current ??= Bind<Func<object?>>("PnPProjectManagerMgd", "Autodesk.ProcessPower.PlantInstance.PlantApplication", "get_CurrentProject");
        return _current();
    }

    public static Type Type(string assembly, string type) =>
        AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(loaded => string.Equals(loaded.GetName().Name, assembly, StringComparison.OrdinalIgnoreCase))
            ?.GetType(type)
        ?? throw new InvalidOperationException($"Plant 3D has not loaded {type}.");

    private static T Bind<T>(string assembly, string type, string method, params Type[] parameters) where T : Delegate
    {
        var member = Type(assembly, type).GetMethod(method, parameters) ?? throw new MissingMethodException(type, method);
        return member.CreateDelegate<T>();
    }
}

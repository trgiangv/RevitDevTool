using Autodesk.AutoCAD.ApplicationServices;
using System.Xml;
using System.Xml.Linq;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace DevTools.Mcp.Acad.Plant;

/// <summary>
/// The Plant 3D project that the host has open. Plant 3D loads the assemblies behind it, and no
/// reference package covers every supported year, so members are bound at run time.
/// </summary>
internal static class PlantProject
{
    private const string FileName = "Project.xml";

    private static Func<object?>? _current;
    private static Action<string>? _open;

    public static bool IsProjectFile(string path)
    {
        if (!Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            return XDocument.Load(path).Root?.Element("ProjectParts") is not null;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    public static string? ClosedProjectOf(string drawingPath)
    {
        for (var folder = Path.GetDirectoryName(drawingPath); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            var file = Path.Combine(folder, FileName);
            if (File.Exists(file) && IsProjectFile(file))
                return IsOpen(file) ? null : file;
        }

        return null;
    }

    public static PlantProjectResult Open(string projectFile)
    {
        if (!IsOpen(projectFile))
        {
            var drawings = Drawings().Values.SelectMany(paths => paths).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var open = AcApp.DocumentManager.Cast<Document>().Select(document => document.Name).Where(drawings.Contains).ToList();
            if (open.Count > 0)
                return new PlantProjectResult(false, $"Close the drawings of the current project first: {string.Join(", ", open)}");

            _open ??= Bind<Action<string>>("PnPProjectManagerUI", "Autodesk.ProcessPower.ProjectManagerUI.Commands", "OpenProjectFileNoPrompt", typeof(string));
            _open(projectFile);

            if (!IsOpen(projectFile))
                return new PlantProjectResult(false, $"The project did not open: {projectFile}");
        }

        return new PlantProjectResult(true, $"Opened the project '{Current()!.Name}'.", projectFile, Drawings());
    }

    private static bool IsOpen(string projectFile) =>
        Current() is { } project
        && string.Equals(Folder((string)project.ProjectFolderPath), Folder(Path.GetDirectoryName(projectFile)!), StringComparison.OrdinalIgnoreCase);

    private static string Folder(string path) => Path.GetFullPath(path).TrimEnd('\\');

    private static Dictionary<string, List<string>> Drawings()
    {
        var drawings = new Dictionary<string, List<string>>();
        if (Current() is not { } project)
            return drawings;

        foreach (var part in project.ProjectParts)
        {
            var paths = new List<string>();
            foreach (var drawing in part.GetPnPDrawingFiles())
                paths.Add((string)part.GetLocalResolvedFilePath(drawing));
            drawings[(string)project.ProjectPartName(part)] = paths;
        }

        return drawings;
    }

    private static dynamic? Current()
    {
        _current ??= Bind<Func<object?>>("PnPProjectManagerMgd", "Autodesk.ProcessPower.PlantInstance.PlantApplication", "get_CurrentProject");
        return _current();
    }

    private static T Bind<T>(string assembly, string type, string method, params Type[] parameters) where T : Delegate
    {
        var owner = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(loaded => string.Equals(loaded.GetName().Name, assembly, StringComparison.OrdinalIgnoreCase))
            ?.GetType(type)
            ?? throw new InvalidOperationException($"Plant 3D has not loaded {type}.");
        var member = owner.GetMethod(method, parameters) ?? throw new MissingMethodException(type, method);
        return member.CreateDelegate<T>();
    }
}

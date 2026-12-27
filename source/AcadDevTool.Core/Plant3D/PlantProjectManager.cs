#if AUTOCAD2024_OR_GREATER
using Autodesk.ProcessPower.PlantInstance;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace AcadDevTool.Core.Plant3D;

/// <summary>
/// The steps of Plant 3D Project Manager that open a project and download a drawing. No reference package
/// has its assembly, and the download steps are not public, so these members are bound at run time.
/// Its open command for drawings is not used, because that one can merge and save a drawing that is out of sync.
/// </summary>
public static class PlantProjectManager
{
    private const string AssemblyName = "PnPProjectManagerUI";
    private const string Namespace = "Autodesk.ProcessPower.ProjectManagerUI";
    private const string Commands = $"{Namespace}.Commands";

    /// <summary>
    /// Brings the latest cloud version of the drawing, and its xrefs that are not on this computer.
    /// A drawing that the user checked out keeps its local file.
    /// </summary>
    /// <returns>Why the drawing cannot be viewed, or null.</returns>
    public static string? Download(string drawingPath)
    {
        if (PlantProject.FindDrawing(drawingPath) is not { } drawing)
            return $"The current project does not list '{drawingPath}'.";

        var server = PlantApplication.CurrentProject.DocumentService;
        if (!server.SignedIn)
            return "Plant 3D is not signed in to the cloud service of the project. The user must sign in first.";

        if (server.WasAddedToServer(drawing))
        {
            if (server.CheckedOutByMe(drawing))
                Run("DownloadRelatedXrefs", drawing, false);
            else
                Run("DownloadFileWithXrefs", drawing);
        }

        return File.Exists(drawingPath) ? null : $"Project Manager did not download '{drawingPath}'.";
    }

    internal static void OpenProject(string projectFile) =>
        Invoke(Commands, "OpenProjectFileNoPrompt", null, projectFile);

    private static void Run(string step, params object[] arguments)
    {
        var tab = Invoke(Commands, "GetProjectManager", null) ?? throw new InvalidOperationException("Project Manager of Plant 3D is not loaded.");
        Invoke($"{Namespace}.PrjMgrBaseUsrCtrl", step, tab, arguments);
    }

    private static object? Invoke(string typeName, string name, object? target, params object[] arguments)
    {
        const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var type = AppDomain.CurrentDomain.GetAssemblies()
                       .FirstOrDefault(loaded => string.Equals(loaded.GetName().Name, AssemblyName, StringComparison.OrdinalIgnoreCase))
                       ?.GetType(typeName)
                   ?? throw new InvalidOperationException($"Plant 3D has not loaded {typeName}.");
        var method = type.GetMethod(name, Any) ?? throw new MissingMethodException(typeName, name);

        try
        {
            return method.Invoke(target, arguments);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }
}
#endif

using System.Reflection;
using System.Runtime.ExceptionServices;

namespace DevTools.Mcp.Acad.Plant;

/// <summary>
/// The download step of Plant 3D Project Manager. Its open command is not used, because that one
/// can merge and save a drawing that is out of sync.
/// </summary>
internal static class PlantProjectManager
{
    private const string AssemblyName = "PnPProjectManagerUI";
    private const string Namespace = "Autodesk.ProcessPower.ProjectManagerUI";

    /// <summary>
    /// Brings the latest cloud version of the drawing, and its xrefs that are not on this computer.
    /// A drawing that the user checked out keeps its local file.
    /// </summary>
    /// <returns>Why the drawing cannot be viewed, or null.</returns>
    public static string? Download(string drawingPath)
    {
        if (PlantProject.FindDrawing(drawingPath) is not { } drawing)
            return $"The current project does not list '{drawingPath}'.";

        var (serverType, server) = PlantProject.DocumentServer();
        if (!(bool)Property(serverType, "SignedIn").GetValue(server)!)
            return "Plant 3D is not signed in to the cloud service of the project. The user must sign in first.";

        if (Ask(serverType, server, "WasAddedToServer", drawing))
        {
            if (Ask(serverType, server, "CheckedOutByMe", drawing))
                Run("DownloadRelatedXrefs", drawing, false);
            else
                Run("DownloadFileWithXrefs", drawing);
        }

        return File.Exists(drawingPath) ? null : $"Project Manager did not download '{drawingPath}'.";
    }

    private static PropertyInfo Property(Type type, string name) =>
        type.GetProperty(name) ?? throw new MissingMemberException(type.Name, name);

    private static bool Ask(Type serverType, object server, string question, object drawing) =>
        (bool)Invoke(serverType.GetMethod(question, [drawing.GetType()]), question, server, drawing)!;

    private static void Run(string step, params object[] arguments)
    {
        var tab = PlantProject.Type(AssemblyName, $"{Namespace}.Commands").GetMethod("GetProjectManager", Type.EmptyTypes)?.Invoke(null, null)
                  ?? throw new InvalidOperationException("Project Manager of Plant 3D is not loaded.");
        var method = PlantProject.Type(AssemblyName, $"{Namespace}.PrjMgrBaseUsrCtrl").GetMethod(step, BindingFlags.Instance | BindingFlags.NonPublic);
        Invoke(method, step, tab, arguments);
    }

    private static object? Invoke(MethodInfo? method, string name, object target, params object[] arguments)
    {
        if (method is null)
            throw new MissingMethodException(target.GetType().Name, name);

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

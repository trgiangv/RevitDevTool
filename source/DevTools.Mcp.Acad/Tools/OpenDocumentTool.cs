using AcadDevTool.Core;
using AcadDevTool.Core.Plant3D;
using Autodesk.AutoCAD.ApplicationServices;
using DevTools.Execution.Abstractions;
using DevTools.Hosting;
using DevTools.Mcp.Core.Protocol;
using DevTools.Mcp.Core.Utils;
using DevTools.Mcp.Providers;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace DevTools.Mcp.Acad.Tools;

public sealed class OpenDocumentTool : IBuiltInMcpTool
{
    public const string ToolDescription =
        """
        Open a drawing in the running host and make it the active document.

        filePath is the full path to a .dwg, .dxf, or .dwt.
        To only look at a drawing, set readOnly to true. The message says when the drawing is read-only and names xrefs whose file is missing.

        The returned path opens the same drawing again.
        """;

#if AUTOCAD2024_OR_GREATER
    public const string PlantToolDescription =
        """
        Open a Plant 3D project, or a drawing, in the running host.

        filePath is one of:
        - the full path to a project's Project.xml: makes it the current project and returns the paths of its drawings by project part (PnId, Piping, Iso, Ortho). notOnDisk lists drawings that have no file on this computer. No drawing opens.
        - the full path to a .dwg, .dxf, or .dwt: opens it and makes it the active document.

        A drawing does not bring its project with it. To work with project data, open Project.xml first, then the drawing.
        Close the drawings of the current project before opening another project.
        To only look at a drawing, set readOnly to true. The message says when the drawing is read-only and names xrefs whose file is missing.
        A drawing of a cloud project opens only with readOnly true, and only while its project is the current one. Its latest version is downloaded first, with xrefs that are not on this computer, so a path from notOnDisk works too. To edit it, the user opens it in Project Manager, which checks it out; after that, this tool can make it active.
        A project made by an older version of Plant 3D is refused: the user migrates it in Project Manager.
        """;
#else
    public const string PlantToolDescription =
        ToolDescription +
        """


        This tool opens Plant 3D projects only in Plant 3D 2024 and later. Here the user opens the project, and the drawings of a cloud project, in Project Manager.
        """;
#endif

    private readonly IHostContextExecutor _hostContext;
    private readonly bool _isPlant;

    public OpenDocumentTool(IHostContextExecutor hostContext, IHostAppInfo hostApp)
    {
        _hostContext = hostContext;
        _isPlant = hostApp.Host is HostApp.Plant3D;
        ServerTool = McpServerTool.Create(
            OpenAsync,
            new McpServerToolCreateOptions
            {
                Name = McpSpecKeys.Tool.OpenDocument,
                Title = "Open Document",
                Description = _isPlant ? PlantToolDescription : ToolDescription,
                Destructive = true,
                OpenWorld = true
            });
    }

    public string Name => McpSpecKeys.Tool.OpenDocument;
    public McpServerTool ServerTool { get; }

    private async Task<CallToolResult> OpenAsync(
        [Description("Full path to the file.")] string filePath,
        [Description("Open a drawing for viewing only. Default false opens it for editing. Not used for a Project.xml.")] bool readOnly = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return ToolHelpers.ErrorResult("filePath must not be empty.");

        try
        {
            var owner = _isPlant ? PlantProjectFile.OwnerOf(filePath) : null;
            if (!File.Exists(filePath) && !(readOnly && owner is { IsCloud: true }))
                return ToolHelpers.ErrorResult($"File not found: {filePath}");

#if AUTOCAD2024_OR_GREATER
            if (_isPlant && PlantProjectFile.Read(filePath) is { } projectFile)
            {
                var project = await _hostContext.ExecuteAsync(() => PlantProject.Open(projectFile), cancellationToken).ConfigureAwait(false);
                return project.Success ? ToolHelpers.Result(project) : ToolHelpers.ErrorResult(project);
            }
#endif

            if (Path.GetExtension(filePath).Equals(".xml", StringComparison.OrdinalIgnoreCase))
                return ToolHelpers.ErrorResult($"'{filePath}' is not a drawing or a Plant 3D project file.");

#if AUTOCAD2024_OR_GREATER
            var drawing = readOnly && owner is { IsCloud: true }
                ? await _hostContext.ExecuteWhenIdleAsync(() => ViewCloud(Path.GetFullPath(filePath), owner), cancellationToken).ConfigureAwait(false)
                : await _hostContext.ExecuteAsync(() => Open(filePath, readOnly, owner), cancellationToken).ConfigureAwait(false);
#else
            var drawing = await _hostContext.ExecuteAsync(() => Open(filePath, readOnly, owner), cancellationToken).ConfigureAwait(false);
#endif
            return drawing.Success ? ToolHelpers.Result(drawing) : ToolHelpers.ErrorResult(drawing);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ToolHelpers.ErrorResult(new DocumentOperationResult(false, $"Failed to open '{filePath}': {ex.Message}"));
        }
    }

#if AUTOCAD2024_OR_GREATER
    private static DocumentOperationResult ViewCloud(string filePath, PlantProjectFile project)
    {
        if (Drawings.FindOpen(filePath) is null)
        {
            if (!PlantProject.IsOpen(project.Path))
                return new DocumentOperationResult(false, $"'{filePath}' belongs to a cloud project that is not the current one. Open '{project.Path}' first.");

            if (PlantProjectManager.Download(filePath) is { } problem)
                return new DocumentOperationResult(false, problem);
        }

        return Open(filePath, true, project);
    }
#endif

    private static DocumentOperationResult Open(string filePath, bool readOnly, PlantProjectFile? project)
    {
#if AUTOCAD2024_OR_GREATER
        var canView = readOnly;
        const string HowToView = " To view it, set readOnly to true.";
#else
        const bool canView = false;
        const string HowToView = "";
#endif
        var document = Drawings.FindOpen(filePath) ?? (project is { IsCloud: true } && !canView ? null : AcApp.DocumentManager.Open(filePath, readOnly));
        if (document is null)
            return new DocumentOperationResult(false, $"'{filePath}' belongs to a cloud project. Opened by path, it skips the download, check-out, and sync of Plant 3D.{HowToView} To edit it, the user must open it in Project Manager; after that, this tool can make it active.");

        AcApp.DocumentManager.MdiActiveDocument = document;

        var message = $"Opened '{document.Name}' {(document.IsReadOnly ? "read-only" : "for editing")}.";
        if (Drawings.MissingXrefs(document.Database) is { Count: > 0 } missing)
            message += $" Xrefs with no file: {string.Join(", ", missing)}.";
#if AUTOCAD2024_OR_GREATER
        if (project is not null && !PlantProject.IsOpen(project.Path))
            message += $" Its project is not the current one. To work in that project, close this drawing, then open '{project.Path}' and the drawing again.";
#endif

        return new DocumentOperationResult(true, message, document.Name, document.Name);
    }
}

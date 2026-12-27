using Autodesk.AutoCAD.ApplicationServices;
using DevTools.Execution.Abstractions;
using DevTools.Hosting;
using DevTools.Mcp.Acad.Plant;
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

        The returned path opens the same drawing again.
        """;

    public const string PlantToolDescription =
        """
        Open a Plant 3D project, or a drawing, in the running host.

        filePath is one of:
        - the full path to a project's Project.xml: makes it the current project and returns the paths of its drawings by project part (PnId, Piping, Iso, Ortho). No drawing opens.
        - the full path to a .dwg, .dxf, or .dwt: opens it and makes it the active document.

        A drawing does not bring its project with it. To work with project data, open Project.xml first, then the drawing.
        Close the drawings of the current project before opening another project.
        """;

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
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return ToolHelpers.ErrorResult("filePath must not be empty.");

        if (!File.Exists(filePath))
            return ToolHelpers.ErrorResult($"File not found: {filePath}");

        try
        {
            if (_isPlant && PlantProject.IsProjectFile(filePath))
            {
                var project = await _hostContext.ExecuteAsync(() => PlantProject.Open(filePath), cancellationToken).ConfigureAwait(false);
                return project.Success ? ToolHelpers.Result(project) : ToolHelpers.ErrorResult(project);
            }

            if (Path.GetExtension(filePath).Equals(".xml", StringComparison.OrdinalIgnoreCase))
                return ToolHelpers.ErrorResult($"'{filePath}' is not a drawing or a Plant 3D project file.");

            var drawing = await _hostContext.ExecuteAsync(() => Open(filePath), cancellationToken).ConfigureAwait(false);
            return ToolHelpers.Result(drawing);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ToolHelpers.ErrorResult(new DocumentOperationResult(false, $"Failed to open '{filePath}': {ex.Message}"));
        }
    }

    private DocumentOperationResult Open(string filePath)
    {
        var document = AcApp.DocumentManager.Open(filePath, false);
        AcApp.DocumentManager.MdiActiveDocument = document;

        var message = $"Opened '{document.Name}'.";
        if (_isPlant && PlantProject.ClosedProjectOf(filePath) is { } project)
            message += $" Its project is not the current one. To work in that project, close this drawing, then open '{project}' and the drawing again.";

        return new DocumentOperationResult(true, message, document.Name, document.Name);
    }
}

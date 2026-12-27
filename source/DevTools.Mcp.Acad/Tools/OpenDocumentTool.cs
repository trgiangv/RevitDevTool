using Autodesk.AutoCAD.ApplicationServices;
using DevTools.Execution.Abstractions;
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

    private readonly IHostContextExecutor _hostContext;

    public OpenDocumentTool(IHostContextExecutor hostContext)
    {
        _hostContext = hostContext;
        ServerTool = McpServerTool.Create(
            OpenAsync,
            new McpServerToolCreateOptions
            {
                Name = McpSpecKeys.Tool.OpenDocument,
                Title = "Open Document",
                Description = ToolDescription,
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
            var drawing = await _hostContext.ExecuteAsync(() => Open(filePath), cancellationToken).ConfigureAwait(false);
            return ToolHelpers.Result(drawing);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ToolHelpers.ErrorResult(new DocumentOperationResult(false, $"Failed to open '{filePath}': {ex.Message}"));
        }
    }

    private static DocumentOperationResult Open(string filePath)
    {
        var document = AcApp.DocumentManager.Open(filePath, false);
        AcApp.DocumentManager.MdiActiveDocument = document;

        return new DocumentOperationResult(true, $"Opened '{document.Name}'.", document.Name, document.Name);
    }
}

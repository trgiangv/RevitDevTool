using DevTools.Execution.Abstractions;
using DevTools.Mcp.Core.Protocol;
using DevTools.Mcp.Core.Utils;
using DevTools.Mcp.Providers;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using RevitDevTool.Core;
using System.ComponentModel;

namespace DevTools.Mcp.Revit.Tools;

public sealed class CloseDocumentTool : IBuiltInMcpTool
{
    public const string ToolDescription =
        """
        Close the active document in the running host.

        save=false (default) discards unsaved changes; save=true saves first.

        The returned path opens the document again with open_document.
        """;

    private readonly IHostContextExecutor _hostContext;

    public CloseDocumentTool(IHostContextExecutor hostContext)
    {
        _hostContext = hostContext;
        ServerTool = McpServerTool.Create(
            CloseAsync,
            new McpServerToolCreateOptions
            {
                Name = McpSpecKeys.Tool.CloseDocument,
                Title = "Close Document",
                Description = ToolDescription,
                Destructive = true,
                OpenWorld = true
            });
    }

    public string Name => McpSpecKeys.Tool.CloseDocument;
    public McpServerTool ServerTool { get; }

    private async Task<CallToolResult> CloseAsync(
        [Description("Save changes before closing. Default false discards them.")] bool save = false,
        CancellationToken cancellationToken = default)
    {
        var result = await _hostContext.ExecuteAsync(() => Close(save), cancellationToken).ConfigureAwait(false);
        return result.Success ? ToolHelpers.Result(result) : ToolHelpers.ErrorResult(result);
    }
    private static DocumentOperationResult Close(bool save)
    {
        try
        {
            var uiApp = RevitContext.UiApplication;
            if (!uiApp.HasActiveUiDocument() || RevitContext.ActiveDocument is not { } document)
                return new DocumentOperationResult(false, "No active document to close.");

            var title = document.Title;
            var path = DocumentPath.Of(document);
            if (save && document.IsModified)
                Save(document);
            uiApp.CloseActiveUiDocument(save);
            return document.IsValidObject
                ? new DocumentOperationResult(false, $"'{title}' is still open.", title, path)
                : new DocumentOperationResult(true, $"Closed '{title}'.", title, path);
        }
        catch (Exception ex)
        {
            return new DocumentOperationResult(false, $"Failed to close document: {ex.Message}");
        }
    }

    private static void Save(Document document)
    {
        if (document is { IsModelInCloud: true, IsWorkshared: false })
            document.SaveCloudModel();
        else
            document.Save();
    }
}

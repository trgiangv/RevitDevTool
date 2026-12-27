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
        var closed = new TaskCompletionSource<DocumentOperationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        await _hostContext.ExecuteAsync(() => { AcApp.Idle += CloseWhenIdle; }, cancellationToken).ConfigureAwait(false);
        var result = await closed.Task.ConfigureAwait(false);
        return result.Success ? ToolHelpers.Result(result) : ToolHelpers.ErrorResult(result);

        void CloseWhenIdle(object? sender, EventArgs e)
        {
            AcApp.Idle -= CloseWhenIdle;
            closed.TrySetResult(Close(save));
        }
    }

    private static DocumentOperationResult Close(bool save)
    {
        try
        {
            if (AcApp.DocumentManager.MdiActiveDocument is not { } document)
                return new DocumentOperationResult(false, "No active document to close.");

            var name = document.Name;
            var path = document.IsNamedDrawing ? name : null;
            if (save && path is null)
                return new DocumentOperationResult(false, $"'{name}' has no file yet. Save it to a path first, or close with save=false.", name);
            if (save && document.IsReadOnly)
                return new DocumentOperationResult(false, $"'{name}' is read-only and cannot be saved.", name, name);

            if (save)
                document.CloseAndSave(name);
            else
                document.CloseAndDiscard();

            return AcApp.DocumentManager.Cast<Document>().Any(open => open.Name == name)
                ? new DocumentOperationResult(false, $"'{name}' is still open.", name, path)
                : new DocumentOperationResult(true, $"Closed '{name}'.", name, path);
        }
        catch (Exception ex)
        {
            return new DocumentOperationResult(false, $"Failed to close document: {ex.Message}");
        }
    }
}

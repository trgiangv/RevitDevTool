using DevTools.Mcp.Core.Protocol;
using DevTools.Mcp.Providers;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Text.Json.Serialization;

namespace DevTools.Execution.External.Mcp.BuiltIn;

/// <summary>Closes the active document in the running host process via <see cref="IDocumentBridge"/>.</summary>
public sealed class CloseDocumentTool : IBuiltInMcpTool
{
    private readonly IDocumentBridge _documentBridge;

    public CloseDocumentTool(IDocumentBridge documentBridge)
    {
        _documentBridge = documentBridge;
        ServerTool = McpServerTool.Create(
            CloseAsync,
            new McpServerToolCreateOptions
            {
                Name = McpSpecKeys.Tool.CloseDocument,
                Title = "Close Document",
                Description =
                    "Close the active document in the running host process.\n" +
                    "save=false (default) discards unsaved changes; save=true saves before closing.",
                Destructive = true,
                OpenWorld = true
            });
    }

    public string Name => McpSpecKeys.Tool.CloseDocument;
    public McpServerTool ServerTool { get; }

    [Description("Close the active document in the running host process.")]
    private async Task<CallToolResult> CloseAsync(
        [Description("Save changes before closing. Default false discards them.")] bool save = false,
        CancellationToken cancellationToken = default)
    {
        var result = await _documentBridge.CloseDocumentAsync(save, cancellationToken).ConfigureAwait(false);
        var payload = new CloseDocumentResult(
            result.Success,
            result.Message,
            result.DocumentTitle);

        return result.Success
            ? ToolHelpers.Result(payload)
            : ToolHelpers.ErrorResult(payload);
    }

    [UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
    private sealed record CloseDocumentResult(
        [property: JsonPropertyName(IpcPropertyNames.Success)] bool Success,
        [property: JsonPropertyName(IpcPropertyNames.Message)] string? Message,
        [property: JsonPropertyName("documentTitle")] string? DocumentTitle);
}

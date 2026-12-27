using DevTools.Execution.Abstractions;
using DevTools.Mcp.Core.Protocol;
using DevTools.Mcp.Core.Utils;
using DevTools.Mcp.Providers;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using RevitDevTool.Core;
using System.ComponentModel;

namespace DevTools.Mcp.Revit.Tools;

public sealed class OpenDocumentTool : IBuiltInMcpTool
{
    public const string ToolDescription =
        """
        Open a model in the running host and make it the active document.

        filePath is one of:
        - File: full path to a .rvt or .rfa.
        - Revit Server: RSN://server/model.rvt
        - Autodesk Docs/Forma: cloud://{region}/{projectGuid}/{modelGuid}. find_cloud_model finds it by name. An "Autodesk Docs://" name has no ids and does not open.

        worksets limits a workshared model to the user worksets you name, which opens a large model faster. find_cloud_model lists them for a cloud model, read_file_info for a file. A model that is already open keeps its worksets; close it first.

        The returned path opens the same model again.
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
        [Description("What to open, in one of the forms the tool description lists.")] string filePath,
        [Description("Exact names of the user worksets to open; the others stay closed. [] closes all. Omit to open all.")] string[]? worksets = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return ToolHelpers.ErrorResult("filePath must not be empty.");

        if (!filePath.Contains("://") && !File.Exists(filePath))
            return ToolHelpers.ErrorResult($"File not found: {filePath}");

        var result = await _hostContext.ExecuteAsync(() => Open(filePath, worksets), cancellationToken).ConfigureAwait(false);
        return result.Success ? ToolHelpers.Result(result) : ToolHelpers.ErrorResult(result);
    }

    private static DocumentOperationResult Open(string filePath, string[]? worksets)
    {
        try
        {
            var conflicts = new KeepLocalChanges();
            var path = DocumentPath.Parse(filePath);
            var options = new OpenOptions();
            if (worksets is not null)
                options.SetOpenWorksetsConfiguration(UserWorksets.OpenOnly(path, worksets));

            var document = RevitContext.UiApplication.OpenAndActivateDocument(path, options, false, conflicts).Document;
            var message = conflicts.Scenario is { } scenario
                ? $"Opened '{document.Title}' with its local changes kept. Conflict with the cloud model: {scenario}."
                : $"Opened '{document.Title}'.";
            return new DocumentOperationResult(true, message + UserWorksets.Describe(document), document.Title, DocumentPath.Of(document));
        }
        catch (Exception ex)
        {
            return new DocumentOperationResult(false, $"Failed to open document: {ex.Message}");
        }
    }

    private sealed class KeepLocalChanges : IOpenFromCloudCallback
    {
        public OpenConflictScenario? Scenario { get; private set; }

        public OpenConflictResult OnOpenConflict(OpenConflictScenario scenario)
        {
            Scenario = scenario;
            return OpenConflictResult.KeepLocalChanges;
        }
    }
}

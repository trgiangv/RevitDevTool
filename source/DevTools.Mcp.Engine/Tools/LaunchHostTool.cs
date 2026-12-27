using DevTools.Hosting;
using DevTools.Mcp.Core.Protocol;
using DevTools.Mcp.Core.Utils;
using DevTools.Mcp.Engine.Contracts;
using DevTools.Mcp.Engine.Hosts;
using DevTools.Mcp.Engine.Utils;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;

namespace DevTools.Mcp.Engine.Tools;

[SupportedOSPlatform("windows")]
public sealed class LaunchHostTool(IHostSessions sessions, IHostLaunchService launchService)
{
    public const string ToolDescription =
        """
        Launch a host application and, optionally, open a model in it.
        Returns when the host is connected and the model is open.

        The host is hostApp, or follows from the extension of filePath: .rvt and .rfa are Revit; .dwg, .dxf, and .dwt are AutoCAD.

        To open a model in a host that already runs, or with only some worksets, invoke open_document from code_mode instead.
        """;

    private static readonly TimeSpan SessionTimeout = TimeSpan.FromMinutes(10);
    private static readonly string[] HostAppEnumNames = [.. Enum.GetValues<HostApp>().Select(h => h.ToString())];

    public static McpServerTool Create(IHostSessions sessions, IHostLaunchService launchService)
    {
        var handler = new LaunchHostTool(sessions, launchService);
        return McpServerTool.Create(
            handler.LaunchAsync,
            new McpServerToolCreateOptions
            {
                Name = McpSpecKeys.Tool.LaunchHost,
                Description = ToolDescription,
                Destructive = true,
                OpenWorld = true
            });
    }

    public async Task<CallToolResult> LaunchAsync(
        [Description("Revit, AutoCad, Civil3D, Plant3D, AcadArch, AcadMech, AcadElec, AcadMep, AcadMap3D, Navisworks. Optional when filePath has a known extension.")]
        string? hostApp = null,
        [Description("Release year, such as 2025. Default: the year that fits a Revit file, otherwise the newest installed.")]
        string? versionNumber = null,
        [Description("UI language as a .NET culture name (default 'en-US').")]
        string? languageCode = null,
        [Description("Model to open: any filePath open_document takes. Set hostApp for a Plant 3D Project.xml, and hostApp and versionNumber for a cloud:// path.")]
        string? filePath = null,
        CancellationToken cancellationToken = default)
    {
        var parsedHost = HostAppParser.ParseHostApp(hostApp);
        if (parsedHost is null && !string.IsNullOrWhiteSpace(filePath))
            parsedHost = HostAppExtensions.FromExtension(Path.GetExtension(filePath));

        if (parsedHost is null)
            return ToolHelpers.ErrorResult(
                $"hostApp is required (or provide filePath with a known extension). Supported values: {string.Join(", ", HostAppEnumNames)}");

        IReadOnlyDictionary<string, string>? options = string.IsNullOrWhiteSpace(languageCode)
            ? null
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [HostLaunchRequest.LanguageOptionKey] = languageCode.Trim()
            };

        var file = FileOf(filePath);
        var request = new HostLaunchRequest(parsedHost.Value, versionNumber ?? "", file, options);

        HostProcessStart started;
        try
        {
            started = launchService.Start(request, cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return ToolHelpers.ErrorResult(ex.Message);
        }

        return await ConnectAsync(started, parsedHost.Value, file ?? filePath, cancellationToken).ConfigureAwait(false);
    }

    private async Task<CallToolResult> ConnectAsync(
        HostProcessStart started, HostApp host, string? modelPath, CancellationToken cancellationToken)
    {
        try
        {
            var status = await WaitForSessionAsync(started.Process, cancellationToken).ConfigureAwait(false);
            if (status is not HostStatus.Ready)
                return ToolHelpers.ErrorResult(NotReady(status, host, started.Process.Id));

            var dialogResult = started.DialogResolver is null
                ? null
                : await started.DialogResolver.TryGetResultAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);

            if (!string.IsNullOrWhiteSpace(modelPath) && !started.Arguments.Contains(modelPath)
                && await OpenAsync(started.Process.Id, modelPath, cancellationToken).ConfigureAwait(false) is { } failure)
            {
                return ToolHelpers.ErrorResult(
                    $"{host} launched (PID={started.Process.Id}) and is connected, but the file did not open: {failure}");
            }

            var payload = new LaunchHostResult(
                host,
                started.Process.Id,
                started.Version,
                started.ExePath,
                string.Join(" ", started.Arguments),
                started.LanguageCulture,
                dialogResult);

            return ToolResults.Result(payload);
        }
        finally
        {
            started.DialogResolver?.Dispose();
        }
    }

    private static string? FileOf(string? path) =>
        string.IsNullOrWhiteSpace(path) || path.Contains("://", StringComparison.Ordinal) ? null : Path.GetFullPath(path);

    private static string NotReady(HostStatus status, HostApp host, int processId) => status switch
    {
        HostStatus.Exited => $"{host} launched (PID={processId}) but exited before the session connected.",
        HostStatus.Cancelled => $"{host} launch was cancelled (PID={processId}).",
        _ => $"{host} launched (PID={processId}) but the session did not connect within the timeout."
    };

    private async Task<string?> OpenAsync(int processId, string path, CancellationToken cancellationToken)
    {
        if (sessions.GetByProcessId(processId) is not { } session)
            return "the session closed.";

        var parameters = new CallToolRequestParams
        {
            Name = McpSpecKeys.Tool.OpenDocument,
            Arguments = new Dictionary<string, JsonElement> { ["filePath"] = McpToolJson.ToElement(path) }
        };
        try
        {
            var json = await session.CallToolAsync(parameters, cancellationToken).ConfigureAwait(false);
            var result = McpToolJson.Read<CallToolResult>(JsonElement.Parse(json));
            return result.IsError is true
                ? string.Join(" ", result.Content.OfType<TextContentBlock>().Select(block => block.Text))
                : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ex.Message;
        }
    }

    private async Task<HostStatus> WaitForSessionAsync(Process process, CancellationToken cancellationToken)
    {
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged()
        {
            if (sessions.GetByProcessId(process.Id) is not null)
                connected.TrySetResult();
        }

        sessions.Changed += OnChanged;
        try
        {
            return await HostLaunchWaiter.UntilAsync(
                    process,
                    () => sessions.GetByProcessId(process.Id) is not null,
                    SessionTimeout,
                    cancellationToken,
                    wake: connected.Task)
                .ConfigureAwait(false);
        }
        finally
        {
            sessions.Changed -= OnChanged;
        }
    }
}

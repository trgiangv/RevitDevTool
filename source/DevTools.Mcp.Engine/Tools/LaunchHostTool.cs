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
using System.IO;
using System.Runtime.Versioning;

namespace DevTools.Mcp.Engine.Tools;

[SupportedOSPlatform("windows")]
public sealed class LaunchHostTool(IHostSessions sessions, IHostLaunchService launchService)
{
    private static readonly TimeSpan SessionTimeout = TimeSpan.FromMinutes(10);
    private static readonly string[] HostAppEnumNames =
        Enum.GetValues<HostApp>().Select(h => h.ToString()).ToArray();

    public static McpServerTool Create(IHostSessions sessions, IHostLaunchService launchService)
    {
        var handler = new LaunchHostTool(sessions, launchService);
        return McpServerTool.Create(
            handler.LaunchAsync,
            new McpServerToolCreateOptions
            {
                Name = McpSpecKeys.Tool.LaunchHost,
                Description =
                    "Launch a host application, optionally opening a model file at startup. " +
                    "Returns when the host session is connected. " +
                    "hostApp is required unless filePath is set — then the host is inferred from the extension " +
                    "(.rvt/.rfa → Revit, .dwg/.dxf/.dwt → AutoCAD). " +
                    "languageCode is a .NET culture name such as en-US (default en-US). " +
                    "To open a file in an already-running host, use code_mode to invoke open_document instead.",
                Destructive = true,
                OpenWorld = true
            });
    }

    [Description("Launch a host application and return when the host session is connected.")]
    public async Task<CallToolResult> LaunchAsync(
        [Description("Revit, AutoCad, Civil3D, Plant3D, AcadArch, AcadMech, AcadElec, AcadMep, AcadMap3D, Navisworks. Optional when filePath is set.")]
        string? hostApp = null,
        [Description("Version year (e.g. '2025'). Revit auto-detects from filePath; AutoCAD defaults to latest.")]
        string? versionNumber = null,
        [Description("UI language as a .NET culture name (default 'en-US').")]
        string? languageCode = null,
        [Description("Model file to open at startup. When set without hostApp, host is inferred from the extension.")]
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

        var request = new HostLaunchRequest(
            parsedHost.Value,
            versionNumber ?? "",
            filePath,
            options);

        HostProcessStart started;
        try
        {
            started = launchService.Start(request, cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return ToolHelpers.ErrorResult(ex.Message);
        }

        try
        {
            var status = await WaitForSessionAsync(started.Process, cancellationToken).ConfigureAwait(false);

            var dialogResult = started.DialogResolver is null
                ? null
                : await started.DialogResolver.TryGetResultAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);

            if (status is not HostStatus.Ready)
            {
                var reason = status switch
                {
                    HostStatus.Exited => $"{parsedHost} launched (PID={started.Process.Id}) but exited before the session connected.",
                    HostStatus.Cancelled => $"{parsedHost} launch was cancelled (PID={started.Process.Id}).",
                    _ => $"{parsedHost} launched (PID={started.Process.Id}) but the session did not connect within the timeout."
                };
                return ToolHelpers.ErrorResult(reason);
            }

            var payload = new LaunchHostResult(
                parsedHost.Value,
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

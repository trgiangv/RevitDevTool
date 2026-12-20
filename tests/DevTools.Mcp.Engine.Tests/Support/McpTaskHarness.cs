#pragma warning disable MCPEXP001

using DevTools.FileMetadata.Core;
using DevTools.Hosting;
using DevTools.Ipc;
using DevTools.Mcp.Engine;
using DevTools.Mcp.Engine.Contracts;
using DevTools.Mcp.Engine.Hosting;
using DevTools.Mcp.Engine.Hosts;
using DevTools.Mcp.Engine.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Extensions.Tasks;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Moq;
using System.IO.Pipelines;
using System.Text.Json;

namespace DevTools.Mcp.Engine.Tests.Support;

internal static class TaskTestTools
{
    public const string ThrowsProtocolName = "task_protocol_fault";

    public static McpServerTool ThrowsProtocol() => McpServerTool.Create(
        ThrowProtocolFault,
        new McpServerToolCreateOptions
        {
            Name = ThrowsProtocolName,
            Description = "Test-only tool that throws McpProtocolException for task failure coverage.",
        });

    private static CallToolResult ThrowProtocolFault(CancellationToken cancellationToken) =>
        throw new McpProtocolException("task-protocol-fault", McpErrorCode.InvalidParams);
}

internal sealed class TaskTestHostSessions : IHostSessions
{
    public const int DefaultProcessId = 101;
    public const string DefaultToolName = "task_demo_tool";
    public const string SlowToolName = "task_slow_tool";
    public const string ErrorToolName = "task_error_tool";

    private readonly TaskTestHostSession _session;

    public TaskTestHostSessions()
    {
        _session = new TaskTestHostSession(this, DefaultProcessId);
    }

    public Catalogs Catalog { get; } = new();
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource CancellationObserved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public event Action? Changed { add { } remove { } }

    public void SeedDefaultCatalog()
    {
        Catalog.Replace(new HostCatalog
        {
            ProcessId = DefaultProcessId,
            Info = _session.Info,
            PipeName = _session.PipeName,
            Tools =
            [
                new Tool { Name = DefaultToolName, Description = "demo", InputSchema = JsonSerializer.SerializeToElement(new { type = "object" }) },
                new Tool { Name = SlowToolName, Description = "slow", InputSchema = JsonSerializer.SerializeToElement(new { type = "object" }) },
                new Tool { Name = ErrorToolName, Description = "error", InputSchema = JsonSerializer.SerializeToElement(new { type = "object" }) },
            ],
            Resources = [],
            ResourceTemplates = [],
        });
    }

    public IHostSession? GetByProcessId(int processId) =>
        processId == DefaultProcessId ? _session : null;

    public IReadOnlyList<HostRow> List() => [new HostRow("Revit", DefaultProcessId, "2025", true)];

    public Task RunAsync(CancellationToken ct) => Task.CompletedTask;

    internal Task<CallToolResult> InvokeHostToolAsync(string toolName, CancellationToken ct)
    {
        if (toolName == SlowToolName)
            return SlowAsync(ct);

        if (toolName == ErrorToolName)
        {
            return Task.FromResult(new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = "host tool failed" }],
            });
        }

        return Task.FromResult(new CallToolResult
        {
            Content = [new TextContentBlock { Text = $"called:{toolName}" }],
        });
    }

    private async Task<CallToolResult> SlowAsync(CancellationToken ct)
    {
        Started.TrySetResult();
        try
        {
            await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
            return new CallToolResult
            {
                Content = [new TextContentBlock { Text = "should-not-complete" }],
            };
        }
        catch (OperationCanceledException)
        {
            CancellationObserved.TrySetResult();
            throw;
        }
    }
}

internal sealed class TaskTestHostSession(TaskTestHostSessions parent, int processId) : IHostSession
{
    public int ProcessId => processId;
    public string PipeName { get; } = $"DevToolsMcp_Revit_2025_{processId}";
    public HostInfo Info { get; } = new() { HostApp = "Revit", ProcessId = processId, VersionNumber = "2025" };
    public bool IsConnected => true;

    public async Task<string> CallToolAsync(CallToolRequestParams parameters, CancellationToken ct = default) =>
        McpToolJson.Write(await parent.InvokeHostToolAsync(parameters.Name, ct).ConfigureAwait(false));

    public Task<ReadResourceResult> ReadResourceAsync(string uri, CancellationToken ct = default) =>
        Task.FromResult(new ReadResourceResult { Contents = [new TextResourceContents { Uri = uri, Text = "ok" }] });

    public Task<ReadResourceResult> ReadResourceAsync(
        string uriTemplate,
        IDictionary<string, JsonElement> arguments,
        CancellationToken ct = default) =>
        Task.FromResult(new ReadResourceResult
        {
            Contents = [new TextResourceContents { Uri = uriTemplate, Text = "template" }],
        });

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

internal sealed class McpTaskHarness : IAsyncDisposable
{
    private readonly CancellationTokenSource _serverCts;
    private readonly Pipe _clientToServer;
    private readonly Pipe _serverToClient;
    private readonly Task _serverTask;
    private readonly McpServer _server;
    private readonly ServiceProvider _serviceProvider;

    private McpTaskHarness(
        ServiceProvider serviceProvider,
        McpClient client,
        McpServer server,
        Task serverTask,
        CancellationTokenSource serverCts,
        Pipe clientToServer,
        Pipe serverToClient,
        TaskTestHostSessions sessions)
    {
        _serviceProvider = serviceProvider;
        Client = client;
        _server = server;
        _serverTask = serverTask;
        _serverCts = serverCts;
        _clientToServer = clientToServer;
        _serverToClient = serverToClient;
        Sessions = sessions;
        TaskStore = serviceProvider.GetRequiredService<IMcpTaskStore>();
    }

    public McpClient Client { get; }
    public IMcpTaskStore TaskStore { get; }
    public TaskTestHostSessions Sessions { get; }

    public static async Task<McpTaskHarness> StartAsync(
        CancellationToken cancellationToken,
        McpClientOptions? clientOptions = null,
        bool includeProtocolFaultTool = false)
    {
        var sessions = new TaskTestHostSessions();
        sessions.SeedDefaultCatalog();

        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        RegisterTasks(services, includeProtocolFaultTool);
        services.AddSingleton<IHostSessions>(sessions);
        services.AddSingleton(ListHostsTool.Create(sessions));
        services.AddSingleton(LaunchHostTool.Create(sessions, Mock.Of<IHostLaunchService>()));
        services.AddSingleton(ReadFileInfoTool.Create(Mock.Of<IFileReaderCatalog>()));
        services.AddSingleton(CodeModeTool.Create(sessions));
        if (includeProtocolFaultTool)
            services.AddSingleton(TaskTestTools.ThrowsProtocol());
        services.AddSingleton<McpEngine>();

        var serviceProvider = services.BuildServiceProvider();
        var options = serviceProvider.GetRequiredService<McpEngine>().Options();
        var clientToServer = new Pipe();
        var serverToClient = new Pipe();
        var transport = new StreamServerTransport(
            clientToServer.Reader.AsStream(),
            serverToClient.Writer.AsStream(),
            "task-test",
            NullLoggerFactory.Instance);

        var serverCts = new CancellationTokenSource();
        var server = McpServer.Create(transport, options, NullLoggerFactory.Instance, serviceProvider);
        var serverTask = server.RunAsync(serverCts.Token);

        var client = await McpClient.CreateAsync(
            new StreamClientTransport(
                clientToServer.Writer.AsStream(),
                serverToClient.Reader.AsStream(),
                NullLoggerFactory.Instance),
            clientOptions,
            NullLoggerFactory.Instance,
            cancellationToken);

        return new McpTaskHarness(
            serviceProvider,
            client,
            server,
            serverTask,
            serverCts,
            clientToServer,
            serverToClient,
            sessions);
    }

    public static string Text(CallToolResult result) =>
        string.Join('\n', result.Content.OfType<TextContentBlock>().Select(block => block.Text));

    public static async Task<CallToolResult> PollCallToolResultAsync(McpClient client, string taskId, CancellationToken ct)
    {
        long pollIntervalMs = 1000;
        while (true)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(pollIntervalMs), ct).ConfigureAwait(false);
            var state = await client.GetTaskAsync(taskId, ct).ConfigureAwait(false);
            if (state.PollIntervalMs is { } updated)
                pollIntervalMs = updated;

            switch (state)
            {
                case CompletedTaskResult completed:
                    return completed.Result.Deserialize<CallToolResult>()
                        ?? throw new InvalidOperationException("Task completed without a CallToolResult.");
                case FailedTaskResult failed:
                    throw new InvalidOperationException($"Task failed: {failed.Error}");
                case CancelledTaskResult:
                    throw new InvalidOperationException("Task was cancelled.");
                case WorkingTaskResult:
                case InputRequiredTaskResult:
                    continue;
                default:
                    throw new InvalidOperationException($"Unexpected task state: {state.GetType().Name}");
            }
        }
    }

    public static async Task<GetTaskResult> PollTaskStateAsync(McpClient client, string taskId, CancellationToken ct)
    {
        long pollIntervalMs = 1000;
        while (true)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(pollIntervalMs), ct).ConfigureAwait(false);
            var state = await client.GetTaskAsync(taskId, ct).ConfigureAwait(false);
            if (state.PollIntervalMs is { } updated)
                pollIntervalMs = updated;

            if (state is WorkingTaskResult or InputRequiredTaskResult)
                continue;

            return state;
        }
    }

    private static void RegisterTasks(ServiceCollection services, bool includeProtocolFaultTool)
    {
        var taskStore = new InMemoryMcpTaskStore
        {
            DefaultTimeToLive = TimeSpan.FromMinutes(30),
            DefaultPollIntervalMs = 1000,
        };
        services.AddSingleton<IMcpTaskStore>(taskStore);
        services.AddMcpServer().WithTasks(taskStore, options =>
        {
            options.ExecutionModeSelector = request =>
            {
                if (includeProtocolFaultTool && request.Params?.Name == TaskTestTools.ThrowsProtocolName)
                    return McpTaskExecutionMode.Optional;
                return TaskSelection.Select(request);
            };
        });
    }

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync().ConfigureAwait(false);
        await _serverCts.CancelAsync().ConfigureAwait(false);
        _clientToServer.Writer.Complete();
        _serverToClient.Writer.Complete();
        try { await _serverTask.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        await _server.DisposeAsync().ConfigureAwait(false);
        await _serviceProvider.DisposeAsync().ConfigureAwait(false);
        _serverCts.Dispose();
    }
}

using DevTools.Ipc;
using DevTools.Mcp.Core.Utils;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using ZLogger;

namespace DevTools.Mcp.Engine.Hosts;

public sealed class HostSession : IHostSession
{
    internal static readonly TimeSpan PipeConnectTimeout = TimeSpan.FromSeconds(5);

    private readonly ILogger _logger;
    private readonly List<IAsyncDisposable> _notificationRegs = [];
    private readonly CatalogListener _listener;
    private int _disposed;

    internal SemaphoreSlim CatalogRefreshGate { get; } = new(1, 1);

    public event Action? CatalogChanged;

    public HostInfo Info { get; }
    public string PipeName { get; }
    public int ProcessId => Info.ProcessId;
    public bool IsConnected => !Client.Completion.IsCompleted;
    public McpClient Client { get; }

    private HostSession(string pipeName, HostInfo info, McpClient client, ILogger logger)
    {
        PipeName = pipeName;
        Info = info;
        Client = client;
        _logger = logger;
        _listener = new CatalogListener(client, pipeName, logger);
    }

    public static async Task<HostSession> ConnectAsync(
        string pipeName,
        ILoggerFactory loggerFactory,
        ILogger logger,
        CancellationToken ct)
    {
        if (!HostPipeName.TryParse(pipeName, out var host, out var version, out var pid))
            throw new InvalidOperationException($"Invalid MCP pipe name: {pipeName}");

        var pipe = await OpenPipeAsync(pipeName, ct).ConfigureAwait(false);
        var client = await McpClient.CreateAsync(
            new StreamClientTransport(pipe, pipe, loggerFactory),
            loggerFactory: loggerFactory,
            cancellationToken: ct).ConfigureAwait(false);

        var session = new HostSession(pipeName, new HostInfo { HostApp = host, VersionNumber = version, ProcessId = pid }, client, logger);
        try
        {
            session.RegisterCatalogNotifications();
            await session._listener.StartAsync(ct).ConfigureAwait(false);
            logger.ZLogDebug($"MCP session ready for {pipeName}");
            return session;
        }
        catch
        {
            await session.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task<NamedPipeClientStream> OpenPipeAsync(string pipeName, CancellationToken ct)
    {
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connectCts.CancelAfter(PipeConnectTimeout);
        try
        {
            await pipe.ConnectAsync(connectCts.Token).ConfigureAwait(false);
            return pipe;
        }
        catch
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task<HostCatalog> ListCatalogAsync(CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        var tools = await Client.ListToolsAsync(cancellationToken: ct).ConfigureAwait(false);
        var resources = await Client.ListResourcesAsync(cancellationToken: ct).ConfigureAwait(false);
        var templates = await Client.ListResourceTemplatesAsync(cancellationToken: ct).ConfigureAwait(false);
        _logger.ZLogInformation($"Host catalog refreshed for {PipeName}: {tools.Count} tools, {resources.Count} resources, {templates.Count} templates in {stopwatch.ElapsedMilliseconds} ms");
        return new HostCatalog
        {
            ProcessId = ProcessId,
            Info = Info,
            PipeName = PipeName,
            Tools = tools.Select(tool => tool.ProtocolTool).ToArray(),
            Resources = resources.Select(resource => resource.ProtocolResource).ToArray(),
            ResourceTemplates = templates.Select(template => template.ProtocolResourceTemplate).ToArray()
        };
    }

    public async Task LogEndAsync()
    {
        try
        {
            var details = await Client.Completion.ConfigureAwait(false);
            if (details.Exception is { } error)
                _logger.ZLogWarning(error, $"MCP session ended for {PipeName}");
            else
                _logger.ZLogDebug($"MCP session closed for {PipeName}");
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"MCP session ended for {PipeName}");
        }
    }

    private void RegisterCatalogNotifications()
    {
        foreach (var method in (string[])[NotificationMethods.ToolListChangedNotification, NotificationMethods.ResourceListChangedNotification])
        {
            _notificationRegs.Add(Client.RegisterNotificationHandler(method, (_, _) =>
            {
                CatalogChanged?.Invoke();
                return default;
            }));
        }
    }

    public async Task<string> CallToolAsync(CallToolRequestParams parameters, CancellationToken ct = default)
    {
        var request = new JsonRpcRequest
        {
            Method = RequestMethods.ToolsCall,
            Params = JsonSerializer.SerializeToNode(parameters, ToolHelpers.ProtocolOptions.GetTypeInfo(typeof(CallToolRequestParams))),
        };
        var response = await Client.SendRequestAsync(request, ct).ConfigureAwait(false);
        return response.Result?.ToJsonString(ToolHelpers.ProtocolOptions)
            ?? throw new JsonException("The host sent a tools/call response without a result.");
    }

    public Task<ReadResourceResult> ReadResourceAsync(string uri, CancellationToken ct = default) =>
        Client.ReadResourceAsync(uri, cancellationToken: ct).AsTask();

    public Task<ReadResourceResult> ReadResourceAsync(
        string uriTemplate,
        IDictionary<string, JsonElement> arguments,
        CancellationToken ct = default)
    {
        IReadOnlyDictionary<string, object?> boxed =
            arguments.ToDictionary(kv => kv.Key, kv => (object?)kv.Value);
        return Client.ReadResourceAsync(uriTemplate, boxed, cancellationToken: ct).AsTask();
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        await _listener.DisposeAsync().ConfigureAwait(false);
        foreach (var registration in _notificationRegs)
        {
            try
            {
                await registration.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"Failed to remove MCP notification handler for {PipeName}");
            }
        }

        _notificationRegs.Clear();
        await Client.DisposeAsync().ConfigureAwait(false);
    }
}

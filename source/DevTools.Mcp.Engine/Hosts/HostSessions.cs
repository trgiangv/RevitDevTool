using DevTools.Ipc;
using DevTools.Mcp.Engine.Contracts;
using DevTools.Mcp.Engine.Utils;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using ZLogger;

namespace DevTools.Mcp.Engine.Hosts;

public sealed class HostSessions(
    IMcpPipeScanner pipeScanner,
    ILogger<HostSessions> logger,
    ILoggerFactory loggerFactory,
    TimeSpan? scanInterval = null) : IHostSessions, IAsyncDisposable
{
    private readonly TimeSpan _scanInterval = scanInterval ?? TimeSpan.FromSeconds(2);
    private readonly ConcurrentDictionary<string, HostSession> _sessions = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _scanned = new(StringComparer.OrdinalIgnoreCase);

    public Catalogs Catalog { get; } = new();
    public event Action? Changed;

    public IHostSession? GetByProcessId(int processId) =>
        _sessions.Values.FirstOrDefault(session => session.ProcessId == processId);

    public IReadOnlyList<HostRow> List()
    {
        var rows = new List<HostRow>();
        foreach (var pipe in pipeScanner.Scan())
        {
            if (!HostPipeName.TryParse(pipe, out var host, out var version, out var pid))
                continue;
            var connected = _sessions.TryGetValue(pipe, out var session) && session.IsConnected;
            rows.Add(new HostRow(HostAppParser.ParseHostApp(host)?.ToString() ?? host, pid, version, connected));
        }

        rows.Sort((left, right) => left.ProcessId.CompareTo(right.ProcessId));
        return rows;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await TryScanAsync(ct).ConfigureAwait(false);
                await Task.Delay(_scanInterval, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        finally
        {
            await CloseAllAsync().ConfigureAwait(false);
        }
    }

    private async Task TryScanAsync(CancellationToken ct)
    {
        try
        {
            await ScanAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.ZLogError(ex, $"MCP pipe scan error");
        }
    }

    private async Task ScanAsync(CancellationToken ct)
    {
        var pipes = pipeScanner.Scan().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var closed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (pipe, session) in _sessions.ToArray())
        {
            if (pipes.Contains(pipe) && session.IsConnected)
                continue;
            closed.Add(pipe);
            if (!session.IsConnected)
                await session.LogEndAsync().ConfigureAwait(false);
            await CloseAsync(session).ConfigureAwait(false);
        }

        await Task.WhenAll(pipes.Where(pipe => !_sessions.ContainsKey(pipe) && !closed.Contains(pipe)).Select(pipe => TryConnectAsync(pipe, ct))).ConfigureAwait(false);

        if (_scanned.SetEquals(pipes)) return;
        _scanned = pipes;
        Changed?.Invoke();
    }

    private async Task TryConnectAsync(string pipeName, CancellationToken ct)
    {
        try
        {
            logger.ZLogInformation($"Connecting MCP client to {pipeName}...");
            var session = await HostSession.ConnectAsync(pipeName, loggerFactory, logger, ct).ConfigureAwait(false);
            session.CatalogChanged += () => _ = RefreshCatalogAsync(session, CancellationToken.None);
            _sessions[pipeName] = session;
            await RefreshCatalogAsync(session, ct).ConfigureAwait(false);
            logger.ZLogInformation($"Connected MCP to {pipeName} (PID={session.ProcessId}, Host={session.Info.HostApp})");
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.ZLogWarning(ex, $"Failed to connect MCP to {pipeName}");
        }
    }

    private async Task RefreshCatalogAsync(HostSession session, CancellationToken ct)
    {
        try
        {
            await session.CatalogRefreshGate.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return;
        }

        try
        {
            if (IsCurrent(session) && await session.ListCatalogAsync(ct).ConfigureAwait(false) is { } catalog && IsCurrent(session))
            {
                Catalog.Replace(catalog);
                Changed?.Invoke();
            }
        }
        catch (Exception ex)
        {
            logger.ZLogWarning(ex, $"Failed to refresh host catalog for {session.PipeName}");
        }
        finally
        {
            session.CatalogRefreshGate.Release();
        }
    }

    private bool IsCurrent(HostSession session) =>
        session.IsConnected &&
        _sessions.TryGetValue(session.PipeName, out var current) &&
        ReferenceEquals(current, session);

    private async Task CloseAsync(HostSession session)
    {
        if (!_sessions.TryRemove(new KeyValuePair<string, HostSession>(session.PipeName, session)))
            return;

        Catalog.Remove(session.ProcessId);
        await session.DisposeAsync().ConfigureAwait(false);
        logger.ZLogInformation($"Disconnected MCP from {session.PipeName}");
        Changed?.Invoke();
    }

    private async Task CloseAllAsync()
    {
        foreach (var session in _sessions.Values.ToArray())
            await CloseAsync(session).ConfigureAwait(false);
        _scanned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    public ValueTask DisposeAsync() => new(CloseAllAsync());
}

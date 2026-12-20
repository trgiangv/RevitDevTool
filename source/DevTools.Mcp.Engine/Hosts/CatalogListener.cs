using DevTools.Mcp.Core.Protocol;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ZLogger;

namespace DevTools.Mcp.Engine.Hosts;

internal sealed class CatalogListener(McpClient client, string pipeName, ILogger logger) : IAsyncDisposable
{
    private static readonly TimeSpan AckTimeout = TimeSpan.FromSeconds(10);

    private readonly CancellationTokenSource _stop = new();
    private IAsyncDisposable? _ack;
    private Task? _listen;

    public async Task StartAsync(CancellationToken ct)
    {
        if (!UsesPerRequestSubscriptions(client))
            return;

        var acknowledged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ack = client.RegisterNotificationHandler(
            NotificationMethods.SubscriptionsAcknowledgedNotification,
            (_, _) =>
            {
                acknowledged.TrySetResult();
                return default;
            });

        _listen = ListenAsync(_stop.Token);
        using var ackCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        ackCts.CancelAfter(AckTimeout);
        await acknowledged.Task.WaitAsync(ackCts.Token).ConfigureAwait(false);
    }

    private async Task ListenAsync(CancellationToken ct)
    {
        try
        {
            await client.SendRequestAsync<SubscriptionsListenRequestParams, EmptyResult>(
                RequestMethods.SubscriptionsListen,
                new SubscriptionsListenRequestParams
                {
                    Notifications = new SubscriptionsListenNotifications
                    {
                        ToolsListChanged = true,
                        ResourcesListChanged = true,
                    }
                },
                cancellationToken: ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // ignore
        }
        catch (Exception ex)
        {
            logger.ZLogWarning(ex, $"MCP catalog subscription ended for {pipeName}");
        }
    }

    private static bool UsesPerRequestSubscriptions(McpClient client)
    {
        var version = client.NegotiatedProtocolVersion;
        return !string.IsNullOrEmpty(version)
            && string.CompareOrdinal(version, McpSpecKeys.ProtocolVersions.Current) >= 0;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_listen is not null)
            await _listen.ConfigureAwait(false);
        if (_ack is not null)
            await _ack.DisposeAsync().ConfigureAwait(false);
        _stop.Dispose();
    }
}

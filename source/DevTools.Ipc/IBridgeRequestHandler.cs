using System.Text.Json;

namespace DevTools.Ipc;

public interface IBridgeRequestHandler
{
    IReadOnlyCollection<string> SupportedMethods { get; }

    /// <param name="notify">
    /// Sends a notification to the connection that made this request. It does not block, and
    /// what it sends before the handler completes arrives before the response.
    /// </param>
    Task<BridgeMessage> HandleAsync(
        string requestId,
        string method,
        JsonElement? @params,
        Action<string, JsonElement?> notify,
        CancellationToken ct = default);
}

using DevTools.Hosting;
using DevTools.Utilities;
using System.Text.Json;
namespace DevTools.Execution.External.Handlers;

public sealed class InstanceRequestHandler(IHostAppInfo hostInfo) : IBridgeRequestHandler
{
    public IReadOnlyCollection<string> SupportedMethods { get; } =
        [IpcBridgeMethods.HostInfo];

    public Task<BridgeMessage> HandleAsync(
        string requestId,
        string method,
        JsonElement? @params,
        Action<string, JsonElement?> notify,
        CancellationToken ct = default)
    {
        return Task.FromResult(!string.Equals(method, IpcBridgeMethods.HostInfo, StringComparison.OrdinalIgnoreCase)
            ? BridgeMessage.Error(requestId, IpcErrorCodes.MethodNotFound, $"Unknown method: {method}")
            : HandleHostInfo(requestId));
    }

    private BridgeMessage HandleHostInfo(string id)
    {
        var json = JsonSerializer.SerializeToElement(BuildHostInfo());
        return BridgeMessage.Response(id, json);
    }

    private HostInfo BuildHostInfo() => new()
    {
        HostApp = hostInfo.Host.ToString(),
        ProcessId = Environment.ProcessId,
        VersionNumber = hostInfo.VersionNumber,
        ProductVersion = AppVersion.Current,
        Protocols = new Dictionary<string, ProtocolRange>(StringComparer.Ordinal)
        {
            [PytestProtocol.Name] = PytestProtocol.Range,
        },
    };
}

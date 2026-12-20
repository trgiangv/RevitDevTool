using DevTools.Ipc;
using ModelContextProtocol.Protocol;
using System.Text.Json;

namespace DevTools.Mcp.Engine.Hosts;

public interface IHostSession : IAsyncDisposable
{
    bool IsConnected { get; }
    string PipeName { get; }
    HostInfo Info { get; }
    int ProcessId { get; }

    Task<string> CallToolAsync(CallToolRequestParams parameters, CancellationToken ct = default);

    Task<ReadResourceResult> ReadResourceAsync(string uri, CancellationToken ct = default);

    Task<ReadResourceResult> ReadResourceAsync(
        string uriTemplate,
        IDictionary<string, JsonElement> arguments,
        CancellationToken ct = default);
}

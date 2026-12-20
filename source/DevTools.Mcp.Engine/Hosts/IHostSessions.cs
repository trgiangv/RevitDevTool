using DevTools.Mcp.Engine.Contracts;

namespace DevTools.Mcp.Engine.Hosts;

public interface IHostSessions
{
    Catalogs Catalog { get; }
    IHostSession? GetByProcessId(int processId);
    IReadOnlyList<HostRow> List();
    Task RunAsync(CancellationToken ct);
    event Action? Changed;
}

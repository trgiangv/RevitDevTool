namespace DevTools.Mcp.Engine.Hosts;

public interface IMcpPipeScanner
{
    IReadOnlyCollection<string> Scan();
}

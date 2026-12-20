using DevTools.Ipc;
using Microsoft.Extensions.Logging;
using System.IO;
using ZLogger;

namespace DevTools.Mcp.Engine.Hosts;

internal sealed class McpPipeScanner(ILogger<McpPipeScanner> logger) : IMcpPipeScanner
{
    private const string PipeFolder = @"\\.\pipe\";
    private static readonly string Pattern = IpcConstants.McpPipePrefix + "_*";

    public IReadOnlyCollection<string> Scan()
    {
        var pipes = new List<string>();
        try
        {
            foreach (var path in Directory.EnumerateFiles(PipeFolder, Pattern))
            {
                var name = Path.GetFileName(path);
                if (HostPipeName.TryParse(name, out _, out _, out _))
                    pipes.Add(name);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.ZLogWarning(ex, $"MCP pipe scan error");
        }

        return pipes;
    }
}

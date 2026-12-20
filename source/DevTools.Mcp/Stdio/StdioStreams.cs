namespace DevTools.Mcp.Stdio;

internal sealed record StdioStreams(Stream Input, Stream Output);

internal sealed record ShutdownEvent(string Name);

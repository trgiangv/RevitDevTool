namespace DevTools.Mcp.Engine.Code;

public sealed record CodeModeLimits(
    TimeSpan Timeout,
    int MaxStatements,
    long MemoryBytes,
    int RecursionDepth)
{
    public static CodeModeLimits Default { get; } = new(TimeSpan.FromSeconds(10), 5_000_000, 128L * 1024 * 1024, 100);
}

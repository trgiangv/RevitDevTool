using DevTools.Tests.Aot;

namespace DevTools.Mcp.Tests.Support;

internal static class McpPublish
{
    private static readonly AotProject Project = new(Path.Combine("source", "DevTools.Mcp"), "DevTools.Mcp.exe");

    public static Task<AotPublishResult> GetAsync() => AotPublish.GetAsync(RepoRoot.Path, Project);
}

namespace DevTools.Daemon.Tests.Architecture;

internal static class RepoRoot
{
    public static string Path { get; } = Find();

    public static string[] Projects { get; } = ["DevTools.Daemon", "DevTools.Daemon.Core", "DevTools.Mcp.Engine", "DevTools.Mcp"];

    public static string KnownList(string name) => System.IO.Path.Combine(Path, "tests", "DevTools.Daemon.Tests", "Architecture", name);

    private static string Find()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(System.IO.Path.Combine(directory.FullName, "RevitDevTool.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("RevitDevTool.slnx not found above the test output.");
    }
}

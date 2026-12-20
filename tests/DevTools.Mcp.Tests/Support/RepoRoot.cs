using System.IO;

namespace DevTools.Mcp.Tests.Support;

internal static class RepoRoot
{
    public static string Path { get; } = Find();

    private static string Find()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(System.IO.Path.Combine(directory.FullName, "RevitDevTool.slnx")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new InvalidOperationException("RevitDevTool.slnx not found above the test output.");
    }
}

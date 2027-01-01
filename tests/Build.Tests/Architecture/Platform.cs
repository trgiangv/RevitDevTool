namespace Build.Tests.Architecture;

internal static class Platform
{
    private static readonly string[] CheckedByDaemonTests = ["DevTools.Daemon", "DevTools.Daemon.Core", "DevTools.Mcp.Engine", "DevTools.Mcp"];

    public static string Root { get; } = FindRoot();

    public static string[] Projects { get; } = Directory.EnumerateFiles(Path.Combine(Root, "source"), "*.csproj", SearchOption.AllDirectories)
        .Where(path => Path.GetDirectoryName(Path.GetDirectoryName(path)) == Path.Combine(Root, "source"))
        .Select(path => Path.GetFileName(Path.GetDirectoryName(path))!)
        .Except(CheckedByDaemonTests)
        .Order(StringComparer.Ordinal)
        .ToArray();

    public static string KnownList(string name) => Path.Combine(Root, "tests", "Build.Tests", "Architecture", name);

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RevitDevTool.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("RevitDevTool.slnx not found above the test output.");
    }
}

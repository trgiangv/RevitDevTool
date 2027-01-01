using DevTools.Execution.Providers;

namespace DevTools.Execution.Tests;

[TestClass]
public sealed class PinnedDownloadTests
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pinned-download").FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_folder, true);

    private PinnedDownload Tool(string version) => new("tool", version, "https://example.invalid/tool.zip", _folder, ToolPath);

    private string ToolPath => Path.Combine(_folder, "tool.exe");

    [TestMethod]
    public void Marker_matches_its_version()
    {
        File.WriteAllText(ToolPath, "");
        Assert.IsFalse(Tool("1.0").IsInstalled());
        File.WriteAllText(Tool("1.0").MarkerPath, "1.0\n");

        Assert.IsTrue(Tool("1.0").IsInstalled());
        Assert.IsFalse(Tool("2.0").IsInstalled());
    }

    [TestMethod]
    public void Marker_without_file_is_missing()
    {
        File.WriteAllText(Tool("1.0").MarkerPath, "1.0");

        Assert.IsFalse(Tool("1.0").IsInstalled());
    }

    [TestMethod]
    public void Locked_marker_counts_as_missing()
    {
        File.WriteAllText(ToolPath, "");
        using var locked = new FileStream(Tool("1.0").MarkerPath, FileMode.Create, FileAccess.Write, FileShare.None);

        Assert.IsFalse(Tool("1.0").IsInstalled());
    }
}

using DevTools.Execution.Providers;

namespace DevTools.Execution.Tests;

[TestClass]
public sealed class PinnedDownloadTests
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pinned-download").FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_folder, true);

    private PinnedDownload Tool(string version) => new("tool", version, "https://example.invalid/tool.zip", _folder);

    [TestMethod]
    public void Marker_matches_its_version()
    {
        Assert.IsFalse(Tool("1.0").IsMarked());
        File.WriteAllText(Tool("1.0").MarkerPath, "1.0\n");

        Assert.IsTrue(Tool("1.0").IsMarked());
        Assert.IsFalse(Tool("2.0").IsMarked());
    }

    [TestMethod]
    public void Locked_marker_counts_as_missing()
    {
        using var locked = new FileStream(Tool("1.0").MarkerPath, FileMode.Create, FileAccess.Write, FileShare.None);

        Assert.IsFalse(Tool("1.0").IsMarked());
    }
}

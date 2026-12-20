namespace DevTools.Utilities.Tests;

[TestClass]
public sealed class AppUtilsTests
{
    [TestMethod]
    public void Data_path_follows_the_variable()
    {
        var path = AppUtils.GetApplicationDataPath();
        Assert.AreEqual(Environment.GetEnvironmentVariable(AppUtils.DataDirectoryVariable), path);
        Assert.IsTrue(Directory.Exists(path));
    }

    [TestMethod]
    public void GetContentRootPath_combines_version_under_app_data()
    {
        var version = "test-" + Guid.NewGuid().ToString("N");
        var path = AppUtils.GetContentRootPath(version);
        try
        {
            Assert.EndsWith(version, path, StringComparison.Ordinal);
            Assert.StartsWith(AppUtils.GetApplicationDataPath(), path, StringComparison.OrdinalIgnoreCase);
            Assert.IsTrue(Directory.Exists(path));
        }
        finally
        {
            Directory.Delete(path, recursive: true);
        }
    }

    [TestMethod]
    public void GetBundleContentsPath_points_under_Autodesk_bundle()
    {
        var path = AppUtils.GetBundleContentsPath();
        Assert.Contains("Autodesk", path, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("RevitDevTool.bundle", path, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("Contents", path, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public void GetDaemonExePath_prefers_the_installed_app_then_bundle_contents()
    {
        var contents = AppUtils.GetBundleContentsPath();
        var daemon = Path.Combine(AppUtils.GetInstalledAppPath(), "DevTools.Daemon.exe");

        Assert.AreEqual(File.Exists(daemon) ? daemon : Path.Combine(contents, "DevTools.Daemon.exe"), AppUtils.GetDaemonExePath());
    }

    [TestMethod]
    public void GetMcpExePath_sits_beside_the_daemon()
    {
        var daemon = Path.GetDirectoryName(AppUtils.GetDaemonExePath());
        var mcp = AppUtils.GetMcpExePath();

        Assert.EndsWith("DevTools.Mcp.exe", mcp, StringComparison.OrdinalIgnoreCase);
        Assert.AreEqual(daemon, Path.GetDirectoryName(mcp));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("not-a-root")]
    public void IsValidPath_returns_false_for_blank_or_rootless_paths(string? path)
    {
        Assert.IsFalse(AppUtils.IsValidPath(path));
    }

    [TestMethod]
    public void IsValidPath_returns_true_for_existing_drive_root()
    {
        var root = Path.GetPathRoot(Environment.CurrentDirectory)!;
        Assert.IsTrue(AppUtils.IsValidPath(root));
    }
}

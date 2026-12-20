using Velopack;

namespace Build.Tests;

[TestClass]
public sealed class ReleaseAssetsTests
{
    private static readonly ProductVersion DaemonBeta = new(Product.Daemon, "4.0.0-beta.9", true, null);
    private static readonly ProductVersion AddinStable = new(Product.Addin, "4.0.0", false, null);

    [TestMethod]
    public void Daemon_feeds_go_last()
    {
        var (payloads, feeds) = ReleaseAssets.Split(DaemonBeta,
        [
            "releases.prerelease.json.sig", "notes.md", "RevitDevTool-4.0.0-beta.9-prerelease-full.nupkg", "assets.prerelease.json",
            "releases.prerelease.json", "RevitDevTool-Setup.exe", "RevitDevTool-4.0.0-beta.9-prerelease-delta.nupkg",
            "RevitDevTool-4.0.0-beta.8-prerelease-full.nupkg"
        ]);

        CollectionAssert.AreEqual(
            new[] { "RevitDevTool-4.0.0-beta.9-prerelease-delta.nupkg", "RevitDevTool-4.0.0-beta.9-prerelease-full.nupkg", "RevitDevTool-Setup.exe" },
            payloads.ToArray());
        CollectionAssert.AreEqual(
            new[] { "assets.prerelease.json", "releases.prerelease.json", "releases.prerelease.json.sig" },
            feeds.ToArray());
    }

    [TestMethod]
    public void Daemon_layout_accepts_both_exes_and_natives()
    {
        Assert.IsNull(ReleaseAssets.DaemonLayoutProblem(ReleaseAssets.DaemonFiles));
    }

    [TestMethod]
    public void Daemon_layout_rejects_missing_mcp_and_symbols()
    {
        var files = ReleaseAssets.DaemonFiles.Where(file => file != "DevTools.Mcp.exe").Append("DevTools.Daemon.pdb");

        var problem = ReleaseAssets.DaemonLayoutProblem(files);

        StringAssert.Contains(problem, "DevTools.Mcp.exe");
        StringAssert.Contains(problem, "DevTools.Daemon.pdb");
    }

    [TestMethod]
    public void Addin_assets_per_host()
    {
        var (payloads, feeds) = ReleaseAssets.Split(AddinStable,
        [
            "update-manifest.json.sig", "RevitDevTool-4.0.0-2025.zip", "update-manifest.json", "RevitDevTool.bundle.zip", "AcadDevTool.bundle.zip",
            "AcadDevTool-4.0.0-2025.zip", "RevitDevTool-4.0.0-2026.zip", "RevitDevTool-3.9.0-2025.zip", "notes.md"
        ]);

        CollectionAssert.AreEqual(
            new[] { "AcadDevTool-4.0.0-2025.zip", "AcadDevTool.bundle.zip", "RevitDevTool-4.0.0-2025.zip", "RevitDevTool-4.0.0-2026.zip", "RevitDevTool.bundle.zip" },
            payloads.ToArray());
        CollectionAssert.AreEqual(new[] { "update-manifest.json", "update-manifest.json.sig" }, feeds.ToArray());
    }

    [TestMethod]
    [DataRow(true, "releases.prerelease.json")]
    [DataRow(false, "releases.win.json")]
    public void Daemon_feed_follows_channel(bool prerelease, string feed)
    {
        Assert.AreEqual(feed, ReleaseAssets.FeedName(new ProductVersion(Product.Daemon, "4.0.0", prerelease, null)));
    }

    [TestMethod]
    public void Feed_with_one_base_passes()
    {
        Assert.IsNull(ReleaseAssets.DeltaBaseProblem(Feed(("4.0.0-beta.9", "Full"), ("4.0.0-beta.9", "Delta"), ("4.0.0-beta.8", "Full")), "4.0.0-beta.9"));
    }

    [TestMethod]
    public void Refuses_older_delta_in_feed()
    {
        Assert.IsNotNull(ReleaseAssets.DeltaBaseProblem(
            Feed(("4.0.0-beta.9", "Full"), ("4.0.0-beta.9", "Delta"), ("4.0.0-beta.8", "Full"), ("4.0.0-beta.8", "Delta")), "4.0.0-beta.9"));
    }

    [TestMethod]
    public void Refuses_feed_without_full()
    {
        Assert.IsNotNull(ReleaseAssets.DeltaBaseProblem(Feed(("4.0.0-beta.9", "Delta"), ("4.0.0-beta.8", "Full")), "4.0.0-beta.9"));
    }

    [TestMethod]
    [DataRow("daemon", "Daemon 4.0.0")]
    [DataRow("addin", "Add-in 4.0.0")]
    [DataRow("nettest", "NetTest-Adapter 4.0.0")]
    [DataRow("pytest", "PyTest-Adapter 4.0.0")]
    public void Release_title_names_product(string product, string title)
    {
        Assert.AreEqual(title, new ProductVersion(Product.Find(product)!, "4.0.0", false, null).Title);
    }

    private static VelopackAssetFeed Feed(params (string Version, string Type)[] assets) =>
        VelopackAssetFeed.FromJson("{\"Assets\":[" + string.Join(",", assets.Select(asset =>
            $"{{\"PackageId\":\"RevitDevTool\",\"Version\":\"{asset.Version}\",\"Type\":\"{asset.Type}\",\"FileName\":\"RevitDevTool-{asset.Version}-{asset.Type.ToLowerInvariant()}.nupkg\",\"SHA256\":\"00\",\"Size\":1}}")) + "]}");
}

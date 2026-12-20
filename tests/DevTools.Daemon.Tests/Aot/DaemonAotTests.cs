using DevTools.Daemon.Tests.Architecture;
using DevTools.Tests.Aot;

namespace DevTools.Daemon.Tests.Aot;

[DoNotParallelize]
[TestClass]
public sealed class DaemonAotTests
{
    private static readonly AotProject Project = new(Path.Combine("source", "DevTools.Daemon"), "DevTools.Daemon.exe");

    private static readonly string[] Natives = ["libSkiaSharp.dll", "libHarfBuzzSharp.dll", "av_libglesv2.dll"];

    [TestMethod]
    public async Task Publish_warns_only_known()
    {
        var publish = await PublishAsync();

        var known = AotWarnings.ReadKnown(Path.Combine(RepoRoot.Path, "tests", "DevTools.Mcp.Tests", "aot.known.txt"));
        var unknown = AotWarnings.Unknown(publish.Log, known);

        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, unknown.Select(line => $"New AOT warning, fix the code or ask the owner for a line: {line}")));
    }

    [TestMethod]
    public async Task Natives_sit_beside_exe()
    {
        var publish = await PublishAsync();
        var folder = Path.GetDirectoryName(publish.ExePath)!;

        var files = Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.OrdinalIgnoreCase);
        var expected = Natives.Append(Project.ExeName).Order(StringComparer.OrdinalIgnoreCase);

        Assert.AreEqual(string.Join(", ", expected), string.Join(", ", files));
    }

    private static async Task<AotPublishResult> PublishAsync()
    {
        var publish = await AotPublish.GetAsync(RepoRoot.Path, Project);
        if (publish.SkipReason is { } reason)
            Assert.Inconclusive(reason);

        return publish;
    }
}

using DevTools.Daemon.Core.AotProbe;
using DevTools.Tests.Aot;
using DevTools.Utilities;
using System.Diagnostics;

namespace DevTools.Daemon.Core.Tests.Aot;

[DoNotParallelize]
[TestClass]
public sealed class CoreAotTests
{
    private static readonly AotProject Project = new(Path.Combine("tests", "DevTools.Daemon.Core.AotProbe"), "DevTools.Daemon.Core.AotProbe.exe");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Publish_warns_only_known()
    {
        var publish = await PublishAsync();

        var known = AotWarnings.ReadKnown(Path.Combine(RepoRoot.Path, "tests", "DevTools.Mcp.Tests", "aot.known.txt"));
        var unknown = AotWarnings.Unknown(publish.Log, known);

        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, unknown.Select(line => $"New AOT warning, fix the code or ask the owner for a line: {line}")));
    }

    [TestMethod]
    public async Task Core_runs_like_jit()
    {
        var publish = await PublishAsync();
        var aotData = TempFolder();
        var jitData = TempFolder();
        var previous = Environment.GetEnvironmentVariable(AppUtils.DataDirectoryVariable);

        try
        {
            var aot = await RunExeAsync(publish.ExePath!, aotData);
            var jit = await CoreProbe.RunAsync(jitData);

            StringAssert.Contains(aot, "auth=https://");
            StringAssert.Contains(aot, "gateway=wss://");
            StringAssert.Contains(aot, "signIns=1");
            StringAssert.Contains(aot, "stopped=True");
            StringAssert.Contains(aot, "schedule=The Scheduled update check ended with NotConfigured ()");
            Assert.AreEqual(jit, aot);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppUtils.DataDirectoryVariable, previous);
        }
    }

    private static async Task<AotPublishResult> PublishAsync()
    {
        var publish = await AotPublish.GetAsync(RepoRoot.Path, Project);
        if (publish.SkipReason is { } reason)
            Assert.Inconclusive(reason);

        return publish;
    }

    private static string TempFolder() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"DevToolsCoreProbe_{Guid.NewGuid():N}")).FullName;

    private async Task<string> RunExeAsync(string exePath, string dataDirectory)
    {
        var start = new ProcessStartInfo(exePath, $"\"{dataDirectory}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.CancellationToken);
        await process.WaitForExitAsync(TestContext.CancellationToken);

        Assert.AreEqual(0, process.ExitCode, await error);
        return await output;
    }
}

using System.Diagnostics;
using System.IO.Pipes;

namespace DevTools.Hosting.Tests;

[TestClass]
public sealed class HostLaunchProcessTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Launched_host_does_not_keep_a_callers_pipe_open()
    {
        var pidFile = Path.Combine(TestContext.TestRunDirectory!, $"{Guid.NewGuid():N}.pid");
        using var pipe = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
        var startInfo = new ProcessStartInfo(LaunchProbe.ExePath) { UseShellExecute = false };
        startInfo.ArgumentList.Add(LaunchProbe.Middle);
        startInfo.ArgumentList.Add(pidFile);
        using var middle = Process.Start(startInfo)!;
        pipe.DisposeLocalCopyOfClientHandle();
        Assert.IsTrue(middle.WaitForExit(30_000));
        using var child = Process.GetProcessById(
            int.Parse(await File.ReadAllTextAsync(pidFile, TestContext.CancellationToken)));

        try
        {
            var read = Task.Run(() => pipe.ReadByte(), TestContext.CancellationToken);
            var finished = await Task.WhenAny(read, Task.Delay(10_000, TestContext.CancellationToken));

            Assert.AreSame(read, finished, "The launched process holds the caller's pipe open.");
            Assert.AreEqual(-1, await read);
            Assert.IsFalse(child.HasExited);
        }
        finally
        {
            child.Kill();
            child.WaitForExit(5000);
        }
    }

    [TestMethod]
    public async Task Launched_host_is_a_direct_child_with_its_arguments_and_folder()
    {
        var report = Path.Combine(TestContext.TestRunDirectory!, $"{Guid.NewGuid():N} report.txt");
        string[] arguments =
        [
            "plain",
            "with space",
            "say \"hi\"",
            @"C:\trailing slash\",
            @"back\\""quote",
            "tab\there",
            "",
            "<<C3D_Metric>>",
        ];

        var started = LaunchProbe.Launch(LaunchProbe.ExePath, [LaunchProbe.Report, report, .. arguments]);
        using var child = started.Process;
        Assert.IsTrue(child.WaitForExit(30_000));
        var lines = await File.ReadAllLinesAsync(report, TestContext.CancellationToken);

        Assert.AreEqual(0, child.ExitCode);
        Assert.AreEqual(Environment.ProcessId.ToString(), lines[0]);
        Assert.AreEqual(Path.GetDirectoryName(LaunchProbe.ExePath), lines[1], StringComparer.OrdinalIgnoreCase);
        CollectionAssert.AreEqual(arguments, lines[2..]);
    }
}

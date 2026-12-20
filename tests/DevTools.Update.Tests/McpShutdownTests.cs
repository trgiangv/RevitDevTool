using DevTools.Ipc;
using DevTools.Update.Engine;
using DevTools.Update.Releases;

namespace DevTools.Update.Tests;

[TestClass]
public sealed class McpShutdownTests
{
    [TestMethod]
    public void Waits_until_the_process_exits()
    {
        using var fake = new FakeMcpProcess();

        var stopped = new McpShutdown(fake.Running, TimeSpan.FromSeconds(10), fake.EventName).Run();

        Assert.IsTrue(stopped);
        Assert.IsFalse(fake.IsRunning);
    }

    [TestMethod]
    public void Gives_up_after_the_timeout()
    {
        var name = $"DevToolsMcp_Test_{Guid.NewGuid():N}";

        var stopped = new McpShutdown(() => [1], TimeSpan.FromMilliseconds(300), name).Run();

        Assert.IsFalse(stopped);
    }

    [TestMethod]
    public void Returns_at_once_without_processes()
    {
        var name = $"DevToolsMcp_Test_{Guid.NewGuid():N}";

        Assert.IsTrue(new McpShutdown(() => [], TimeSpan.FromSeconds(10), name).Run());
    }

    [TestMethod]
    public void Uses_the_name_from_the_environment()
    {
        var name = $"DevToolsMcp_Test_{Guid.NewGuid():N}";
        using var signal = new EventWaitHandle(false, EventResetMode.ManualReset, name);
        Environment.SetEnvironmentVariable(IpcConstants.McpShutdownEventVariable, name);
        try
        {
            new McpShutdown(() => [], TimeSpan.Zero).Run();
        }
        finally
        {
            Environment.SetEnvironmentVariable(IpcConstants.McpShutdownEventVariable, null);
        }

        Assert.IsTrue(signal.WaitOne(0));
    }

    [TestMethod]
    public void Finds_no_process_in_a_foreign_folder() =>
        Assert.IsEmpty(McpShutdown.InFolder(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));

    [TestMethod]
    public void Apply_on_exit_stops_mcp_before_the_hand_off()
    {
        using var fake = new FakeMcpProcess();
        var daemon = new RecordingDaemon(new McpShutdown(fake.Running, TimeSpan.FromSeconds(10), fake.EventName), () => !fake.IsRunning);

        daemon.ApplyOnExit(showUpdates: false);

        Assert.AreEqual(true, daemon.McpGoneAtHandOff);
        Assert.AreEqual(IpcConstants.DaemonArgs.Background, daemon.RestartArg);
    }

    private sealed class RecordingDaemon(McpShutdown stop, Func<bool> mcpGone)
        : DaemonUpdater(new ReleaseReader(new HttpClient(), new ReleaseSignature(null)), stop)
    {
        public bool? McpGoneAtHandOff { get; private set; }
        public string? RestartArg { get; private set; }

        protected override void HandOffOnExit(string restartArg)
        {
            McpGoneAtHandOff = mcpGone();
            RestartArg = restartArg;
        }
    }

    private sealed class FakeMcpProcess : IDisposable
    {
        private static readonly TimeSpan ExitDelay = TimeSpan.FromMilliseconds(300);

        private readonly EventWaitHandle _event;
        private readonly Task _process;
        private volatile bool _running = true;

        public FakeMcpProcess()
        {
            EventName = $"DevToolsMcp_Test_{Guid.NewGuid():N}";
            _event = new EventWaitHandle(false, EventResetMode.ManualReset, EventName);
            _process = Task.Run(() =>
            {
                _event.WaitOne();
                Thread.Sleep(ExitDelay);
                _running = false;
            });
        }

        public string EventName { get; }

        public bool IsRunning => _running;

        public IReadOnlyList<int> Running() => _running ? [1] : [];

        public void Dispose()
        {
            _event.Set();
            _process.Wait();
            _event.Dispose();
        }
    }
}

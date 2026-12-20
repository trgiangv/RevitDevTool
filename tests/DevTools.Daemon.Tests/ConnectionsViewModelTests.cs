using DevTools.Daemon.Desktop.ViewModels;
using DevTools.Daemon.Tests.Support;
using DevTools.Ipc;
using DevTools.Mcp.Engine.Contracts;
using DevTools.Mcp.Engine.Hosts;
using DevTools.Tests.Daemon;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace DevTools.Daemon.Tests;

[DoNotParallelize]
[TestClass]
public sealed class ConnectionsViewModelTests
{
    [TestMethod]
    public void Rows_show_session_state()
    {
        var sessions = new Mock<IHostSessions>();
        sessions.Setup(s => s.List()).Returns([new HostRow("Revit", 1001, "2025", true), new HostRow("AutoCad", 2002, "2026", false)]);

        HeadlessUi.Run(() =>
        {
            using var hosts = new ConnectionsViewModel(sessions.Object);

            Assert.AreEqual(1, hosts.Count);
            Assert.AreEqual(2, hosts.Rows.Count);
            Assert.Contains(row => row.ProcessId == 1001 && row.Connected, hosts.Rows);
            Assert.Contains(row => row.ProcessId == 2002 && !row.Connected, hosts.Rows);
        });
    }

    [TestMethod]
    public void Scanned_host_without_session_is_idle()
    {
        var scanner = ServiceDoubles.CreatePipeScanner([HostPipeName.FormatMcp("Revit", "2025", 42)]);
        var sessions = new HostSessions(scanner.Object, NullLogger<HostSessions>.Instance, NullLoggerFactory.Instance);

        HeadlessUi.Run(() =>
        {
            using var hosts = new ConnectionsViewModel(sessions);

            Assert.AreEqual(0, hosts.Count);
            Assert.IsFalse(hosts.Rows.Single().Connected);
        });
    }

    [TestMethod]
    public void Refresh_picks_up_new_hosts()
    {
        var rows = new List<HostRow>();
        var sessions = new Mock<IHostSessions>();
        sessions.Setup(s => s.List()).Returns(() => rows.ToArray());

        HeadlessUi.Run(() =>
        {
            using var hosts = new ConnectionsViewModel(sessions.Object);
            Assert.IsEmpty(hosts.Rows);

            rows.Add(new HostRow("Revit", 42, "2025", true));
            hosts.Refresh();

            Assert.AreEqual(1, hosts.Count);
            Assert.AreEqual(42, hosts.Rows.Single().ProcessId);
        });
    }

    [TestMethod]
    public void Dispose_stops_listening()
    {
        var sessions = new Mock<IHostSessions>();
        sessions.Setup(s => s.List()).Returns([]);

        HeadlessUi.Run(() => new ConnectionsViewModel(sessions.Object).Dispose());

        sessions.VerifyRemove(s => s.Changed -= It.IsAny<Action>(), Times.Once);
    }
}

using DevTools.Logging.Options;
using System.Diagnostics;

namespace DevTools.Logging.Tests;

[TestClass]
public sealed class EndedSessionLogTests
{
    private readonly string _folder = Directory.CreateTempSubdirectory("session-logs").FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_folder, true);

    [TestMethod]
    public void Only_ended_session_logs_go()
    {
        var running = Write($"log_Revit_24.3.60.12_{Process.GetCurrentProcess().Id}_20270101T142548_000.log");
        var crash = Write("crash_Revit_24.3.60.12_999999999.log");
        Write("log_Revit_24.3.60.12_999999999_20270101T142548_000.log");
        Write("log_Revit_24.3.60.12_999999999_20270101T142548_000.json");

        new FileLoggingOptions { Enabled = true, LogFolder = _folder }.RemoveEndedSessions();

        CollectionAssert.AreEquivalent(new[] { running, crash }, Directory.GetFiles(_folder));
    }

    [TestMethod]
    public void Auto_clean_off_keeps_logs()
    {
        Write("log_Revit_24.3.60.12_999999999_20270101T142548_000.log");

        new FileLoggingOptions { Enabled = true, AutoClean = false, LogFolder = _folder }.RemoveEndedSessions();

        Assert.HasCount(1, Directory.GetFiles(_folder));
    }

    private string Write(string name)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, name);
        return path;
    }
}

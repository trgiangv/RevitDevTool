using System.Collections.Concurrent;

namespace DevTools.MSTest.Runtime.Tests.Fixtures;

public static class Probe
{
    public static ConcurrentDictionary<string, int> Threads = new();

    public static void Mark(string name) => Threads[name] = Environment.CurrentManagedThreadId;
}

public abstract class ThreadTestsBase
{
    [TestInitialize]
    public void BaseSetup() => Probe.Mark("base initialize");
}

[TestClass]
public sealed class ThreadTests : ThreadTestsBase
{
    public ThreadTests() => Probe.Mark("constructor");

    [AssemblyInitialize]
    public static void AssemblySetup(TestContext context) => Probe.Mark("assembly initialize");

    [ClassInitialize]
    public static void ClassSetup(TestContext context) => Probe.Mark("class initialize");

    [ClassCleanup]
    public static void ClassTeardown() => Probe.Mark("class cleanup");

    [TestCleanup]
    public void Teardown() => Probe.Mark("cleanup");

    [TestMethod]
    [DataRow(1)]
    public void Row(int value) => Probe.Mark("row");

    [TestMethod]
    public async Task Awaits()
    {
        Probe.Mark("before await");
        await Task.Delay(5);
        Probe.Mark("after await");
        await Task.Run(() => { }).ConfigureAwait(true);
        Probe.Mark("after second await");
    }

    [TestMethod]
    [Timeout(5000)]
    public void Limited() => Probe.Mark("timeout");

    [TestMethod]
    public void Fails() => Assert.Fail("expected failure");
}

[TestClass]
public sealed class RetryTests
{
    private static int _attempts;

    [TestMethod]
    [Retry(1)]
    public void Passes_on_second_attempt() => Assert.AreEqual(2, ++_attempts);
}

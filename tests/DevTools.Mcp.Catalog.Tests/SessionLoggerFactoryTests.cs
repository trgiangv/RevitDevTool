using DevTools.Mcp.Transport;
using Microsoft.Extensions.Logging;
using Moq;

namespace DevTools.Mcp.Catalog.Tests;

[TestClass]
public sealed class SessionLoggerFactoryTests
{
    private static readonly Action<ILogger, string, Exception?> HandlerFailed =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(1), "method '{Method}' request handler failed.");

    [TestMethod]
    public void Listen_cancel_is_dropped()
    {
        var count = LoggedCount("subscriptions/listen", new OperationCanceledException(), closing: false);

        Assert.AreEqual(0, count);
    }

    [TestMethod]
    public void Other_cancel_is_logged()
    {
        var count = LoggedCount("tools/call", new OperationCanceledException(), closing: false);

        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void Cancel_while_closing_is_dropped()
    {
        var count = LoggedCount("tools/call", new OperationCanceledException(), closing: true);

        Assert.AreEqual(0, count);
    }

    [TestMethod]
    public void Listen_failure_is_logged()
    {
        var count = LoggedCount("subscriptions/listen", new InvalidOperationException(), closing: false);

        Assert.AreEqual(1, count);
    }

    private static int LoggedCount(string method, Exception exception, bool closing)
    {
        var count = 0;
        var inner = new Mock<ILogger>();
        inner.Setup(logger => logger.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        inner.Setup(logger => logger.Log(
                It.IsAny<LogLevel>(),
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()))
            .Callback(() => count++);
        var factory = new Mock<ILoggerFactory>();
        factory.Setup(f => f.CreateLogger(It.IsAny<string>())).Returns(inner.Object);
        using var session = new CancellationTokenSource();
        if (closing)
            session.Cancel();

        var logger = new SessionLoggerFactory(factory.Object, session.Token).CreateLogger("ModelContextProtocol.Server.McpServer");
        HandlerFailed(logger, method, exception);
        return count;
    }
}

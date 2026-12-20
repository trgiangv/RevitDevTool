using DevTools.FileMetadata.Core;
using DevTools.Mcp.Engine.Hosting;
using DevTools.Mcp.Engine.Hosts;
using DevTools.Tests.Daemon;
using Microsoft.Extensions.DependencyInjection;

namespace DevTools.Daemon.Core.Tests;

[TestClass]
public sealed class AppHostBuilderTests
{
    [TestMethod]
    public async Task Engine_services_resolve()
    {
        await using var services = ServiceDoubles.CreateEngineServices();

        Assert.IsNotNull(services.GetRequiredService<IHostSessions>());
        Assert.IsNotNull(services.GetRequiredService<IFileReaderCatalog>());
        Assert.IsNotNull(services.GetRequiredService<McpEngine>());
    }
}

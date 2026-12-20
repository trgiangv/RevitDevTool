using DevTools.Mcp.Engine;
using Microsoft.Extensions.DependencyInjection;

namespace DevTools.Mcp.Client.Tests;

[TestClass]
public sealed class McpServicesExtensionsTests
{
    [TestMethod]
    public async Task AddMcp_RegistersHostSessionsScannerAndEngine()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMcp();
        await using var provider = services.BuildServiceProvider();

        Assert.IsInstanceOfType<McpPipeScanner>(provider.GetRequiredService<IMcpPipeScanner>());
        Assert.IsInstanceOfType<HostSessions>(provider.GetRequiredService<HostSessions>());
        Assert.IsNotNull(provider.GetRequiredService<IHostSessions>());
    }
}

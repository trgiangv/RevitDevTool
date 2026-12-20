using DevTools.FileMetadata.Core;
using DevTools.Hosting;
using DevTools.Mcp.Engine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace DevTools.Mcp.Server.Tests;

internal static class TestMcpAppServices
{
    public static ServiceProvider Create(ILoggerFactory? loggerFactory = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(loggerFactory ?? NullLoggerFactory.Instance);
        services.AddLogging();
        services.AddSingleton(Mock.Of<IHostLaunchService>());
        services.AddSingleton(Mock.Of<IFileReaderCatalog>());
        McpServicesExtensions.AddMcp(services);
        return services.BuildServiceProvider();
    }
}

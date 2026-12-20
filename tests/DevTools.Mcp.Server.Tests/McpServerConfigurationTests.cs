using DevTools.Mcp.Engine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Moq;

namespace DevTools.Mcp.Server.Tests;

[TestClass]
public sealed class McpServerConfigurationTests
{
    [TestMethod]
    public void AddMcp_ReturnsServicesForChaining()
    {
        var services = new ServiceCollection();

        Assert.AreSame(services, services.AddMcp());
    }

    [TestMethod]
    public async Task Options_apply_registered_filters_before_the_log_filter()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddLogging();
        services.AddSingleton(Mock.Of<DevTools.Hosting.IHostLaunchService>());
        services.AddSingleton(Mock.Of<DevTools.FileMetadata.Core.IFileReaderCatalog>());
        services.AddMcp();
        services.AddSingleton<IConfigureOptions<McpServerOptions>>(new MarkerFilterConfigurer());
        await using var provider = services.BuildServiceProvider();

        var filters = provider.GetRequiredService<McpEngine>().Options().Filters.Request.CallToolFilters;

        Assert.AreEqual(3, filters.Count);
        Assert.AreSame(MarkerFilterConfigurer.Filter, filters[1]);
    }

    [TestMethod]
    public void Options_hold_the_engine_tools_and_prompts()
    {
        var options = CreateOptions();

        CollectionAssert.AreEquivalent(
            new[] { "code_mode", "launch_host", "list_hosts", "read_file_info" },
            options.ToolCollection!.Select(tool => tool.ProtocolTool.Name).ToArray());
        Assert.AreEqual(2, options.PromptCollection!.Count);
    }

    [TestMethod]
    public void ConfigureOptions_DisablesExternalListChanged()
    {
        var options = CreateOptions();

        Assert.IsFalse(options.Capabilities?.Tools?.ListChanged);
        Assert.IsFalse(options.Capabilities?.Prompts?.ListChanged);
        Assert.IsFalse(options.Capabilities?.Resources?.ListChanged);
        Assert.IsNotNull(options.ResourceCollection);
        Assert.IsEmpty(options.ResourceCollection);
        Assert.IsNotEmpty(options.Filters.Request.CallToolFilters);
    }

    [TestMethod]
    public void ConfigureOptions_AdvertisesTasksExtension()
    {
        var options = CreateOptions();

        Assert.IsNotNull(options.Capabilities?.Extensions);
        Assert.Contains("io.modelcontextprotocol/tasks", options.Capabilities.Extensions!.Keys);
        Assert.IsNotNull(options.RequestHandlers);
        Assert.Contains(handler => handler.Method == "tasks/get", options.RequestHandlers);
    }

    internal static McpServerOptions CreateOptions() =>
        TestMcpAppServices.Create().GetRequiredService<McpEngine>().Options();

    internal static RequestContext<CallToolRequestParams> CreateToolRequest(McpServerTool tool)
    {
        var collection = new McpServerPrimitiveCollection<McpServerTool>();
        collection.TryAdd(tool);
        var options = new McpServerOptions { ToolCollection = collection };
        var server = new Mock<McpServer>();
        server.Setup(s => s.ServerOptions).Returns(options);
        return new RequestContext<CallToolRequestParams>(
            server.Object,
            new JsonRpcRequest { Method = "tools/call", Id = new RequestId("1") },
            new CallToolRequestParams { Name = tool.ProtocolTool.Name });
    }

    private sealed class MarkerFilterConfigurer : IConfigureOptions<McpServerOptions>
    {
        public static readonly McpRequestFilter<CallToolRequestParams, CallToolResult> Filter = next => next;

        public void Configure(McpServerOptions options) =>
            options.Filters.Request.CallToolFilters.Add(Filter);
    }
}

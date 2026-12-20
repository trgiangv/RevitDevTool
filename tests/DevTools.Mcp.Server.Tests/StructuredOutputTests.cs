using DevTools.Ipc;
using DevTools.Mcp.Engine.Tools;
using DevTools.Mcp.Server.Tests.Harness;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace DevTools.Mcp.Server.Tests;

[TestClass]
public sealed class StructuredOutputTests
{
    [TestMethod]
    public async Task List_hosts_emits_rows()
    {
        var scanner = new Mock<IMcpPipeScanner>();
        scanner.Setup(s => s.Scan()).Returns([HostPipeName.FormatMcp("Revit", "2026", 4242), "DevToolsMcp_bad"]);
        await using var sessions = new HostSessions(scanner.Object, NullLogger<HostSessions>.Instance, NullLoggerFactory.Instance);

        var tool = ListHostsTool.Create(sessions);
        var result = await McpToolInvoke.Invoke(tool, ListHostsTool.Name, new { });

        Assert.IsNotNull(result.StructuredContent);
        Assert.IsNull(tool.ProtocolTool.OutputSchema);
        var row = result.StructuredContent!.Value.GetProperty("hosts").EnumerateArray().Single();
        Assert.AreEqual("Revit", row.GetProperty("hostApp").GetString());
        Assert.AreEqual(4242, row.GetProperty("processId").GetInt32());
        Assert.AreEqual("2026", row.GetProperty("version").GetString());
        Assert.IsFalse(row.GetProperty("connected").GetBoolean());
    }
}

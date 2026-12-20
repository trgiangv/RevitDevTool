using DevTools.Execution.Abstractions;
using DevTools.Execution.External.Mcp.BuiltIn;
using DevTools.Ipc;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Moq;
using System.Text.Json;

namespace DevTools.Execution.Tests;

[TestClass]
public sealed class CloseDocumentToolTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task CloseDocument_NoArguments_DiscardsChanges()
    {
        var bridge = new Mock<IDocumentBridge>();
        bridge
            .Setup(b => b.CloseDocumentAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocumentOperationResult(true, "Closed", "Project1"));

        var result = await InvokeToolAsync(new CloseDocumentTool(bridge.Object), new { });

        Assert.IsFalse(result.IsError ?? false);
        bridge.Verify(b => b.CloseDocumentAsync(false, It.IsAny<CancellationToken>()), Times.Once);
        using var document = JsonDocument.Parse(Text(result));
        Assert.IsTrue(document.RootElement.GetProperty(IpcPropertyNames.Success).GetBoolean());
        Assert.AreEqual("Closed", document.RootElement.GetProperty(IpcPropertyNames.Message).GetString());
        Assert.AreEqual("Project1", document.RootElement.GetProperty("documentTitle").GetString());
    }

    [TestMethod]
    public async Task CloseDocument_SaveTrue_PassesSave()
    {
        var bridge = new Mock<IDocumentBridge>();
        bridge
            .Setup(b => b.CloseDocumentAsync(true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocumentOperationResult(true, "Closed", null));

        var result = await InvokeToolAsync(new CloseDocumentTool(bridge.Object), new { save = true });

        Assert.IsFalse(result.IsError ?? false);
        bridge.Verify(b => b.CloseDocumentAsync(true, It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task CloseDocument_BridgeFailure_ReturnsErrorPayload()
    {
        var bridge = new Mock<IDocumentBridge>();
        bridge
            .Setup(b => b.CloseDocumentAsync(false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocumentOperationResult(false, "No active document", null));

        var result = await InvokeToolAsync(new CloseDocumentTool(bridge.Object), new { });

        Assert.IsTrue(result.IsError);
        using var document = JsonDocument.Parse(Text(result));
        Assert.IsFalse(document.RootElement.GetProperty(IpcPropertyNames.Success).GetBoolean());
        Assert.AreEqual("No active document", document.RootElement.GetProperty(IpcPropertyNames.Message).GetString());
    }

    [TestMethod]
    public void CloseDocument_Annotations_AreDestructiveNotReadOnly()
    {
        var tool = new CloseDocumentTool(new Mock<IDocumentBridge>().Object);

        Assert.AreEqual("close_document", tool.Name);
        Assert.AreEqual(true, tool.ServerTool.ProtocolTool.Annotations?.DestructiveHint);
        Assert.AreNotEqual(true, tool.ServerTool.ProtocolTool.Annotations?.ReadOnlyHint);
    }

    private async Task<CallToolResult> InvokeToolAsync(CloseDocumentTool tool, object args)
    {
        var argumentMap = JsonSerializer.SerializeToElement(args).EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value);

        return await tool.ServerTool.InvokeAsync(
            new RequestContext<CallToolRequestParams>(
                Mock.Of<McpServer>(),
                new JsonRpcRequest { Method = "tools/call", Id = new RequestId("1") },
                new CallToolRequestParams
                {
                    Name = tool.Name,
                    Arguments = argumentMap,
                }),
            TestContext.CancellationToken);
    }

    private static string Text(CallToolResult result) =>
        result.Content.OfType<TextContentBlock>().Single().Text;
}

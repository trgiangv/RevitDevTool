using DevTools.Mcp.Engine.Hosting;
using ModelContextProtocol.Protocol;
using System.Runtime.ExceptionServices;
using System.Text.Json;

namespace DevTools.Mcp.Engine.Tests;

[TestClass]
public sealed class McpLogPayloadTests
{
    [TestMethod]
    public void Plain_text_is_logged_without_a_parse_attempt()
    {
        var thread = Environment.CurrentManagedThreadId;
        var failures = 0;
        void Count(object? sender, FirstChanceExceptionEventArgs args)
        {
            if (args.Exception is JsonException && Environment.CurrentManagedThreadId == thread)
                failures++;
        }

        AppDomain.CurrentDomain.FirstChanceException += Count;
        string json;
        try
        {
            json = McpLogPayload.SerializeCallToolResult(new CallToolResult { Content = [new TextContentBlock { Text = "plain text, not JSON" }] });
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= Count;
        }

        Assert.AreEqual(0, failures);
        StringAssert.Contains(json, "plain text, not JSON");
    }

    [TestMethod]
    public void Resource_json_text_is_still_redacted()
    {
        var resource = JsonSerializer.Serialize(new ReadResourceResult
        {
            Contents = [BlobResourceContents.FromBytes(new byte[] { 1, 2, 3 }, "revit://shot", "image/png")],
        }, ModelContextProtocol.McpJsonUtilities.DefaultOptions);

        var json = McpLogPayload.SerializeCallToolResult(new CallToolResult { Content = [new TextContentBlock { Text = resource }] });

        StringAssert.Contains(json, "\"length\":3");
    }
}

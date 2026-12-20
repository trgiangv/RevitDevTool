using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using System.Text.Json;

namespace DevTools.Mcp.Tests.Support;

internal static class HostCalls
{
    public const string EchoScript =
        """
        const found = await search("echo");
        const result = await invoke("echo", { message: "hi" }, found[0].processId);
        return result.content[0].text;
        """;

    public const string PureScript =
        """
        const data = [3, 1, 2].map(value => ({ id: value, text: "n" + value })).sort((a, b) => a.id - b.id);
        return { sum: data.reduce((total, item) => total + item.id, 0), names: data.map(item => item.text), json: JSON.stringify(data[0]) };
        """;

    public static async Task WaitForHostAsync(McpClient client, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        while (!await IsConnectedAsync(client, limit.Token).ConfigureAwait(false))
            await Task.Delay(100, limit.Token).ConfigureAwait(false);
    }

    public static async Task<string> RunAsync(McpClient client, string code, CancellationToken cancellationToken)
    {
        var result = await client.CallToolAsync("code_mode", new Dictionary<string, object?> { ["code"] = code }, cancellationToken: cancellationToken).ConfigureAwait(false);
        Assert.IsTrue(result.IsError is not true, Text(result));
        return Text(result);
    }

    public static string Text(CallToolResult result) =>
        string.Join("\n", result.Content.OfType<TextContentBlock>().Select(block => block.Text));

    private static async Task<bool> IsConnectedAsync(McpClient client, CancellationToken cancellationToken)
    {
        var result = await client.CallToolAsync("list_hosts", cancellationToken: cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(Text(result));
        return document.RootElement.GetProperty("hosts").EnumerateArray()
            .Any(item => item.GetProperty("processId").GetInt32() == Environment.ProcessId && item.GetProperty("connected").GetBoolean());
    }
}

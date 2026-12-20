using DevTools.Mcp.Engine.Contracts;
using ModelContextProtocol.Protocol;
using System.Text.Json;

namespace DevTools.Mcp.Engine.Code;

public static class CodeModeResult
{
    public const int MaxBytes = 1024 * 1024;

    public static CallToolResult ToCallToolResult(string? json, CodeModeResultStore? store = null)
    {
        var mapped = json is null ? new CallToolResult() : FromJson(JsonElement.Parse(json));
        var text = ModelText(mapped);
        if (text.Length > CodeModeResultStore.ViewChars)
            return Save(mapped, text, store ?? CodeModeResultStore.Shared);

        if (CountBytes(mapped) > MaxBytes)
        {
            return new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = "Program result exceeds 1 MiB." }],
            };
        }

        return mapped;
    }

    private static CallToolResult FromJson(JsonElement element) =>
        element.ValueKind == JsonValueKind.String
            ? new CallToolResult { Content = [new TextContentBlock { Text = element.GetString()! }] }
            : FromStructured(element) ?? FromRaw(element);

    private static CallToolResult? FromStructured(JsonElement element)
    {
        if (Has(element, "content", JsonValueKind.Array))
            return McpToolJson.Read<CallToolResult>(element);
        if (Has(element, "contents", JsonValueKind.Array))
            return FromResource(McpToolJson.Read<ReadResourceResult>(element));

        return TryBlocks(element, out var blocks) ? new CallToolResult { Content = blocks } : null;
    }

    private static bool Has(JsonElement element, string name, JsonValueKind kind) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == kind;

    private static bool TryBlocks(JsonElement element, out List<ContentBlock> blocks)
    {
        if (element.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
        {
            blocks = [];
            return false;
        }

        var items = element.ValueKind == JsonValueKind.Array ? element.EnumerateArray().ToArray() : [element];
        blocks = [];
        if (items.Length == 0 || !items.All(IsBlock))
            return false;

        blocks = items.Select(item => McpToolJson.Read<ContentBlock>(item)).ToList();
        return true;
    }

    private static bool IsBlock(JsonElement item) =>
        item.ValueKind == JsonValueKind.Object
        && item.TryGetProperty("type", out var type)
        && type.ValueKind == JsonValueKind.String
        && type.GetString() is "text" or "image" or "audio" or "resource" or "resource_link";

    private static CallToolResult FromResource(ReadResourceResult read)
    {
        var content = new List<ContentBlock>();
        foreach (var item in read.Contents)
            content.Add(new EmbeddedResourceBlock { Resource = item });

        return new CallToolResult { Content = content };
    }

    private static CallToolResult FromRaw(JsonElement element) => new()
    {
        Content = [new TextContentBlock { Text = element.GetRawText() }],
    };

    private static int CountBytes(CallToolResult result)
    {
        var total = 0;
        foreach (var block in result.Content)
            total += BlockBytes(block);

        if (result.StructuredContent is { } structured)
            total += Utf8(structured.GetRawText());

        return total;
    }

    private static int BlockBytes(ContentBlock block) => block switch
    {
        TextContentBlock text => Utf8(text.Text),
        ImageContentBlock image => image.Data.Length + Utf8(image.MimeType),
        AudioContentBlock audio => audio.Data.Length + Utf8(audio.MimeType),
        EmbeddedResourceBlock embedded => ResourceBytes(embedded.Resource),
        ResourceLinkBlock link => Utf8(link.Uri) + Utf8(link.Name) + Utf8(link.Description),
        _ => Utf8(McpToolJson.WriteRuntime(block)),
    };

    private static int ResourceBytes(ResourceContents? resource) => resource switch
    {
        null => 0,
        TextResourceContents text => Utf8(text.Text) + Utf8(text.Uri) + Utf8(text.MimeType),
        BlobResourceContents blob => blob.Blob.Length + Utf8(blob.Uri) + Utf8(blob.MimeType),
        _ => Utf8(McpToolJson.WriteRuntime(resource)),
    };

    private static int Utf8(string? value) =>
        value is null ? 0 : System.Text.Encoding.UTF8.GetByteCount(value);

    private static CallToolResult Save(CallToolResult mapped, string text, CodeModeResultStore store)
    {
        string path;
        try
        {
            path = store.Save(text);
        }
        catch (InvalidOperationException ex)
        {
            return new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = ex.Message }],
            };
        }

        var content = new List<ContentBlock> { new TextContentBlock { Text = PreviewResult(text, path) } };
        foreach (var block in mapped.Content)
        {
            if (block is not TextContentBlock)
                content.Add(block);
        }

        return new CallToolResult { IsError = mapped.IsError, Content = content };
    }

    private static string PreviewResult(string text, string path)
    {
        const int headChars = CodeModeResultStore.ViewChars / 2;
        const int tailChars = CodeModeResultStore.ViewChars - headChars;
        var removed = text.Length - headChars - tailChars;
        var head = text[..headChars];
        var tail = text[^tailChars..];
        return $"{head}\n…{removed} characters truncated…\n{tail}\n\n[Full output: {path}]";
    }

    private static string ModelText(CallToolResult mapped)
    {
        var parts = new List<string>();
        if (mapped.Content is not null)
        {
            foreach (var block in mapped.Content.OfType<TextContentBlock>())
            {
                if (!string.IsNullOrEmpty(block.Text))
                    parts.Add(block.Text);
            }
        }

        if (mapped.StructuredContent is { } structured)
            parts.Add(structured.GetRawText());

        return string.Join("\n", parts);
    }
}

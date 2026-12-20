using ModelContextProtocol.Protocol;
using System.Text.Json;

namespace DevTools.Mcp.Engine.Contracts;

/// <summary>
/// Compact JSON <see cref="CallToolResult"/> envelopes for tools that emit structured output.
/// </summary>
/// <remarks>
/// SDK 2.0 workaround (2026-08): do not set <c>UseStructuredContent</c> on affected tools yet.
/// With <c>UseStructuredContent = true</c>, the SDK advertises <c>outputSchema</c> on <c>tools/list</c>.
/// Auto-schemas from <see cref="JsonElement"/> / open <c>object</c> members serialize as
/// <c>outputSchema: true</c> or otherwise fail strict client validation. Cursor then drops the entire tool list (0 tools) while prompts still load.
/// Emit <see cref="CallToolResult.StructuredContent"/> manually instead and leave <c>OutputSchema</c> unset.
/// See 0027 / 0031 — UseStructuredContent deferred.
/// </remarks>
internal static class ToolResults
{
    public static CallToolResult Result<T>(T value, bool structured = false) => new()
    {
        Content = [new TextContentBlock { Text = McpToolJson.Write(value) }],
        StructuredContent = structured ? McpToolJson.ToElement(value) : null
    };

    public static CallToolResult Json(string text, JsonElement? structured = null) => new()
    {
        Content = [new TextContentBlock { Text = text }],
        StructuredContent = structured
    };
}

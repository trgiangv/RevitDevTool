using System.Text.Json.Serialization;

namespace DevTools.Execution.Abstractions;

/// <summary>The reply of <c>open_document</c> and <c>close_document</c> on every host.</summary>
/// <param name="Path">The path that opens the document again.</param>
public sealed record DocumentOperationResult(
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("documentTitle")] string? DocumentTitle = null,
    [property: JsonPropertyName("path")] string? Path = null);

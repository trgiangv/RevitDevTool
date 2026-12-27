using System.Text.Json.Serialization;

namespace DevTools.Mcp.Acad.Plant;

/// <param name="Drawings">Full paths of the project's drawings by project part, such as PnId or Piping.</param>
public sealed record PlantProjectResult(
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("drawings")] IReadOnlyDictionary<string, List<string>>? Drawings = null);

using System.Text.Json.Serialization;

namespace AcadDevTool.Core.Plant3D;

/// <param name="Drawings">Full paths of the drawings on this computer by project part, such as PnId or Piping.</param>
/// <param name="NotOnDisk">The same for drawings that have no file on this computer, such as cloud drawings not downloaded yet.</param>
public sealed record PlantProjectResult(
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("drawings")] IReadOnlyDictionary<string, List<string>>? Drawings = null,
    [property: JsonPropertyName("notOnDisk")] IReadOnlyDictionary<string, List<string>>? NotOnDisk = null);

using DevTools.Ipc;
using ModelContextProtocol.Protocol;
using System.Text.Json.Serialization;

namespace DevTools.Mcp.Engine.Hosts;

[JsonConverter(typeof(JsonStringEnumConverter<PrimitiveType>))]
public enum PrimitiveType
{
    [JsonStringEnumMemberName("tool")]
    Tool,

    [JsonStringEnumMemberName("resource")]
    Resource,

    [JsonStringEnumMemberName("resource_template")]
    ResourceTemplate,
}

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public sealed class HostCatalog
{
    public required int ProcessId { get; init; }
    public required HostInfo Info { get; init; }
    public required string PipeName { get; init; }
    public required IReadOnlyList<Tool> Tools { get; init; }
    public required IReadOnlyList<Resource> Resources { get; init; }
    public required IReadOnlyList<ResourceTemplate> ResourceTemplates { get; init; }
}

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public sealed record CatalogItem(
    PrimitiveType Type,
    string Target,
    string? Description,
    int ProcessId,
    HostInfo Info,
    Tool? Tool = null,
    Resource? Resource = null,
    ResourceTemplate? ResourceTemplate = null);

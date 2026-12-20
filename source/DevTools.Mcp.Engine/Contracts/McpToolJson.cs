using DevTools.FileMetadata.Acad;
using DevTools.FileMetadata.Revit;
using DevTools.Mcp.Engine.Code;
using ModelContextProtocol;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace DevTools.Mcp.Engine.Contracts;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Dictionary<string, JsonElement>))]
[JsonSerializable(typeof(Match[]))]
[JsonSerializable(typeof(LaunchHostResult))]
[JsonSerializable(typeof(HostList))]
[JsonSerializable(typeof(RevitFileInfoResult))]
[JsonSerializable(typeof(RevitFileInfoSummaryResult))]
[JsonSerializable(typeof(DwgFileInfoResult))]
[JsonSerializable(typeof(DwgFileInfoSummaryResult))]
internal sealed partial class McpServerJsonContext : JsonSerializerContext;

public static class McpToolJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Info<T>());

    public static JsonElement ToElement<T>(T value) => JsonSerializer.SerializeToElement(value, Info<T>());

    public static string WriteRuntime(object value) => JsonSerializer.Serialize(value, Options.GetTypeInfo(value.GetType()));

    public static JsonElement ToElementRuntime(object value) => JsonSerializer.SerializeToElement(value, Options.GetTypeInfo(value.GetType()));

    public static T Read<T>(JsonElement element) => JsonSerializer.Deserialize(element, Info<T>())!;

    private static JsonTypeInfo<T> Info<T>() => (JsonTypeInfo<T>)Options.GetTypeInfo(typeof(T));

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(McpJsonUtilities.DefaultOptions);
        options.TypeInfoResolverChain.Insert(0, McpServerJsonContext.Default);
        return options;
    }
}

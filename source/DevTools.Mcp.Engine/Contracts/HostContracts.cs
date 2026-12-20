using DevTools.Hosting;
using DevTools.Ipc;
using System.Text.Json.Serialization;

namespace DevTools.Mcp.Engine.Contracts;

[UsedImplicitly]
public sealed record LaunchHostResult(
    [property: JsonPropertyName(IpcPropertyNames.HostApp)]
    [property: JsonConverter(typeof(JsonStringEnumConverter<HostApp>))]
    HostApp HostApp,
    [property: JsonPropertyName(IpcPropertyNames.ProcessId)] int ProcessId,
    [property: JsonPropertyName(IpcPropertyNames.Version)] string? Version,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName(IpcPropertyNames.Arguments)] string? Arguments,
    [property: JsonPropertyName("languageCode")] string? LanguageCode,
    [property: JsonPropertyName("dialogResult")] StartupDialogResult? DialogResult = null);

[UsedImplicitly]
public sealed record HostRow(
    [property: JsonPropertyName(IpcPropertyNames.HostApp)] string HostApp,
    [property: JsonPropertyName(IpcPropertyNames.ProcessId)] int ProcessId,
    [property: JsonPropertyName(IpcPropertyNames.Version)] string Version,
    [property: JsonPropertyName("connected")] bool Connected);

[UsedImplicitly]
public sealed record HostList([property: JsonPropertyName("hosts")] IReadOnlyList<HostRow> Hosts);

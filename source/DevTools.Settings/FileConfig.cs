using Microsoft.Extensions.Options;
using System.Text.Json;

namespace DevTools.Settings;

/// <summary>
/// Stores configurations as JSON files in the settings directory.
/// Uses reflection (<c>JsonSerializer</c> without source-gen) because each host
/// persists its own config types from RevitDevTool / AcadDevTool assemblies.
/// </summary>
[UsedImplicitly]
public sealed class FileConfig(IOptions<PathOptions> pathOptions) : IFileConfig<PathOptions>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public PathOptions Options => pathOptions.Value;

    public T? Load<T>(string? name = null) where T : class
    {
        var path = Options.GetSettingsPath(name ?? typeof(T).Name);
        if (!File.Exists(path))
            return null;

        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(stream);
        }
        catch
        {
            return null;
        }
    }

    public void Save<T>(T config, string? name = null) where T : class
    {
        var path = Options.GetSettingsPath(name ?? typeof(T).Name);
        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(path, json);
    }
}

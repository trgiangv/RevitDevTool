using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Serialization;
using ZLogger.Providers;

namespace DevTools.Logging.Options;

[Serializable]
public class FileLoggingOptions
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    [JsonPropertyName("format")]
    public SaveFormat Format { get; set; } = SaveFormat.Text;

    [JsonPropertyName("rollingInterval")]
    public RollingInterval RollingInterval { get; set; } = RollingInterval.Day;

    [JsonPropertyName("logFolder")]
    public string LogFolder { get; set; } = string.Empty;

    [JsonPropertyName("autoClean")]
    public bool AutoClean { get; set; } = true;

    public void RemoveEndedSessions()
    {
        if (!Enabled || !AutoClean || !Directory.Exists(LogFolder)) return;

        var running = Process.GetProcesses().Select(process => process.Id.ToString(CultureInfo.InvariantCulture)).ToHashSet();
        var ended = Directory.EnumerateFiles(LogFolder, "log_*")
            .Where(file => Path.GetExtension(file) is ".log" or ".json")
            .Where(file => Path.GetFileName(file).Split('_') is not [_, _, _, var id, ..] || !running.Contains(id))
            .ToList();

        foreach (var file in ended)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // ignore
            }
        }
    }
}

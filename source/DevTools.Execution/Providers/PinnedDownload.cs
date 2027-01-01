using DevTools.Execution.Services;
using Microsoft.Extensions.Logging;
using System.IO;
using System.IO.Compression;
using ZLogger;

namespace DevTools.Execution.Providers;

internal sealed class PinnedDownload(string name, string version, string url, string folder)
{
    public string MarkerPath => Path.Combine(folder, $".{name}-version");

    public bool IsMarked()
    {
        try
        {
            return File.Exists(MarkerPath)
                   && string.Equals(File.ReadAllText(MarkerPath).Trim(), version, StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public async Task InstallAsync(
        string entryFile, Action<string> place, ILogger? logger, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(folder);
        logger?.ZLogInformation($"Downloading {name} {version}...");
        var temp = Path.Combine(Path.GetTempPath(), $"{name}-{version}-{Guid.NewGuid():N}");
        try
        {
            var bytes = await NetworkService.GetBytesAsync(url, cancellationToken).ConfigureAwait(false);
            var zip = Path.Combine(Directory.CreateDirectory(temp).FullName, "download.zip");
            await File.WriteAllBytesAsync(zip, bytes, cancellationToken).ConfigureAwait(false);
            ZipFile.ExtractToDirectory(zip, Path.Combine(temp, "content"));

            place(Directory.GetFiles(temp, entryFile, SearchOption.AllDirectories).FirstOrDefault()
                  ?? throw new FileNotFoundException($"{entryFile} not found in downloaded archive."));
            await File.WriteAllTextAsync(MarkerPath, version, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            DeleteFolder(temp, logger);
        }

        logger?.ZLogInformation($"{name} {version} installed.");
    }

    private static void DeleteFolder(string path, ILogger? logger)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger?.ZLogWarning($"Temporary folder '{path}' was not removed: {ex.Message}");
        }
    }
}

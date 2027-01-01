using DevTools.Execution.Services;
using Microsoft.Extensions.Logging;
using System.IO;
using System.IO.Compression;
using ZLogger;

namespace DevTools.Execution.Providers;

/// <param name="file">The installed file. Deleting it, with or without its marker, downloads it again.</param>
internal sealed class PinnedDownload(string name, string version, string url, string folder, string file)
{
    public string MarkerPath => Path.Combine(folder, $".{name}-version");

    public bool IsInstalled()
    {
        try
        {
            return File.Exists(file)
                   && File.Exists(MarkerPath)
                   && string.Equals(File.ReadAllText(MarkerPath).Trim(), version, StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public async Task InstallAsync(Action<string> place, ILogger? logger, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(folder);
        using var turn = await FileLock.HoldAsync(MarkerPath + ".lock", cancellationToken).ConfigureAwait(false);
        if (IsInstalled()) return;

        logger?.ZLogInformation($"Downloading {name} {version}...");
        var temp = Path.Combine(Path.GetTempPath(), $"{name}-{version}-{Guid.NewGuid():N}");
        try
        {
            var bytes = await NetworkService.GetBytesAsync(url, cancellationToken).ConfigureAwait(false);
            var zip = Path.Combine(Directory.CreateDirectory(temp).FullName, "download.zip");
            await File.WriteAllBytesAsync(zip, bytes, cancellationToken).ConfigureAwait(false);
            ZipFile.ExtractToDirectory(zip, Path.Combine(temp, "content"));

            var entryFile = Path.GetFileName(file);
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

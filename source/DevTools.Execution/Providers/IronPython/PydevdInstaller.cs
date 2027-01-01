using DevTools.Utilities;
using Microsoft.Extensions.Logging;
using System.IO;

namespace DevTools.Execution.Providers.IronPython;

/// <summary>Version-pinned PyDev.Debugger 2.8.0 under AppData (uv-style zip + marker).</summary>
public static class PydevdInstaller
{
    public const string Version = "2.8.0";
    public const string Tag = "pydev_debugger_2_8_0";
    public const string DownloadUrl =
        "https://github.com/fabioz/PyDev.Debugger/archive/refs/tags/pydev_debugger_2_8_0.zip";

    private const string ArchiveFolderName = "PyDev.Debugger-pydev_debugger_2_8_0";
    private static readonly SemaphoreSlim InstallLock = new(1, 1);

    private static string GetPydevdRoot() => Path.Combine(AppUtils.GetApplicationDataPath(), "pydevd");

    public static string ExtractRoot => Path.Combine(GetPydevdRoot(), ArchiveFolderName);

    public static string PydevdPyPath => Path.Combine(ExtractRoot, "pydevd.py");

    private static PinnedDownload Download => new("pydevd", Version, DownloadUrl, GetPydevdRoot());

    internal static string VersionMarkerPath => Download.MarkerPath;

    public static bool IsInstalled() => File.Exists(PydevdPyPath) && Download.IsMarked();

    public static async Task EnsureInstalledAsync(ILogger? logger = null, CancellationToken cancellationToken = default)
    {
        await InstallLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!IsInstalled())
                await Download.InstallAsync("pydevd.py", Place, logger, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            InstallLock.Release();
        }
    }

    private static void Place(string pydevdPy)
    {
        if (Directory.Exists(ExtractRoot))
            Directory.Delete(ExtractRoot, true);

        CopyDirectory(Path.GetDirectoryName(pydevdPy)!, ExtractRoot);
    }

    private static void CopyDirectory(string source, string dest)
    {
        Directory.CreateDirectory(dest);
        foreach (var file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(dest, Path.GetFileName(file)), overwrite: true);

        foreach (var dir in Directory.GetDirectories(source))
            CopyDirectory(dir, Path.Combine(dest, Path.GetFileName(dir)));
    }
}

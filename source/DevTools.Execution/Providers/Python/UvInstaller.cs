using DevTools.Utilities;
using Microsoft.Extensions.Logging;
using System.IO;

namespace DevTools.Execution.Providers.Python;

/// <summary>Locked uv.exe under AppData bin.</summary>
public static class UvInstaller
{
    private const string UvVersion = "0.14.0";

    private static string BinPath => Path.Combine(AppUtils.GetApplicationDataPath(), "bin");

    private static PinnedDownload Download => new(
        "uv",
        UvVersion,
        $"https://github.com/astral-sh/uv/releases/download/{UvVersion}/uv-x86_64-pc-windows-msvc.zip",
        BinPath);

    public static string UvExePath => Path.Combine(BinPath, "uv.exe");

    public static bool IsUvInstalled() => File.Exists(UvExePath) && Download.IsMarked();

    public static Task SetupUvAsync(ILogger? logger = null) =>
        IsUvInstalled()
            ? Task.CompletedTask
            : Download.InstallAsync("uv.exe", exe => File.Copy(exe, UvExePath, overwrite: true), logger);
}

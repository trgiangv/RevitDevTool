using DevTools.Utilities;
using Microsoft.Extensions.Logging;
using System.IO;

namespace DevTools.Execution.Providers.Python;

/// <summary>Locked pixi.exe under AppData bin.</summary>
public static class PixiInstaller
{
    private const string PixiVersion = "0.87.0";

    private static string BinPath => Path.Combine(AppUtils.GetApplicationDataPath(), "bin");

    private static PinnedDownload Download => new(
        "pixi",
        PixiVersion,
        $"https://github.com/prefix-dev/pixi/releases/download/v{PixiVersion}/pixi-x86_64-pc-windows-msvc.zip",
        BinPath);

    public static string PixiExePath => Path.Combine(BinPath, "pixi.exe");

    public static bool IsPixiInstalled() => File.Exists(PixiExePath) && Download.IsMarked();

    public static Task SetupPixiAsync(ILogger? logger = null) =>
        IsPixiInstalled()
            ? Task.CompletedTask
            : Download.InstallAsync("pixi.exe", exe => File.Copy(exe, PixiExePath, overwrite: true), logger);
}

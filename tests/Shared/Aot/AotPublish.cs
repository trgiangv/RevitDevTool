using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;

namespace DevTools.Tests.Aot;

internal sealed record AotProject(string Folder, string ExeName);

internal sealed record AotPublishResult(string? ExePath, string Log, string? SkipReason);

internal static class AotPublish
{
    private static readonly ConcurrentDictionary<string, Lazy<Task<AotPublishResult>>> Shared = new();

    public static Task<AotPublishResult> GetAsync(string repoRoot, AotProject project) =>
        Shared.GetOrAdd(project.Folder, _ => new Lazy<Task<AotPublishResult>>(() => PublishAsync(repoRoot, project))).Value;

    private static async Task<AotPublishResult> PublishAsync(string repoRoot, AotProject project)
    {
        var installer = Path.Combine(
            Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? string.Empty,
            "Microsoft Visual Studio", "Installer");
        if (!File.Exists(Path.Combine(installer, "vswhere.exe")))
            return new AotPublishResult(null, string.Empty, "Visual Studio Installer (vswhere.exe) is missing, so the Native AOT linker cannot run.");

        var output = Path.Combine(AppContext.BaseDirectory, "aot-publish", Path.GetFileNameWithoutExtension(project.ExeName));
        var intermediate = Path.Combine(repoRoot, project.Folder, "obj", "Release");
        var savedLog = Path.Combine(intermediate, "aot-publish.log");
        if (Directory.Exists(intermediate) && !IsCurrent(savedLog, intermediate))
            Directory.Delete(intermediate, recursive: true);

        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = repoRoot,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "publish", project.Folder, "-c", "Release", "-r", "win-x64", "-o", output, "-nologo" }
        };
        using var process = Process.Start(start)!;
        var log = await Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync()).ConfigureAwait(false);
        await process.WaitForExitAsync().ConfigureAwait(false);

        var text = string.Join(Environment.NewLine, log);
        var exe = Path.Combine(output, project.ExeName);
        if (process.ExitCode != 0 || !File.Exists(exe))
            throw new InvalidOperationException($"AOT publish of {project.Folder} failed with exit code {process.ExitCode}.{Environment.NewLine}{text}");

        if (IsCurrent(savedLog, intermediate))
            return new AotPublishResult(exe, await File.ReadAllTextAsync(savedLog).ConfigureAwait(false), null);

        await File.WriteAllTextAsync(savedLog, text).ConfigureAwait(false);
        return new AotPublishResult(exe, text, null);
    }

    private static bool IsCurrent(string savedLog, string intermediate) =>
        File.Exists(savedLog)
        && Directory.EnumerateFiles(intermediate, "*.obj", SearchOption.AllDirectories)
            .All(native => File.GetLastWriteTimeUtc(native) <= File.GetLastWriteTimeUtc(savedLog));
}

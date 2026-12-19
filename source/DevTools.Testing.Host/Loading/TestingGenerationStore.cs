using DevTools.Testing.Host.Loading.Generation;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace DevTools.Testing.Host.Loading;

/// <summary>
/// Builds generations under a folder owned by this host process. A repeat build of an
/// unchanged output returns the last manifest from the file stamp alone; otherwise each
/// file is copied once while its bytes feed the generation hash.
/// </summary>
public sealed class TestingGenerationStore : IDisposable
{
    private const int MaxPublishAttempts = 3;
    private static readonly ConcurrentDictionary<string, Lock> GenerationLocks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _stampLock = new();
    private readonly Dictionary<string, StampedManifest> _lastBuilds = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _processDirectory;

    public TestingGenerationStore(string? generationsRootDirectory = null)
    {
        var root = generationsRootDirectory ?? Path.Combine(Path.GetTempPath(), "DevTools.Testing");
        var processFolder = ProcessFolderName(Environment.ProcessId, CurrentProcessStartTicks());
        _processDirectory = Path.Combine(root, processFolder);
        RemoveFoldersOfEndedProcesses(root, processFolder);
    }

    // Deterministic test/diagnostic seam; callers must not mutate staging content.
    public Action<string>? AfterFileCopied { get; set; }

    public TestingGenerationManifest Build(ITestingGenerationPolicy policy, string testAssemblyPath)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var plan = policy.CreatePlan(testAssemblyPath) ?? throw new TestingGenerationBuildException("Generation policy returned no plan.");
        ValidateSources(plan, testAssemblyPath);

        var stamp = GenerationStamp.Capture(plan);
        if (TryGetUnchanged(plan, stamp) is { } unchanged)
            return unchanged;

        string? lastFailure = null;
        for (var attempt = 0; attempt < MaxPublishAttempts; attempt++)
        {
            if (TryBuild(policy, plan, stamp, out var manifest, out lastFailure))
            {
                lock (_stampLock)
                    _lastBuilds[Path.GetFullPath(plan.SourceAssemblyPath)] = new StampedManifest(stamp, manifest!);
                return manifest!;
            }

            stamp = GenerationStamp.Capture(plan);
        }

        throw new TestingGenerationBuildException(
            $"Failed to publish a coherent generation after {MaxPublishAttempts} attempts. Last failure: {lastFailure ?? "unknown"}.");
    }

    public void Dispose()
    {
        lock (_stampLock)
            _lastBuilds.Clear();
        TryDeleteDirectory(_processDirectory);
    }

    private TestingGenerationManifest? TryGetUnchanged(TestingGenerationPlan plan, GenerationStamp stamp)
    {
        StampedManifest? last;
        lock (_stampLock)
            _lastBuilds.TryGetValue(Path.GetFullPath(plan.SourceAssemblyPath), out last);

        return last is not null && last.Stamp.Matches(stamp) && Directory.Exists(last.Manifest.ShadowDirectory)
            ? last.Manifest
            : null;
    }

    private bool TryBuild(
        ITestingGenerationPolicy policy,
        TestingGenerationPlan plan,
        GenerationStamp stamp,
        out TestingGenerationManifest? manifest,
        out string? failure)
    {
        manifest = null;
        failure = null;
        var staging = Path.Combine(_processDirectory, ".staging." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var generationId = TestingGenerationPublisher.CopyAndHash(
                plan.Files.Select(file => (file.RelativePath, file.SourcePath, Path.Combine(staging, file.RelativePath))),
                AfterFileCopied);

            if (!stamp.Matches(GenerationStamp.Capture(plan)))
            {
                failure = "source files changed during copy";
                return false;
            }

            var shadowDirectory = Path.Combine(_processDirectory, generationId);
            var generationLock = GenerationLocks.GetOrAdd(shadowDirectory, static _ => new Lock());
            lock (generationLock)
            {
                try
                {
                    if (!Directory.Exists(shadowDirectory))
                        TestingGenerationPublisher.Publish(staging, shadowDirectory);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    failure = ex.Message;
                    return false;
                }
            }

            manifest = plan.ToManifest(generationId, shadowDirectory);
            policy.ValidatePublished(manifest);
            return true;
        }
        finally
        {
            TryDeleteDirectory(staging);
        }
    }

    private static void ValidateSources(TestingGenerationPlan plan, string testAssemblyPath)
    {
        plan.ValidateShape();

        var sourceAssemblyPath = Path.GetFullPath(plan.SourceAssemblyPath);
        if (!File.Exists(sourceAssemblyPath))
            throw new TestingGenerationBuildException($"Test assembly not found: {sourceAssemblyPath}");
        if (!string.Equals(sourceAssemblyPath, Path.GetFullPath(testAssemblyPath), StringComparison.OrdinalIgnoreCase))
            throw new TestingGenerationBuildException("Generation plan source assembly does not match the requested test assembly.");

        foreach (var file in plan.Files)
        {
            if (string.IsNullOrWhiteSpace(file.SourcePath) || !File.Exists(file.SourcePath))
                throw new TestingGenerationBuildException($"Generation file not found: {file.SourcePath}");
        }
    }

    internal static string ProcessFolderName(int processId, long startTicks) =>
        processId.ToString(CultureInfo.InvariantCulture) + "-" + startTicks.ToString(CultureInfo.InvariantCulture);

    private static long CurrentProcessStartTicks()
    {
        using var process = Process.GetCurrentProcess();
        return process.StartTime.ToUniversalTime().Ticks;
    }

    private static void RemoveFoldersOfEndedProcesses(string root, string ownFolder)
    {
        if (!Directory.Exists(root))
            return;

        IEnumerable<string> folders;
        try
        {
            folders = Directory.EnumerateDirectories(root).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var folder in folders)
        {
            var name = Path.GetFileName(folder);
            if (!string.Equals(name, ownFolder, StringComparison.OrdinalIgnoreCase)
                && TryParseProcessFolder(name, out var processId, out var startTicks)
                && !IsRunning(processId, startTicks))
            {
                TryDeleteDirectory(folder);
            }
        }
    }

    private static bool TryParseProcessFolder(string name, out int processId, out long startTicks)
    {
        processId = 0;
        startTicks = 0;
        var separator = name.IndexOf('-');
        return separator > 0
               && int.TryParse(name.Substring(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out processId)
               && long.TryParse(name.Substring(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out startTicks);
    }

    private static bool IsRunning(int processId, long startTicks)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.StartTime.ToUniversalTime().Ticks == startTicks;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (Exception)
        {
            return true;
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        if (!Directory.Exists(path))
            return;

        try
        {
            Directory.Delete(path, recursive: true);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // ignore
        }

        foreach (var file in SafeEnumerateFiles(path))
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

        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // ignore
        }
    }

    private static IEnumerable<string> SafeEnumerateFiles(string path)
    {
        try
        {
            return Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private sealed record StampedManifest(GenerationStamp Stamp, TestingGenerationManifest Manifest);

    private sealed record StampEntry(string RelativePath, long Length, DateTime LastWriteUtc);

    /// <summary>Relative path, length and last write time of every plan file; no content read.</summary>
    private sealed class GenerationStamp
    {
        private readonly string _runtime;
        private readonly List<StampEntry> _entries;

        private GenerationStamp(string runtime, List<StampEntry> entries)
        {
            _runtime = runtime;
            _entries = entries;
        }

        internal static GenerationStamp Capture(TestingGenerationPlan plan) =>
            new(
                plan.FrameworkId + "|" + plan.RuntimeAssemblyRelativePath,
                plan.Files
                    .Select(file =>
                    {
                        var info = new FileInfo(file.SourcePath);
                        return info.Exists
                            ? new StampEntry(file.RelativePath, info.Length, info.LastWriteTimeUtc)
                            : new StampEntry(file.RelativePath, -1, DateTime.MinValue);
                    })
                    .OrderBy(entry => entry.RelativePath, StringComparer.OrdinalIgnoreCase)
                    .ToList());

        internal bool Matches(GenerationStamp other) =>
            string.Equals(_runtime, other._runtime, StringComparison.Ordinal)
            && _entries.SequenceEqual(other._entries);
    }
}

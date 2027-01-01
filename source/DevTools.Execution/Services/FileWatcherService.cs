using Microsoft.Extensions.Logging;
using System.IO;
using ZLogger;
namespace DevTools.Execution.Services;

/// <summary>
/// Watches file system changes with debouncing.
/// A folder root watches itself, a file root watches its own name, and every root watches its parent
/// for a rename or delete of the root.
/// </summary>
public sealed class FileWatcherService(
    ILogger<FileWatcherService>? logger = null,
    TimeSpan? debounceDelay = null,
    TimeSpan? deleteDelay = null) : IFileWatcherService
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Watched> _watched = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Pending> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeSpan _debounceDelay = debounceDelay ?? TimeSpan.FromMilliseconds(500);
    private readonly TimeSpan _deleteDelay = deleteDelay ?? TimeSpan.FromSeconds(10);
    private bool _disposed;

    public event EventHandler<FileChangedEventArgs>? FileChanged;

    public void Watch(string path, IEnumerable<string> patterns)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (string.IsNullOrWhiteSpace(path)) return;

            var root = Path.TrimEndingDirectorySeparator(path);
            var parent = Path.GetDirectoryName(root);
            if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent))
                return;

            Unwatch(root);
            var watched = new Watched(patterns.ToArray(), []);
            _watched[root] = watched;
            try
            {
                if (Directory.Exists(root))
                    WatchFolder(root, watched);
                else
                    WatchContent(root, watched, new FileSystemWatcher(parent, Path.GetFileName(root)));

                WatchRootLifecycle(root, watched, parent);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                logger?.ZLogWarning($"Could not watch '{root}': {ex.Message}");
            }
        }
    }

    public void Unwatch(string path)
    {
        var root = Path.TrimEndingDirectorySeparator(path);
        lock (_lock)
        {
            if (_watched.TryGetValue(root, out var watched))
            {
                _watched.Remove(root);
                watched.Watchers.ForEach(watcher => watcher.Dispose());
            }

            foreach (var pair in _pending.Where(p => string.Equals(p.Value.Root, root, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                pair.Value.Timer?.Dispose();
                _pending.Remove(pair.Key);
            }
        }
    }

    public void UnwatchAll()
    {
        lock (_lock)
        {
            foreach (var root in _watched.Keys.ToList())
                Unwatch(root);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            UnwatchAll();
            _disposed = true;
        }
    }

    private void WatchFolder(string root, Watched watched)
    {
        foreach (var pattern in watched.Patterns)
            WatchContent(root, watched, new FileSystemWatcher(root, pattern) { IncludeSubdirectories = true });

        var watcher = new FileSystemWatcher(root, "*")
        {
            NotifyFilter = NotifyFilters.DirectoryName,
            IncludeSubdirectories = true
        };
        watcher.Created += (_, e) => Queue(root, Change(e, FileWatcherScope.DirectoryStructure));
        watcher.Deleted += (_, e) => Queue(root, Change(e, FileWatcherScope.DirectoryStructure));
        watcher.Renamed += (_, e) => Queue(root, Change(e, FileWatcherScope.DirectoryStructure));
        Start(root, watched, watcher);
    }

    private void WatchContent(string root, Watched watched, FileSystemWatcher watcher)
    {
        watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime;
        watcher.Changed += (_, e) => Queue(root, Change(e, FileWatcherScope.FileContent));
        watcher.Created += (_, e) => Queue(root, Change(e, FileWatcherScope.FileContent));
        watcher.Deleted += (_, e) => Queue(root, Change(e, FileWatcherScope.FileContent));
        watcher.Renamed += (_, e) => Queue(root, Change(e, FileWatcherScope.FileContent));
        Start(root, watched, watcher);
    }

    private void WatchRootLifecycle(string root, Watched watched, string parent)
    {
        var watcher = new FileSystemWatcher(parent, Path.GetFileName(root))
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName
        };
        var deleted = new PendingChange(root, null, FileChangeType.Deleted, FileWatcherScope.RootLifecycle);
        watcher.Deleted += (_, _) => Queue(root, deleted);
        watcher.Renamed += (_, e) =>
        {
            if (File.Exists(e.FullPath) && !string.Equals(Path.GetExtension(e.FullPath), Path.GetExtension(root), StringComparison.OrdinalIgnoreCase))
                Queue(root, deleted);
            else
                Raise(root, Change(e, FileWatcherScope.RootLifecycle));
        };
        Start(root, watched, watcher);
    }

    private void Start(string root, Watched watched, FileSystemWatcher watcher)
    {
        watcher.Error += (_, e) => OnError(root, watcher, e.GetException());
        watched.Watchers.Add(watcher);
        watcher.EnableRaisingEvents = true;
    }

    private void OnError(string root, FileSystemWatcher watcher, Exception error)
    {
        lock (_lock)
        {
            if (!_watched.TryGetValue(root, out var watched) || !watched.Watchers.Contains(watcher))
                return;

            logger?.ZLogWarning($"Changes under '{root}' may be lost: {error.Message}");
            var isFolder = Directory.Exists(root);
            if (!isFolder && !File.Exists(root))
            {
                Queue(root, new PendingChange(root, null, FileChangeType.Deleted, FileWatcherScope.RootLifecycle));
                return;
            }

            if (!watcher.EnableRaisingEvents)
                Watch(root, watched.Patterns);

            var scope = isFolder ? FileWatcherScope.DirectoryStructure : FileWatcherScope.FileContent;
            Queue(root, new PendingChange(root, null, FileChangeType.Created, scope));
        }
    }

    private void Queue(string root, PendingChange change)
    {
        lock (_lock)
        {
            if (!_watched.ContainsKey(root))
                return;

            var key = $"{root}|{change.Scope}|{change.Path}";
            if (_pending.TryGetValue(key, out var previous))
            {
                previous.Timer?.Dispose();
                change = Merge(previous.Change, change);
            }

            var pending = new Pending(root, change);
            _pending[key] = pending;
            var delay = change.Scope == FileWatcherScope.RootLifecycle ? _deleteDelay : _debounceDelay;
            pending.Timer = new Timer(_ => Fire(key, pending), null, delay, Timeout.InfiniteTimeSpan);
        }
    }

    private void Fire(string key, Pending pending)
    {
        lock (_lock)
        {
            if (!_pending.TryGetValue(key, out var current) || current != pending)
                return;

            _pending.Remove(key);
            pending.Timer?.Dispose();
        }

        var root = pending.Root;
        var exists = File.Exists(root) || Directory.Exists(root);
        if (pending.Change.Scope != FileWatcherScope.RootLifecycle)
        {
            if (exists)
                Raise(root, pending.Change);
        }
        else if (exists)
            Restore(root);
        else
            Raise(root, pending.Change);
    }

    private void Restore(string root)
    {
        lock (_lock)
        {
            if (!_watched.TryGetValue(root, out var watched))
                return;

            Watch(root, watched.Patterns);
            Queue(root, new PendingChange(root, null, FileChangeType.Created, FileWatcherScope.FileContent));
        }
    }

    private void Raise(string root, PendingChange change)
    {
        lock (_lock)
        {
            if (!_watched.ContainsKey(root))
                return;
        }

        try
        {
            FileChanged?.Invoke(this, new FileChangedEventArgs
            {
                Path = change.Path,
                OldPath = change.OldPath,
                ChangeType = change.ChangeType,
                Scope = change.Scope
            });
        }
        catch (Exception ex)
        {
            logger?.ZLogError(ex, $"Handling a file change of '{change.Path}' failed: {ex.Message}");
        }
    }

    private static PendingChange Change(FileSystemEventArgs e, FileWatcherScope scope) => new(
        e.FullPath,
        (e as RenamedEventArgs)?.OldFullPath,
        e.ChangeType switch
        {
            WatcherChangeTypes.Created => FileChangeType.Created,
            WatcherChangeTypes.Deleted => FileChangeType.Deleted,
            WatcherChangeTypes.Renamed => FileChangeType.Renamed,
            _ => FileChangeType.Modified
        },
        scope);

    private static PendingChange Merge(PendingChange existing, PendingChange incoming)
    {
        if (existing.ChangeType != FileChangeType.Modified && incoming.ChangeType == FileChangeType.Modified)
            return existing;

        return incoming with { OldPath = incoming.OldPath ?? existing.OldPath };
    }

    private readonly record struct PendingChange(string Path, string? OldPath, FileChangeType ChangeType, FileWatcherScope Scope);

    private sealed record Watched(string[] Patterns, List<FileSystemWatcher> Watchers);

    private sealed class Pending(string root, PendingChange change)
    {
        public string Root { get; } = root;
        public PendingChange Change { get; } = change;
        public Timer? Timer { get; set; }
    }
}

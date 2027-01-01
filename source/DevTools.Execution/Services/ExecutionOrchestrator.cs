using DevTools.Execution.Interfaces;
using DevTools.Execution.Models;
using DevTools.Settings;
using DevTools.Telemetry;
using DevTools.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.IO;
using ZLogger;
namespace DevTools.Execution.Services;

/// <summary>
/// Owns Command Execution: the root tree, its saved paths, file watching, and execution.
/// </summary>
public sealed class ExecutionOrchestrator : IExecutionOrchestrator, IDisposable
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ITreeStateManager _stateManager;
    private readonly IFileWatcherService _fileWatcher;
    private readonly ISettingsService _settingsService;
    private readonly ITelemetry _telemetry;
    private readonly ILogger<ExecutionOrchestrator> _logger;
    private readonly ObservableCollection<ExecutionNodeBase> _treeRoot = [];
    private readonly SemaphoreSlim _reloadGate = new(1, 1);
    private Task? _savedPathsLoad;
    private int _clearCount;

    public IEnumerable<ExecutionNodeBase> TreeRoot => _treeRoot;

    public event EventHandler? TreeChanged;
    public event EventHandler<ExecutionProgressEventArgs>? ExecutionProgressChanged;

    public ExecutionOrchestrator(
        IServiceProvider serviceProvider,
        ITreeStateManager stateManager,
        IFileWatcherService fileWatcher,
        ISettingsService settingsService,
        ITelemetry telemetry,
        ILogger<ExecutionOrchestrator> logger)
    {
        _serviceProvider = serviceProvider;
        _stateManager = stateManager;
        _fileWatcher = fileWatcher;
        _settingsService = settingsService;
        _telemetry = telemetry;
        _logger = logger;
        _fileWatcher.FileChanged += OnFileChanged;
    }

    public Task LoadSavedPathsAsync(CancellationToken cancellationToken = default) =>
        _savedPathsLoad ??= LoadSavedPathsCoreAsync();

    private async Task LoadSavedPathsCoreAsync()
    {
        var config = _settingsService.ExecutionConfig;
        var clearCount = _clearCount;
        foreach (var path in config.DotnetAssemblyPaths.Concat(config.ScriptFolderPaths).ToList())
        {
            if (clearCount != _clearCount)
                return;

            await LoadSavedPathAsync(path).ConfigureAwait(true);
        }
    }

    private async Task LoadSavedPathAsync(string path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            try
            {
                await LoadFromPathAsync(path).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                _logger.ZLogError($"Failed to load path '{path}': {ex.Message}");
                if (PathExists(path))
                    return;
            }
        }

        if (FindRoot(path) is null)
            ForgetPath(path);
    }

    public async Task LoadFromPathAsync(string path, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Path must not be empty.", nameof(path));

        path = NormalizePath(path);
        var existing = FindRoot(path);
        if (existing is not null)
        {
            if (!AreSamePath(existing.RootPath, path))
                _logger.ZLogWarning($"Path '{path}' is already covered by root '{existing.RootPath}'. Skipping.");
            return;
        }

        var providers = _serviceProvider.GetServices<IExecutionProvider>()
            .Where(p => p.CanHandle(path))
            .OrderByDescending(p => p.Priority)
            .ToList();

        if (providers.Count == 0)
            throw new ArgumentException($"No suitable provider found or path not exist: {path}");

        var clearCount = _clearCount;
        var nodes = new List<ExecutionNodeBase>();
        var patterns = new List<string>();
        foreach (var provider in providers.Where(p => p.ValidatePath(path)))
        {
            nodes.AddRange(await provider.DiscoverAsync(path, cancellationToken).ConfigureAwait(true));
            patterns.AddRange(provider.GetWatchPatterns());
        }

        if (clearCount != _clearCount || FindRoot(path) is not null)
            return;

        AbsorbChildRoots(path);
        var state = _stateManager.CaptureState(_treeRoot);
        AddRoot(path, nodes, patterns);
        _stateManager.RestoreState(_treeRoot, state, autoExpandNew: true);
        TreeChanged?.Invoke(this, EventArgs.Empty);
    }

    public ExecutionNodeRoot? FindRoot(string path) =>
        _treeRoot.OfType<ExecutionNodeRoot>().FirstOrDefault(root => AreSamePath(root.RootPath, path))
        ?? _treeRoot.OfType<ExecutionNodeRoot>().FirstOrDefault(root => CoversAsScriptRoot(root, path));

    public async Task ReloadAsync(CancellationToken cancellationToken = default)
    {
        await _reloadGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            if (_treeRoot.Count == 0)
                return;

            foreach (var root in _treeRoot.OfType<ExecutionNodeRoot>().ToList())
            {
                try
                {
                    await ReloadRootCoreAsync(root, cancellationToken).ConfigureAwait(true);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.ZLogError($"Failed to reload path '{root.RootPath}': {ex.Message}");
                }
            }

            TreeChanged?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _reloadGate.Release();
        }
    }

    public async Task<ExecutionNodeRoot?> ReloadRootAsync(ExecutionNodeRoot root, CancellationToken cancellationToken = default)
    {
        await _reloadGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            if (await ReloadRootCoreAsync(root, cancellationToken).ConfigureAwait(true))
                TreeChanged?.Invoke(this, EventArgs.Empty);

            return _treeRoot.OfType<ExecutionNodeRoot>().FirstOrDefault(r => AreSamePath(r.RootPath, root.RootPath));
        }
        finally
        {
            _reloadGate.Release();
        }
    }

    public ExecutionNodeBase? RemoveNode(ExecutionNodeBase node)
    {
        var result = TreeNodeOperations.RemoveNodeWithCascade(_treeRoot, node, rootPath =>
        {
            _fileWatcher.Unwatch(rootPath);
            ForgetPath(rootPath);
        });
        if (result.Removed)
            TreeChanged?.Invoke(this, EventArgs.Empty);

        return result.NextSelection;
    }

    public void ClearAll()
    {
        _clearCount++;
        _treeRoot.Clear();
        _fileWatcher.UnwatchAll();
        var config = _settingsService.ExecutionConfig;
        config.DotnetAssemblyPaths.Clear();
        config.ScriptFolderPaths.Clear();
        PersistPaths();
        TreeChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<ExecutionResult> ExecuteAsync(ExecutionNodeBase node, CancellationToken cancellationToken = default)
    {
        if (!node.IsExecutable)
            return ExecutionResult.Skipped();

        TreeNodeOperations.MarkLastExecuted(_treeRoot, node);

        var progress = new Progress<string>(message =>
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            ExecutionProgressChanged?.Invoke(this, new ExecutionProgressEventArgs(message));
        });

        var providerKind = GetProviderKind(node);
        using var operation = _telemetry.StartOperation(TelemetryKeys.Operation.Execution, providerKind);

        var result = await node.ExecuteAsync(progress, cancellationToken);

        if (!string.IsNullOrWhiteSpace(result.Message))
        {
            ExecutionProgressChanged?.Invoke(this, new ExecutionProgressEventArgs(result.Message));
        }

        if (result.Success)
            operation.Complete();
        else if (result.IsCancelled)
            operation.Cancel();
        else
            operation.Fail(result.Exception);

        return result;
    }

    public void Dispose()
    {
        _fileWatcher.FileChanged -= OnFileChanged;
        _fileWatcher.Dispose();
        _reloadGate.Dispose();
    }

    private void RememberPath(string path, ContainerMode container)
    {
        var config = _settingsService.ExecutionConfig;
        var list = container == ContainerMode.Assembly ? config.DotnetAssemblyPaths : config.ScriptFolderPaths;
        if (list.Any(saved => AreSamePath(saved, path)))
            return;

        list.Add(path);
        PersistPaths();
    }

    private void ForgetPath(string path)
    {
        var config = _settingsService.ExecutionConfig;
        var removed = config.DotnetAssemblyPaths.RemoveAll(p => AreSamePath(p, path))
                      + config.ScriptFolderPaths.RemoveAll(p => AreSamePath(p, path));
        if (removed > 0)
            PersistPaths();
    }

    private void PersistPaths()
    {
        try
        {
            _settingsService.SaveSettings();
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"Saving Command Execution paths failed: {ex.Message}");
        }
    }

    private void AddRoot(string path, IEnumerable<ExecutionNodeBase> nodes, IEnumerable<string> patterns)
    {
        TreeNodeOperations.MergeNodesIntoTree(_treeRoot, nodes);
        if (FindRoot(path) is not { } root)
            return;

        _fileWatcher.Watch(path, patterns);
        RememberPath(root.RootPath, root.ContainerMode);
    }

    private void DropRoot(ExecutionNodeRoot root)
    {
        _fileWatcher.Unwatch(root.RootPath);
        _treeRoot.Remove(root);
        ForgetPath(root.RootPath);
    }

    private void AbsorbChildRoots(string path)
    {
        if (!Directory.Exists(path))
            return;

        var childRoots = _treeRoot
            .OfType<ExecutionNodeRoot>()
            .Where(root => root.ContainerMode == ContainerMode.Script
                           && !AreSamePath(root.RootPath, path)
                           && IsPathUnderRoot(root.RootPath, path))
            .ToList();

        childRoots.ForEach(DropRoot);
    }

    private static string GetProviderKind(ExecutionNodeBase node) =>
        node is ExecutionNode executable ? executable.ExecutionMode.ToString() : "unknown";

    private IExecutionProvider GetProvider(ExecutionNodeRoot root) =>
        _serviceProvider.GetRequiredKeyedService<IExecutionProvider>(root.ContainerMode);

    private void OnFileChanged(object? sender, FileChangedEventArgs e)
    {
        if (e.ChangeType == FileChangeType.Modified)
            return;

        HostUiHelper.RunOnMainThread(async void () =>
        {
            try
            {
                await HandleFileChangeAsync(e).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning($"Could not reload after a file change: {ex.Message}");
            }
        });
    }

    private async Task HandleFileChangeAsync(FileChangedEventArgs e)
    {
        await _reloadGate.WaitAsync().ConfigureAwait(true);
        try
        {
            var changed = e.Scope switch
            {
                FileWatcherScope.RootLifecycle => await HandleRootLifecycleEventAsync(e).ConfigureAwait(true),
                FileWatcherScope.FileContent or FileWatcherScope.DirectoryStructure => await ReloadAffectedRootAsync(e).ConfigureAwait(true),
                _ => false
            };

            if (changed)
            {
                TreeChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            _reloadGate.Release();
        }
    }

    private async Task<bool> HandleRootLifecycleEventAsync(FileChangedEventArgs e)
    {
        if (e.ChangeType == FileChangeType.Renamed && !string.IsNullOrEmpty(e.OldPath))
        {
            return await HandleRootRenameAsync(e.OldPath!, e.Path).ConfigureAwait(true);
        }

        if (e.ChangeType != FileChangeType.Deleted || FindExactRoot(e.Path) is not { } root)
            return false;

        if (PathExists(root.RootPath))
        {
            _fileWatcher.Watch(root.RootPath, GetProvider(root).GetWatchPatterns());
            return await ReloadRootCoreAsync(root, CancellationToken.None).ConfigureAwait(true);
        }

        DropRoot(root);
        return true;
    }

    private async Task<bool> HandleRootRenameAsync(string oldPath, string newPath)
    {
        var renamedRoot = FindExactRoot(oldPath);
        if (renamedRoot == null)
            return false;

        var provider = GetProvider(renamedRoot);
        ExecutionNodeBase[] nodes = [];
        var unreadable = false;
        try
        {
            if (provider.ValidatePath(newPath))
                nodes = [.. await provider.DiscoverAsync(newPath).ConfigureAwait(true)];
        }
        catch (Exception ex)
        {
            _logger.ZLogError($"Failed to load renamed path '{newPath}': {ex.Message}");
            unreadable = PathExists(newPath);
        }

        if (!ReferenceEquals(FindExactRoot(oldPath), renamedRoot))
            return false;

        DropRoot(renamedRoot);
        if (unreadable)
            RememberPath(newPath, renamedRoot.ContainerMode);
        else if (FindRoot(newPath) is null)
            AddRoot(newPath, nodes, provider.GetWatchPatterns());

        return true;
    }

    private Task<bool> ReloadAffectedRootAsync(FileChangedEventArgs e)
    {
        var affectedRoot = FindAffectedRoot(e);
        return affectedRoot == null
            ? Task.FromResult(false)
            : ReloadRootCoreAsync(affectedRoot, CancellationToken.None);
    }

    private async Task<bool> ReloadRootCoreAsync(ExecutionNodeRoot root, CancellationToken cancellationToken)
    {
        if (FindExactRoot(root.RootPath) is not { } current)
            return false;

        var nodes = await GetProvider(current).DiscoverAsync(current.RootPath, cancellationToken).ConfigureAwait(true);
        if (!ReferenceEquals(FindExactRoot(current.RootPath), current))
            return false;

        var state = _stateManager.CaptureState(_treeRoot);
        var previousExecutableIds = TreeNodeOperations.CollectExecutableIdSet(_treeRoot);
        if (nodes.OfType<ExecutionNodeRoot>().FirstOrDefault() is { } discovered)
            _treeRoot[_treeRoot.IndexOf(current)] = discovered;
        else
            DropRoot(current);

        _stateManager.RestoreState(_treeRoot, state, autoExpandNew: false);
        TreeNodeOperations.PromoteLatestNewExecutable(_treeRoot, previousExecutableIds);
        return true;
    }

    private ExecutionNodeRoot? FindAffectedRoot(FileChangedEventArgs e)
    {
        return FindExactRoot(e.Path) ?? _treeRoot
            .OfType<ExecutionNodeRoot>()
            .FirstOrDefault(root =>
                IsPathUnderRoot(e.Path, root.RootPath) ||
                !string.IsNullOrEmpty(e.OldPath) && IsPathUnderRoot(e.OldPath!, root.RootPath));
    }

    private ExecutionNodeRoot? FindExactRoot(string path)
    {
        return _treeRoot
            .OfType<ExecutionNodeRoot>()
            .FirstOrDefault(root => AreSamePath(root.RootPath, path));
    }

    private static bool CoversAsScriptRoot(ExecutionNodeRoot root, string path) =>
        root.ContainerMode == ContainerMode.Script
        && !path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
        && IsPathUnderRoot(path, root.RootPath);

    private static bool IsPathUnderRoot(string path, string rootPath)
    {
        var root = NormalizePath(rootPath).TrimEnd(Path.DirectorySeparatorChar);
        return AreSamePath(path, rootPath)
               || NormalizePath(path).StartsWith($"{root}{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
    }

    private static bool AreSamePath(string left, string right) =>
        string.Equals(NormalizePath(left), NormalizePath(right), StringComparison.OrdinalIgnoreCase);

    private static bool PathExists(string path) => File.Exists(path) || Directory.Exists(path);

    private static string NormalizePath(string path) =>
        string.IsNullOrWhiteSpace(path) ? string.Empty : Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}

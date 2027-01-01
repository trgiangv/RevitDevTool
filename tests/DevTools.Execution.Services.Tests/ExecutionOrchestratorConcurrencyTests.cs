using DevTools.Execution.Abstractions;
using DevTools.Execution.Interfaces;
using DevTools.Execution.Models;
using DevTools.Execution.Services;
using DevTools.Settings.Configs;
using DevTools.Telemetry;
using DevTools.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace DevTools.Execution.Tests;

[TestClass]
public sealed class ExecutionOrchestratorConcurrencyTests
{
    public TestContext TestContext { get; set; } = null!;

    private readonly HeldProvider _provider = new();
    private readonly ExecutionTestHelpers.FakeFileWatcherService _watcher = ExecutionTestHelpers.CreateFileWatcher();
    private readonly ExecutionConfig _config = new();
    private readonly RecordingLogger _logger = new();
    private ExecutionOrchestrator _orchestrator = null!;
    private string _directory = null!;

    [TestInitialize]
    public void Initialize()
    {
        if (HostUiHelper.HostDispatcher is not null)
            Assert.Inconclusive("Host dispatcher is initialized; file-change handler requires inline dispatch.");

        _directory = ExecutionTestHelpers.CreateTempDirectory("orchestrator-concurrency");
        _orchestrator = CreateOrchestrator(_provider);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _orchestrator?.Dispose();
        if (_directory is not null && Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [TestMethod]
    public async Task Queued_reload_returns_newest_tree()
    {
        var path = Folder("a");
        await _orchestrator.LoadFromPathAsync(path, TestContext.CancellationToken);
        var stale = Root(path);
        _provider.Hold = true;

        var first = _orchestrator.ReloadAsync(TestContext.CancellationToken);
        var second = _orchestrator.ReloadRootAsync(stale, TestContext.CancellationToken);
        _provider.Entry = "second";
        _provider.Release();
        await first;
        await _provider.WaitForReadAsync(TestContext.CancellationToken);
        _provider.Entry = "third";
        _provider.Release();
        var result = await second;

        Assert.AreEqual("third", result?.Children.Single().Id);
        Assert.AreSame(result, _orchestrator.TreeRoot.Single());
    }

    [TestMethod]
    public async Task Root_removed_during_reload_stays_removed()
    {
        var path = Folder("a");
        await _orchestrator.LoadFromPathAsync(path, TestContext.CancellationToken);
        _provider.Hold = true;

        var reload = _orchestrator.ReloadAsync(TestContext.CancellationToken);
        _orchestrator.RemoveNode(Root(path));
        _provider.Release();
        await reload;

        AssertLoaded();
    }

    [TestMethod]
    public async Task Selection_made_during_reload_stays()
    {
        var path = Folder("a");
        await _orchestrator.LoadFromPathAsync(path, TestContext.CancellationToken);
        _provider.Hold = true;

        var reload = _orchestrator.ReloadAsync(TestContext.CancellationToken);
        Root(path).IsExpanded = false;
        await _orchestrator.ExecuteAsync(Root(path).Children.Single(), TestContext.CancellationToken);
        Root(path).Children.Single().IsSelected = true;
        _provider.Release();
        await reload;

        var root = Root(path);
        Assert.IsFalse(root.IsExpanded);
        Assert.IsTrue(root.Children.Single().IsSelected);
        Assert.IsTrue(root.Children.Single().IsLastExecuted);
    }

    [TestMethod]
    public async Task Tree_unchanged_until_all_providers_read()
    {
        var path = Folder("a");
        var second = new HeldProvider { Hold = true, Entry = "second" };
        using var orchestrator = CreateOrchestrator(_provider, second);

        var load = orchestrator.LoadFromPathAsync(path, TestContext.CancellationToken);
        var partial = orchestrator.TreeRoot.Count();
        second.Release();
        await load;

        Assert.AreEqual(0, partial);
        Assert.HasCount(1, orchestrator.TreeRoot);
    }

    [TestMethod]
    public async Task Child_root_stays_until_parent_read()
    {
        var parent = Folder("a");
        var child = Folder("a", "b");
        await _orchestrator.LoadFromPathAsync(child, TestContext.CancellationToken);
        _provider.Hold = true;

        var load = _orchestrator.LoadFromPathAsync(parent, TestContext.CancellationToken);
        var during = _orchestrator.TreeRoot.Count();
        _provider.Release();
        await load;

        Assert.AreEqual(1, during);
        AssertLoaded(parent);
    }

    [TestMethod]
    public async Task Same_path_added_twice_loads_once()
    {
        var path = Folder("a");
        _provider.Hold = true;

        var first = _orchestrator.LoadFromPathAsync(path, TestContext.CancellationToken);
        var second = _orchestrator.LoadFromPathAsync(path, TestContext.CancellationToken);
        _provider.Release();
        await first;
        var loaded = Root(path);
        _provider.Entry = "late";
        _provider.Release();
        await second;

        Assert.AreSame(loaded, Root(path));
        Assert.AreEqual("first", loaded.Children.Single().Id);
    }

    [TestMethod]
    public async Task Clear_drops_a_pending_load()
    {
        var path = Folder("a");
        _provider.Hold = true;

        var load = _orchestrator.LoadFromPathAsync(path, TestContext.CancellationToken);
        _orchestrator.ClearAll();
        _provider.Release();
        await load;

        AssertLoaded();
    }

    [TestMethod]
    public async Task Clear_stops_saved_path_loading()
    {
        _config.ScriptFolderPaths.AddRange([Folder("a"), Folder("b")]);
        _provider.Hold = true;

        var load = _orchestrator.LoadSavedPathsAsync(TestContext.CancellationToken);
        _orchestrator.ClearAll();
        _provider.Hold = false;
        _provider.Release();
        await load;

        Assert.AreEqual(1, _provider.ReadCount);
        AssertLoaded();
    }

    [TestMethod]
    public async Task Unreadable_renamed_root_stays_saved()
    {
        var path = Folder("a");
        await _orchestrator.LoadFromPathAsync(path, TestContext.CancellationToken);
        var renamed = Path.Combine(_directory, "renamed");
        Directory.Move(path, renamed);
        _provider.Failure = new IOException("file in use");

        Raise(FileChangeType.Renamed, renamed, path);

        Assert.IsEmpty(_orchestrator.TreeRoot);
        Assert.AreSequenceEqual(new[] { renamed }, _config.ScriptFolderPaths);
        Assert.Contains("file in use", _logger.Problems.Single());
    }

    [TestMethod]
    public async Task Renamed_root_stays_while_read()
    {
        var path = Folder("a");
        await _orchestrator.LoadFromPathAsync(path, TestContext.CancellationToken);
        var renamed = Path.Combine(_directory, "renamed");
        Directory.Move(path, renamed);
        _provider.Hold = true;

        Raise(FileChangeType.Renamed, renamed, path);
        var during = _config.ScriptFolderPaths.ToList();
        _provider.Release();

        Assert.AreSequenceEqual(new[] { path }, during);
        AssertLoaded(renamed);
    }

    [TestMethod]
    public async Task Root_cleared_during_rename_stays_cleared()
    {
        var path = Folder("a");
        await _orchestrator.LoadFromPathAsync(path, TestContext.CancellationToken);
        var renamed = Path.Combine(_directory, "renamed");
        Directory.Move(path, renamed);
        _provider.Hold = true;

        Raise(FileChangeType.Renamed, renamed, path);
        _orchestrator.ClearAll();
        _provider.Release();

        AssertLoaded();
    }

    [TestMethod]
    public async Task Changed_root_reloads_before_its_parent()
    {
        var parent = Folder("a");
        await _orchestrator.LoadFromPathAsync(parent, TestContext.CancellationToken);
        var outer = Root(parent);
        var inner = ExecutionTestHelpers.CreateScriptRoot(Folder("a", "b"));
        ((ICollection<ExecutionNodeBase>)_orchestrator.TreeRoot).Add(inner);

        _watcher.Raise(new FileChangedEventArgs
        {
            Path = inner.RootPath,
            ChangeType = FileChangeType.Created,
            Scope = FileWatcherScope.FileContent,
        });

        var roots = _orchestrator.TreeRoot.ToArray();
        Assert.AreSame(outer, roots[0]);
        Assert.AreNotSame(inner, roots[1]);
    }

    [TestMethod]
    public async Task Recreated_root_is_kept()
    {
        var path = Folder("a");
        await _orchestrator.LoadFromPathAsync(path, TestContext.CancellationToken);
        _watcher.Watched.Clear();

        Raise(FileChangeType.Deleted, path);

        AssertLoaded(path);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2027)]
    [DataRow(48151623)]
    public void Tree_settings_watches_agree_under_load(int seed) =>
        SingleThreadContext.Run(() => StressAsync(new Random(seed)));

    private async Task StressAsync(Random random)
    {
        var folders = new List<string> { Folder("a"), Folder("a", "x"), Folder("a", "y"), Folder("b"), Folder("c") };
        var running = new List<Task>();
        _provider.Hold = true;

        for (var step = 0; step < 600; step++)
        {
            Act(random, folders, running);
            await Task.Yield();
        }

        while (running.Any(task => !task.IsCompleted) || _provider.Pending > 0)
        {
            _provider.Release(random);
            await Task.Yield();
        }

        await Task.WhenAll(running);
        var roots = _orchestrator.TreeRoot.OfType<ExecutionNodeRoot>().Select(root => root.RootPath).Order().ToArray();
        Assert.AreSequenceEqual(roots, _config.ScriptFolderPaths.Order().ToArray());
        Assert.AreSequenceEqual(roots, _watcher.Watched.Order().ToArray());
        Assert.IsEmpty(_logger.Problems, string.Join(Environment.NewLine, _logger.Problems));
    }

    private void Act(Random random, List<string> folders, List<Task> running)
    {
        var existing = folders.Where(Directory.Exists).ToList();
        var roots = _orchestrator.TreeRoot.OfType<ExecutionNodeRoot>().ToList();
        var root = roots.Count > 0 ? roots[random.Next(roots.Count)] : null;
        switch (random.Next(24))
        {
            case < 5:
                running.Add(_orchestrator.LoadFromPathAsync(existing[random.Next(existing.Count)], TestContext.CancellationToken));
                break;
            case 5 when root is not null:
                _orchestrator.RemoveNode(root);
                break;
            case 6 or 7 when root is not null:
                running.Add(_orchestrator.ReloadRootAsync(root, TestContext.CancellationToken));
                break;
            case 8:
                running.Add(_orchestrator.ReloadAsync(TestContext.CancellationToken));
                break;
            case 9 when root is not null && Directory.Exists(root.RootPath):
                var renamed = Path.Combine(Path.GetDirectoryName(root.RootPath)!, $"r{folders.Count}");
                Directory.Move(root.RootPath, renamed);
                folders.Add(renamed);
                Raise(FileChangeType.Renamed, renamed, root.RootPath);
                break;
            case 10 when root is not null && Directory.Exists(root.RootPath):
                Directory.Delete(root.RootPath, recursive: true);
                Raise(FileChangeType.Deleted, root.RootPath);
                folders.Add(Folder($"n{folders.Count}"));
                break;
            case 11 when random.Next(4) == 0:
                _orchestrator.ClearAll();
                break;
            default:
                _provider.Release(random);
                break;
        }
    }

    private void Raise(FileChangeType change, string path, string? oldPath = null) =>
        _watcher.Raise(new FileChangedEventArgs
        {
            Path = path,
            OldPath = oldPath,
            ChangeType = change,
            Scope = FileWatcherScope.RootLifecycle,
        });

    private string Folder(params string[] parts)
    {
        var path = Path.Combine([_directory, .. parts]);
        Directory.CreateDirectory(path);
        return path;
    }

    private ExecutionNodeRoot Root(string path) => _orchestrator.FindRoot(path)!;

    private void AssertLoaded(params string[] paths)
    {
        Assert.AreSequenceEqual(paths, _orchestrator.TreeRoot.OfType<ExecutionNodeRoot>().Select(root => root.RootPath).ToArray());
        Assert.AreSequenceEqual(paths, _config.ScriptFolderPaths);
        Assert.AreSequenceEqual(paths, _watcher.Watched.ToArray());
    }

    private ExecutionOrchestrator CreateOrchestrator(params HeldProvider[] providers)
    {
        var services = new ServiceCollection();
        foreach (var provider in providers)
            services.AddSingleton<IExecutionProvider>(provider);
        services.AddKeyedSingleton<IExecutionProvider>(ContainerMode.Script, providers[0]);

        return new ExecutionOrchestrator(
            services.BuildServiceProvider(),
            new TreeStateManager(),
            _watcher,
            ExecutionTestHelpers.CreateSettings(_config),
            new NoOpTelemetry(),
            _logger);
    }

    private sealed class HeldProvider : IExecutionProvider
    {
        private readonly List<TaskCompletionSource> _reads = [];
        private TaskCompletionSource _started = new();

        public string Name => "Script";
        public int Priority => 100;
        public bool Hold { get; set; }
        public string Entry { get; set; } = "first";
        public Exception? Failure { get; set; }
        public int ReadCount { get; private set; }
        public int Pending => _reads.Count;

        public bool CanHandle(string path) => true;
        public bool ValidatePath(string path) => true;
        public IEnumerable<string> GetWatchPatterns() => ["*.csx"];

        public async Task<IEnumerable<ExecutionNodeBase>> DiscoverAsync(string path, CancellationToken cancellationToken = default)
        {
            ReadCount++;
            if (Hold)
            {
                var read = new TaskCompletionSource();
                _reads.Add(read);
                _started.TrySetResult();
                await read.Task;
            }

            if (Failure is not null)
                throw Failure;

            return Directory.Exists(path)
                ? [ExecutionTestHelpers.CreateScriptRoot(path, ExecutionTestHelpers.CreateExecutableNode(Entry))]
                : [];
        }

        public async Task WaitForReadAsync(CancellationToken cancellationToken)
        {
            while (_reads.Count == 0)
            {
                _started = new TaskCompletionSource();
                await _started.Task.WaitAsync(cancellationToken);
            }
        }

        public void Release(Random? random = null)
        {
            if (_reads.Count == 0)
                return;

            var index = random?.Next(_reads.Count) ?? 0;
            var read = _reads[index];
            _reads.RemoveAt(index);
            read.SetResult();
        }
    }

    private sealed class RecordingLogger : ILogger<ExecutionOrchestrator>
    {
        public List<string> Problems { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            if (logLevel >= LogLevel.Warning && !message.Contains("already covered"))
                Problems.Add(message);
        }
    }

    private sealed class SingleThreadContext : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public static void Run(Func<Task> main)
        {
            var previous = Current;
            var context = new SingleThreadContext();
            SetSynchronizationContext(context);
            try
            {
                var task = main();
                task.ContinueWith(_ => context._queue.CompleteAdding(), TaskScheduler.Default);
                foreach (var (callback, state) in context._queue.GetConsumingEnumerable())
                    callback(state);
                task.GetAwaiter().GetResult();
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        }
    }
}

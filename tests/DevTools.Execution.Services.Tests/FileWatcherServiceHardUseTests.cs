using DevTools.Execution.Abstractions;
using DevTools.Execution.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;

namespace DevTools.Execution.Tests;

[TestClass]
public sealed class FileWatcherServiceHardUseTests
{
    public TestContext TestContext { get; set; } = null!;

    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan DeleteDelay = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(900);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly BlockingCollection<FileChangedEventArgs> _events = [];
    private FileWatcherService _service = null!;
    private string _directory = null!;

    [TestInitialize]
    public void Initialize()
    {
        _directory = ExecutionTestHelpers.CreateTempDirectory("fw-hard");
        _service = new FileWatcherService(debounceDelay: Debounce, deleteDelay: DeleteDelay);
        _service.FileChanged += (_, e) => _events.Add(e);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _service.Dispose();
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [TestMethod]
    public async Task Change_during_slow_handler_is_reported()
    {
        var root = Folder("root");
        using var entered = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        _service.FileChanged += (_, _) =>
        {
            entered.Release();
            release.Wait(Timeout);
        };
        _service.Watch(root, ["*.csx"]);
        var content = Watchers().First(watcher => watcher.Filter == "*.csx");

        Simulate(content, "OnChanged", new FileSystemEventArgs(WatcherChangeTypes.Changed, root, "a.csx"));
        Assert.IsTrue(await entered.WaitAsync(Timeout, TestContext.CancellationToken));
        Simulate(content, "OnChanged", new FileSystemEventArgs(WatcherChangeTypes.Changed, root, "a.csx"));
        release.Set();

        Assert.IsTrue(await entered.WaitAsync(Timeout, TestContext.CancellationToken));
    }

    [TestMethod]
    public void Lost_events_reload_the_folder()
    {
        var root = Folder("root");
        _service.Watch(root, ["*.csx"]);

        Simulate(Watchers().First(), "OnError", new ErrorEventArgs(new InternalBufferOverflowException("too many")));

        var change = Next(e => e.Scope == FileWatcherScope.DirectoryStructure);
        Assert.AreEqual(root, change.Path);
        Assert.AreNotEqual(FileChangeType.Modified, change.ChangeType);
    }

    [TestMethod]
    public void Lost_events_reload_the_dll()
    {
        var dll = WriteFile("Commands.dll");
        _service.Watch(dll, ["*.dll"]);

        Simulate(Watchers().First(), "OnError", new ErrorEventArgs(new InternalBufferOverflowException("too many")));

        var change = Next(e => e.Scope == FileWatcherScope.FileContent);
        Assert.AreEqual(dll, change.Path);
        Assert.AreEqual(FileChangeType.Created, change.ChangeType);
    }

    [TestMethod]
    public async Task Recreated_folder_is_watched_again()
    {
        var root = Folder("root");
        _service.Watch(root, ["*.csx"]);

        Directory.Delete(root, recursive: true);
        Directory.CreateDirectory(root);
        Next(e => e.Path == root);
        await Task.Delay(Quiet, TestContext.CancellationToken);
        Drain();
        var script = WriteFile("root", "late.csx");

        Next(e => e.Path == script);
    }

    [TestMethod]
    public async Task Recreated_dll_folder_is_watched_again()
    {
        var dll = WriteFile("bin", "Commands.dll");
        _service.Watch(dll, ["*.dll"]);

        Directory.Delete(Path.GetDirectoryName(dll)!, recursive: true);
        Folder("bin");
        File.WriteAllText(dll, "new");
        Next(e => e.Path == dll);
        await Task.Delay(Quiet, TestContext.CancellationToken);
        Drain();
        File.WriteAllText(dll, "newer");

        Next(e => e.Path == dll);
    }

    [TestMethod]
    public void Dll_moved_aside_reloads_when_rebuilt()
    {
        var dll = WriteFile("Commands.dll");
        _service.Watch(dll, ["*.dll"]);

        File.Move(dll, dll + ".old");
        File.WriteAllText(dll, "new");

        Next(e => e.Path == dll && e.Scope == FileWatcherScope.FileContent);
        Assert.IsFalse(_events.Any(e => e.Scope == FileWatcherScope.RootLifecycle));
    }

    [TestMethod]
    public void Dll_moved_aside_for_good_is_deleted()
    {
        var dll = WriteFile("Commands.dll");
        _service.Watch(dll, ["*.dll"]);

        File.Move(dll, dll + ".old");

        var change = Next(e => e.Scope == FileWatcherScope.RootLifecycle);
        Assert.AreEqual(FileChangeType.Deleted, change.ChangeType);
    }

    [TestMethod]
    public void Deleted_root_is_reported_after_delay()
    {
        var root = Folder("root");
        _service.Watch(root, ["*.csx"]);
        WriteFile("root", "a.csx");

        Directory.Delete(root, recursive: true);

        var change = Next(e => e.ChangeType == FileChangeType.Deleted && e.Scope == FileWatcherScope.RootLifecycle);
        Assert.AreEqual(root, change.Path);
    }

    [TestMethod]
    public async Task Missing_folder_raises_no_content_event()
    {
        var root = Folder("root");
        using var service = new FileWatcherService(debounceDelay: Debounce, deleteDelay: TimeSpan.FromMinutes(1));
        service.FileChanged += (_, e) => _events.Add(e);
        WriteFile("root", "a.csx");
        service.Watch(root, ["*.csx"]);

        Directory.Delete(root, recursive: true);
        await Task.Delay(Quiet, TestContext.CancellationToken);

        Assert.IsEmpty(_events);
    }

    [TestMethod]
    public async Task Sibling_folder_changes_are_ignored()
    {
        var root = Folder("root");
        Folder("other");
        _service.Watch(root, ["*.csx"]);

        WriteFile("other", "a.csx");
        WriteFile("b.csx");
        await Task.Delay(Quiet, TestContext.CancellationToken);

        Assert.IsEmpty(_events);
    }

    [TestMethod]
    public async Task Dll_root_watches_only_its_file()
    {
        var dll = WriteFile("Commands.dll");
        Folder("nested");
        _service.Watch(dll, ["*.dll"]);

        WriteFile("Other.dll");
        WriteFile("nested", "Commands.dll");
        await Task.Delay(Quiet, TestContext.CancellationToken);
        Assert.IsEmpty(_events);

        File.WriteAllText(dll, "rebuilt");
        Next(e => e.Path == dll);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Unwatched_delete_raises_nothing(bool dispose)
    {
        var root = Folder("root");
        _service.Watch(root, ["*.csx"]);
        var lifecycle = Watchers().Single(watcher => watcher.Filter == "root");
        Directory.Delete(root, recursive: true);
        Simulate(lifecycle, "OnDeleted", new FileSystemEventArgs(WatcherChangeTypes.Deleted, _directory, "root"));

        if (dispose)
            _service.Dispose();
        else
            _service.Unwatch(root);
        await Task.Delay(Quiet, TestContext.CancellationToken);

        Assert.IsEmpty(_events);
    }

    [TestMethod]
    public void Container_resolves_the_service()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IFileWatcherService, FileWatcherService>();
        using var provider = services.BuildServiceProvider();

        Assert.IsInstanceOfType<FileWatcherService>(provider.GetRequiredService<IFileWatcherService>());
    }

    private FileChangedEventArgs Next(Func<FileChangedEventArgs, bool> matches)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        limit.CancelAfter(Timeout);
        while (true)
        {
            var change = _events.Take(limit.Token);
            if (matches(change))
                return change;
        }
    }

    private void Drain()
    {
        while (_events.TryTake(out _))
        {
        }
    }

    private List<FileSystemWatcher> Watchers()
    {
        var field = typeof(FileWatcherService).GetField("_watched", BindingFlags.NonPublic | BindingFlags.Instance)!;
        return ((IDictionary)field.GetValue(_service)!).Values.Cast<object>()
            .SelectMany(watched => (IEnumerable<FileSystemWatcher>)watched.GetType().GetProperty("Watchers")!.GetValue(watched)!)
            .ToList();
    }

    private static void Simulate(FileSystemWatcher watcher, string method, EventArgs args) =>
        typeof(FileSystemWatcher)
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance, [args.GetType()])!
            .Invoke(watcher, [args]);

    private string Folder(params string[] parts)
    {
        var path = Path.Combine([_directory, .. parts]);
        Directory.CreateDirectory(path);
        return path;
    }

    private string WriteFile(params string[] parts)
    {
        var path = Path.Combine([_directory, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "stub");
        return path;
    }
}

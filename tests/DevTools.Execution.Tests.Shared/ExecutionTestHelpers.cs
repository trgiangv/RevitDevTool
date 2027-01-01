using DevTools.Execution.Abstractions;
using DevTools.Execution.Diagnostics;
using DevTools.Execution.Interfaces;
using DevTools.Execution.Models;
using DevTools.Execution.Providers;
using DevTools.Execution.Providers.Python;
using DevTools.Hosting;
using DevTools.Settings;
using DevTools.Settings.Configs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Python.Runtime;
using System.Reflection;

namespace DevTools.Execution.Tests;

public static class ExecutionTestHelpers
{
    public static string CreateTempDirectory(string prefix = "execution-test")
    {
        var directory = Path.Combine(Path.GetTempPath(), $"{prefix}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    public static IHostContextExecutor InlineHostContext() => new InlineHostContextExecutor();

    public static ISettingsService CreateSettings(ExecutionConfig? config = null)
    {
        var settings = new Mock<ISettingsService>();
        settings.SetupGet(s => s.ExecutionConfig).Returns(config ?? new ExecutionConfig());
        return settings.Object;
    }

    public static Mock<IHostContextExecutor> MockHostContext()
    {
        var mock = new Mock<IHostContextExecutor>();
        mock.Setup(h => h.ExecuteAsync(It.IsAny<Func<ExecutionResult>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<ExecutionResult>, CancellationToken>((handler, _) => Task.FromResult(handler()));
        mock.Setup(h => h.ExecuteAsync(It.IsAny<Action>(), It.IsAny<CancellationToken>()))
            .Returns<Action, CancellationToken>((action, _) =>
            {
                action();
                return Task.CompletedTask;
            });
        return mock;
    }

    public static ICompiledScriptBridge CreateScriptBridge(string commandTypeName = "ScriptCommand")
    {
        return new InlineCompiledScriptBridge(commandTypeName);
    }

    public static IHostAppInfo CreateHostAppInfo(HostApp host = HostApp.Revit, string versionNumber = "2025") =>
        new FakeHostAppInfo(host, versionNumber);

    public static ServiceProvider BuildExecutionServiceProvider(
        IHostContextExecutor? hostContext = null,
        ICompiledScriptBridge? scriptBridge = null,
        ICommandDiscovery? commandDiscovery = null,
        ICommandRunner? commandRunner = null,
        IIronPythonBridge? ironPythonBridge = null,
        IPythonBridge? pythonBridge = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IHostAppInfo>(CreateHostAppInfo());
        services.AddSingleton(hostContext ?? InlineHostContext());
        services.AddSingleton(scriptBridge ?? CreateScriptBridge());
        services.AddSingleton(commandDiscovery ?? Mock.Of<ICommandDiscovery>());
        services.AddSingleton(commandRunner ?? Mock.Of<ICommandRunner>());
        services.AddSingleton(ironPythonBridge ?? Mock.Of<IIronPythonBridge>());
        services.AddSingleton(pythonBridge ?? CreatePythonBridge());
        services.AddExecutionServices();
        return services.BuildServiceProvider();
    }

    public static IPythonBridge CreatePythonBridge() => new InlinePythonBridge();

    public static PythonInitializer CreatePythonInitializer(
        PixiEnvironmentProvider? pixi = null,
        UvEnvironmentProvider? uv = null,
        PipEnvironmentProvider? pip = null,
        IPythonBridge? bridge = null)
    {
        return new PythonInitializer(
            pixi ?? new PixiEnvironmentProvider(NullLogger<PixiEnvironmentProvider>.Instance),
            uv ?? new UvEnvironmentProvider(NullLogger<UvEnvironmentProvider>.Instance),
            pip ?? new PipEnvironmentProvider(NullLogger<PipEnvironmentProvider>.Instance),
            bridge ?? CreatePythonBridge(),
            NullLogger<PythonInitializer>.Instance,
            new DebugEndpoints());
    }

    private static readonly Lazy<Task<PythonInitializer>> PixiPython = new(InitializePixiPythonAsync);

    /// <summary>One pixi initializer per process, like the DI singleton.</summary>
    public static Task<PythonInitializer> EnsurePixiPythonInitializedAsync()
    {
        PythonEmbedded.Configure(HostApp.Revit);
        return PixiPython.Value;
    }

    private static async Task<PythonInitializer> InitializePixiPythonAsync()
    {
        await PixiInstaller.SetupPixiAsync(NullLogger.Instance);

        var pixi = new PixiEnvironmentProvider(NullLogger<PixiEnvironmentProvider>.Instance);
        if (!pixi.IsEnvironmentReady())
            await pixi.SetupEnvironmentAsync();

        var initializer = CreatePythonInitializer(pixi: pixi);
        await initializer.InitializeAsync();
        EnsureDevtoolNamespace(initializer);
        return initializer;
    }

    /// <summary>
    /// Headless tests use SetupRevit.py which may fail before sys.__devtool__ is created when Revit API DLLs are absent.
    /// </summary>
    public static void EnsureDevtoolNamespace(PythonInitializer initializer)
    {
        if (!PythonEngine.IsInitialized || initializer.GlobalScope is null)
            return;

        using (Py.GIL())
        {
            initializer.GlobalScope.Exec("""
                import sys
                if not hasattr(sys, '__devtool__'):
                    setattr(sys, '__devtool__', {})
                """);
        }
    }

    public static FakeFileWatcherService CreateFileWatcher() => new();

    private sealed class InlinePythonBridge : IPythonBridge
    {
        public string ProgramName => "DevTools.Execution.Tests";

        public void SetupBuiltins(dynamic builtins, PyModule globalScope)
        {
        }
    }

    public static ExecutionNode CreateExecutableNode(
        string id,
        IExecutionStrategy? strategy = null,
        ExecutionMode mode = ExecutionMode.CSharp)
    {
        return new ExecutionNode
        {
            Id = id,
            Name = id,
            ExecutablePath = id,
            SourceFilePath = id,
            ContainerMode = ContainerMode.Script,
            ExecutionMode = mode,
            NodeType = NodeType.Executable,
            ExecutionStrategy = strategy ?? new StubExecutionStrategy(),
        };
    }

    public static ExecutionNodeRoot CreateScriptRoot(string rootPath, params ExecutionNodeBase[] children)
    {
        var root = new ExecutionNodeRoot
        {
            Id = $"root://{rootPath}",
            Name = Path.GetFileName(rootPath),
            RootPath = rootPath,
            ContainerMode = ContainerMode.Script,
            NodeType = NodeType.Container,
            IsExpanded = true,
        };

        foreach (var child in children)
            root.Children.Add(child);

        return root;
    }

    private sealed class InlineHostContextExecutor : IHostContextExecutor
    {
        public Task<T> ExecuteAsync<T>(Func<T> handler, CancellationToken token = default) =>
            Task.FromResult(handler());

        public Task ExecuteAsync(Action action, CancellationToken token = default)
        {
            action();
            return Task.CompletedTask;
        }
    }

    private sealed class InlineCompiledScriptBridge(string commandTypeName) : ICompiledScriptBridge
    {
        public IEnumerable<Assembly> GetParentBindings() => [];

        public Type? TryFindCommandType(Assembly assembly) =>
            assembly.GetTypes().FirstOrDefault(t => t.Name == commandTypeName);

        public string RewriteHostReference(string reference) => reference;
    }

    private sealed class FakeHostAppInfo(HostApp host, string versionNumber) : IHostAppInfo
    {
        public HostApp Host => host;
        public string VersionNumber => versionNumber;
        public string? VersionBuild => null;
        public int ProcessId => Environment.ProcessId;
    }

    private sealed class StubExecutionStrategy : IExecutionStrategy
    {
        public Task<ExecutionResult> ExecuteAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
            progress?.Report("stub");
            return Task.FromResult(ExecutionResult.Succeeded("ok", 1));
        }
    }

    public sealed class FakeFileWatcherService : IFileWatcherService
    {
        public event EventHandler<FileChangedEventArgs>? FileChanged;

        public HashSet<string> Watched { get; } = new(StringComparer.OrdinalIgnoreCase);

        public void Watch(string path, IEnumerable<string> patterns) => Watched.Add(path);

        public void Unwatch(string path) => Watched.Remove(path);

        public void UnwatchAll() => Watched.Clear();

        public void Raise(FileChangedEventArgs args) => FileChanged?.Invoke(this, args);

        public void Dispose()
        {
        }
    }
}

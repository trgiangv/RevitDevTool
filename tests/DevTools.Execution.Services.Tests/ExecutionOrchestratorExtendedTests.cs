using DevTools.Execution.Abstractions;
using DevTools.Execution.Interfaces;
using DevTools.Execution.Models;
using DevTools.Execution.Services;
using DevTools.Settings;
using DevTools.Settings.Configs;
using DevTools.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Collections.Concurrent;

namespace DevTools.Execution.Tests;

[TestClass]
public sealed class ExecutionOrchestratorExtendedTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ExecuteAsync_ExecutableNode_RecordsProgressAndTelemetry()
    {
        var strategy = new Mock<IExecutionStrategy>();
        strategy
            .Setup(s => s.ExecuteAsync(It.IsAny<IProgress<string>>(), It.IsAny<CancellationToken>()))
            .Returns<IProgress<string>?, CancellationToken>((progress, _) =>
            {
                progress?.Report("running");
                return Task.FromResult(ExecutionResult.Succeeded("done", 10));
            });

        var node = ExecutionTestHelpers.CreateExecutableNode("exec://run", strategy.Object);
        var (telemetry, operation) = CreateTelemetry();
        using var orchestrator = CreateOrchestrator(telemetry: telemetry.Object);

        var progressMessages = new ConcurrentQueue<string>();
        orchestrator.ExecutionProgressChanged += (_, args) => progressMessages.Enqueue(args.Message);

        var result = await orchestrator.ExecuteAsync(node, TestContext.CancellationToken);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(node.IsLastExecuted);
        Assert.Contains("done", progressMessages);
        telemetry.Verify(t => t.StartOperation(TelemetryKeys.Operation.Execution, "CSharp"), Times.Once);
        operation.Verify(o => o.Complete(), Times.Once);
    }

    [TestMethod]
    public async Task ExecuteAsync_MarksClickedNodeOnlyWhileRunningAndAfterFailure()
    {
        var passing = new Mock<IExecutionStrategy>();
        passing
            .Setup(s => s.ExecuteAsync(It.IsAny<IProgress<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ExecutionResult.Succeeded("ok", 1));
        var first = ExecutionTestHelpers.CreateExecutableNode("exec://first", passing.Object);

        ExecutionNodeBase? second = null;
        var markedWhileRunning = false;
        var firstMarkedWhileRunning = true;
        var failing = new Mock<IExecutionStrategy>();
        failing
            .Setup(s => s.ExecuteAsync(It.IsAny<IProgress<string>>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                markedWhileRunning = second!.IsLastExecuted;
                firstMarkedWhileRunning = first.IsLastExecuted;
                throw new InvalidOperationException("boom");
            });
        second = ExecutionTestHelpers.CreateExecutableNode("exec://second", failing.Object);

        var directory = ExecutionTestHelpers.CreateTempDirectory("orchestrator-last-executed");
        var provider = CreateScriptProvider(directory);
        provider
            .Setup(p => p.DiscoverAsync(directory, It.IsAny<CancellationToken>()))
            .ReturnsAsync([ExecutionTestHelpers.CreateScriptRoot(directory, first, second)]);
        using var orchestrator = CreateOrchestrator(providers: [provider.Object], telemetry: new NoOpTelemetry());

        try
        {
            await orchestrator.LoadFromPathAsync(directory, TestContext.CancellationToken);
            await orchestrator.ExecuteAsync(first, TestContext.CancellationToken);
            var result = await orchestrator.ExecuteAsync(second, TestContext.CancellationToken);

            Assert.IsFalse(result.Success);
            Assert.IsTrue(markedWhileRunning);
            Assert.IsFalse(firstMarkedWhileRunning);
            Assert.IsTrue(second.IsLastExecuted);
            Assert.IsFalse(first.IsLastExecuted);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task ExecuteAsync_NonExecutable_ReturnsSkipped()
    {
        var container = new ExecutionNodeIntermediate
        {
            Id = "container://x",
            Name = "x",
            FullPath = "x",
            NodeType = NodeType.Container,
        };

        using var orchestrator = CreateOrchestrator();
        var result = await orchestrator.ExecuteAsync(container, TestContext.CancellationToken);

        Assert.IsFalse(result.Success);
        Assert.AreEqual("Node is not executable.", result.Message);
    }

    [TestMethod]
    public async Task ExecuteAsync_FailedResult_RecordsFailedTelemetry()
    {
        var strategy = new Mock<IExecutionStrategy>();
        strategy
            .Setup(s => s.ExecuteAsync(It.IsAny<IProgress<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ExecutionResult.Failed("boom"));

        var (telemetry, operation) = CreateTelemetry();
        var node = ExecutionTestHelpers.CreateExecutableNode("exec://fail", strategy.Object);
        using var orchestrator = CreateOrchestrator(telemetry: telemetry.Object);

        var result = await orchestrator.ExecuteAsync(node, TestContext.CancellationToken);

        Assert.IsFalse(result.Success);
        operation.Verify(o => o.Fail(null), Times.Once);
    }

    [TestMethod]
    public async Task ReloadAsync_RefreshesDiscoveredRoots()
    {
        var directory = ExecutionTestHelpers.CreateTempDirectory("orchestrator-reload");
        var provider = new Mock<IExecutionProvider>();
        provider.SetupGet(p => p.Name).Returns("Script");
        provider.SetupGet(p => p.Priority).Returns(100);
        provider.Setup(p => p.CanHandle(directory)).Returns(true);
        provider.Setup(p => p.ValidatePath(directory)).Returns(true);
        provider.Setup(p => p.GetWatchPatterns()).Returns(["*script.csx"]);
        provider
            .SetupSequence(p => p.DiscoverAsync(directory, It.IsAny<CancellationToken>()))
            .ReturnsAsync([ExecutionTestHelpers.CreateScriptRoot(directory, ExecutionTestHelpers.CreateExecutableNode("exec://first"))])
            .ReturnsAsync([ExecutionTestHelpers.CreateScriptRoot(directory, ExecutionTestHelpers.CreateExecutableNode("exec://second"))]);

        var fileWatcher = CreateFileWatcher();
        using var orchestrator = CreateOrchestrator(
            providers: [provider.Object],
            keyedProviders: [(ContainerMode.Script, provider.Object)],
            fileWatcher: fileWatcher.Object);

        try
        {
            await orchestrator.LoadFromPathAsync(directory, TestContext.CancellationToken);
            await orchestrator.ReloadAsync(TestContext.CancellationToken);

            var root = Assert.IsInstanceOfType<ExecutionNodeRoot>(orchestrator.TreeRoot.Single());
            Assert.AreEqual("exec://second", Assert.IsInstanceOfType<ExecutionNode>(root.Children.Single()).Id);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task LoadSavedPathsAsync_InvalidPath_DropsItFromSettings()
    {
        var config = new ExecutionConfig { ScriptFolderPaths = ["   ", "missing-path"], DotnetAssemblyPaths = ["missing.dll"] };
        using var orchestrator = CreateOrchestrator(config: config);

        await orchestrator.LoadSavedPathsAsync(TestContext.CancellationToken);

        Assert.IsEmpty(config.ScriptFolderPaths);
        Assert.IsEmpty(config.DotnetAssemblyPaths);
    }

    [TestMethod]
    public async Task LoadSavedPathsAsync_SecondCall_DoesNotLoadAgain()
    {
        var directory = ExecutionTestHelpers.CreateTempDirectory("orchestrator-saved");
        var provider = CreateScriptProvider(directory);
        var config = new ExecutionConfig { ScriptFolderPaths = [directory] };
        using var orchestrator = CreateOrchestrator(providers: [provider.Object], config: config);

        try
        {
            await orchestrator.LoadSavedPathsAsync(TestContext.CancellationToken);
            await orchestrator.LoadSavedPathsAsync(TestContext.CancellationToken);

            provider.Verify(p => p.DiscoverAsync(directory, It.IsAny<CancellationToken>()), Times.Once);
            Assert.AreSequenceEqual(new[] { directory }, config.ScriptFolderPaths);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task LoadFromPathAsync_SavesRootPathOnce()
    {
        var directory = ExecutionTestHelpers.CreateTempDirectory("orchestrator-save");
        var provider = CreateScriptProvider(directory);
        var config = new ExecutionConfig();
        using var orchestrator = CreateOrchestrator(providers: [provider.Object], config: config);

        try
        {
            await orchestrator.LoadFromPathAsync(directory, TestContext.CancellationToken);
            await orchestrator.LoadFromPathAsync(directory, TestContext.CancellationToken);

            Assert.AreSequenceEqual(new[] { directory }, config.ScriptFolderPaths);
            provider.Verify(p => p.DiscoverAsync(directory, It.IsAny<CancellationToken>()), Times.Once);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task PathChanges_WriteSettingsImmediately()
    {
        var directory = ExecutionTestHelpers.CreateTempDirectory("orchestrator-persist");
        var provider = CreateScriptProvider(directory);
        var settings = new Mock<ISettingsService>();
        settings.SetupGet(s => s.ExecutionConfig).Returns(new ExecutionConfig());
        using var orchestrator = CreateOrchestrator(providers: [provider.Object], settings: settings.Object);

        try
        {
            await orchestrator.LoadFromPathAsync(directory, TestContext.CancellationToken);
            await orchestrator.LoadFromPathAsync(directory, TestContext.CancellationToken);
            settings.Verify(s => s.SaveSettings(), Times.Once);

            orchestrator.RemoveNode(orchestrator.FindRoot(directory)!);
            settings.Verify(s => s.SaveSettings(), Times.Exactly(2));

            orchestrator.ClearAll();
            settings.Verify(s => s.SaveSettings(), Times.Exactly(3));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task FindRoot_ReturnsExactRootOrScriptRootThatContainsPath()
    {
        var directory = ExecutionTestHelpers.CreateTempDirectory("orchestrator-find");
        var provider = CreateScriptProvider(directory);
        using var orchestrator = CreateOrchestrator(providers: [provider.Object]);

        try
        {
            await orchestrator.LoadFromPathAsync(directory, TestContext.CancellationToken);

            Assert.AreEqual(directory, orchestrator.FindRoot(directory)?.RootPath);
            Assert.AreEqual(directory, orchestrator.FindRoot(Path.Combine(directory, "sub"))?.RootPath);
            Assert.IsNull(orchestrator.FindRoot(Path.Combine(directory, "bin", "Commands.dll")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task RemoveNodeAndClearAll_DropSavedPaths()
    {
        var directory = ExecutionTestHelpers.CreateTempDirectory("orchestrator-forget");
        var provider = CreateScriptProvider(directory);
        var config = new ExecutionConfig { DotnetAssemblyPaths = ["other.dll"] };
        using var orchestrator = CreateOrchestrator(providers: [provider.Object], config: config);

        try
        {
            await orchestrator.LoadFromPathAsync(directory, TestContext.CancellationToken);
            orchestrator.RemoveNode(orchestrator.FindRoot(directory)!);
            Assert.IsEmpty(config.ScriptFolderPaths);

            orchestrator.ClearAll();
            Assert.IsEmpty(config.DotnetAssemblyPaths);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task ReloadRootAsync_ReturnsReloadedRoot()
    {
        var directory = ExecutionTestHelpers.CreateTempDirectory("orchestrator-reload-root");
        var provider = CreateScriptProvider(directory);
        provider
            .SetupSequence(p => p.DiscoverAsync(directory, It.IsAny<CancellationToken>()))
            .ReturnsAsync([ExecutionTestHelpers.CreateScriptRoot(directory, ExecutionTestHelpers.CreateExecutableNode("exec://first"))])
            .ReturnsAsync([ExecutionTestHelpers.CreateScriptRoot(directory, ExecutionTestHelpers.CreateExecutableNode("exec://second"))]);
        using var orchestrator = CreateOrchestrator(
            providers: [provider.Object],
            keyedProviders: [(ContainerMode.Script, provider.Object)]);

        try
        {
            await orchestrator.LoadFromPathAsync(directory, TestContext.CancellationToken);
            var reloaded = await orchestrator.ReloadRootAsync(orchestrator.FindRoot(directory)!, TestContext.CancellationToken);

            Assert.IsNotNull(reloaded);
            Assert.AreEqual("exec://second", reloaded.Children.Single().Id);
            Assert.AreSame(reloaded, orchestrator.TreeRoot.Single());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static Mock<IExecutionProvider> CreateScriptProvider(string directory)
    {
        var provider = new Mock<IExecutionProvider>();
        provider.SetupGet(p => p.Priority).Returns(100);
        provider.Setup(p => p.CanHandle(directory)).Returns(true);
        provider.Setup(p => p.ValidatePath(directory)).Returns(true);
        provider.Setup(p => p.GetWatchPatterns()).Returns(["*script.csx"]);
        provider
            .Setup(p => p.DiscoverAsync(directory, It.IsAny<CancellationToken>()))
            .ReturnsAsync([ExecutionTestHelpers.CreateScriptRoot(directory, ExecutionTestHelpers.CreateExecutableNode("exec://one"))]);
        return provider;
    }

    [TestMethod]
    public async Task RemoveNodeAndClearAll_UpdateTree()
    {
        var directory = ExecutionTestHelpers.CreateTempDirectory("orchestrator-remove");
        var provider = new Mock<IExecutionProvider>();
        provider.SetupGet(p => p.Priority).Returns(100);
        provider.Setup(p => p.CanHandle(directory)).Returns(true);
        provider.Setup(p => p.ValidatePath(directory)).Returns(true);
        provider.Setup(p => p.GetWatchPatterns()).Returns(["*script.csx"]);
        provider
            .Setup(p => p.DiscoverAsync(directory, It.IsAny<CancellationToken>()))
            .ReturnsAsync([ExecutionTestHelpers.CreateScriptRoot(directory, ExecutionTestHelpers.CreateExecutableNode("exec://one"))]);

        var fileWatcher = CreateFileWatcher();
        using var orchestrator = CreateOrchestrator(
            providers: [provider.Object],
            fileWatcher: fileWatcher.Object);

        await orchestrator.LoadFromPathAsync(directory, TestContext.CancellationToken);
        var loadedRoot = Assert.IsInstanceOfType<ExecutionNodeRoot>(orchestrator.TreeRoot.Single());
        var next = orchestrator.RemoveNode(loadedRoot);

        Assert.IsNull(next);
        Assert.IsEmpty(orchestrator.TreeRoot);
        fileWatcher.Verify(w => w.Unwatch(directory), Times.AtLeastOnce);

        orchestrator.ClearAll();
        fileWatcher.Verify(w => w.UnwatchAll(), Times.AtLeastOnce);

        Directory.Delete(directory, recursive: true);
    }

    private static ExecutionOrchestrator CreateOrchestrator(
        IReadOnlyList<IExecutionProvider>? providers = null,
        IReadOnlyList<(ContainerMode Mode, IExecutionProvider Provider)>? keyedProviders = null,
        IFileWatcherService? fileWatcher = null,
        ITelemetry? telemetry = null,
        ExecutionConfig? config = null,
        ISettingsService? settings = null)
    {
        var services = new ServiceCollection();
        foreach (var provider in providers ?? [])
            services.AddSingleton(provider);

        foreach (var (mode, provider) in keyedProviders ?? [])
            services.AddKeyedSingleton(mode, provider);

        services.AddSingleton<ITreeStateManager, TreeStateManager>();
        services.AddSingleton(fileWatcher ?? CreateFileWatcher().Object);
        services.AddSingleton(telemetry ?? Mock.Of<ITelemetry>());

        var built = services.BuildServiceProvider();
        return new ExecutionOrchestrator(
            built,
            built.GetRequiredService<ITreeStateManager>(),
            built.GetRequiredService<IFileWatcherService>(),
            settings ?? ExecutionTestHelpers.CreateSettings(config),
            built.GetRequiredService<ITelemetry>(),
            NullLogger<ExecutionOrchestrator>.Instance);
    }

    private static (Mock<ITelemetry> Telemetry, Mock<ITelemetryOperation> Operation) CreateTelemetry()
    {
        var operation = new Mock<ITelemetryOperation>();
        var telemetry = new Mock<ITelemetry>();
        telemetry
            .Setup(t => t.StartOperation(It.IsAny<string>(), It.IsAny<string>()))
            .Returns(operation.Object);
        return (telemetry, operation);
    }

    private static Mock<IFileWatcherService> CreateFileWatcher()
    {
        var watcher = new Mock<IFileWatcherService>();
        watcher.Setup(w => w.Watch(It.IsAny<string>(), It.IsAny<IEnumerable<string>>()));
        watcher.Setup(w => w.Unwatch(It.IsAny<string>()));
        watcher.Setup(w => w.UnwatchAll());
        return watcher;
    }
}

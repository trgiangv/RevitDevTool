using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Abstractions.Runtime;
using DevTools.Testing.Host.Loading;
using DevTools.Testing.Host.Loading.Generation;
using DevTools.Testing.Host.Runtime;

namespace DevTools.Testing.Host.Tests.Loading;

[TestClass]
public sealed class TestingGenerationStoreTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Build_uses_a_deterministic_content_generation_id()
    {
        using var workspace = new GenerationWorkspace();
        var assembly = workspace.CopyManaged("sample.dll");
        var text = workspace.Write("content/readme.txt", "same");
        var plan = workspace.Plan(assembly, [
            (text, @"content\readme.txt"),
            (assembly, "sample.dll"),
        ]);

        var first = workspace.Store.Build(new FixedPolicy(plan), assembly);
        var second = new TestingGenerationStore(workspace.GenerationsRoot)
            .Build(new FixedPolicy(plan with { Files = plan.Files.Reverse().ToList() }), assembly);

        Assert.AreEqual(first.GenerationId, second.GenerationId);
    }

    [TestMethod]
    public void Unchanged_output_reads_no_content()
    {
        using var workspace = new GenerationWorkspace();
        var assembly = workspace.CopyManaged("sample.dll");
        var policy = new FixedPolicy(workspace.Plan(assembly, [(assembly, "sample.dll")]));
        var first = workspace.Store.Build(policy, assembly);
        var copies = 0;
        workspace.Store.AfterFileCopied = _ => copies++;

        var second = workspace.Store.Build(policy, assembly);

        Assert.AreSame(first, second);
        Assert.AreEqual(0, copies);
    }

    [TestMethod]
    public void Changed_output_publishes_new_generation()
    {
        using var workspace = new GenerationWorkspace();
        var assembly = workspace.CopyManaged("sample.dll");
        var text = workspace.Write("content/readme.txt", "v1");
        var policy = new FixedPolicy(workspace.Plan(assembly, [(assembly, "sample.dll"), (text, @"content\readme.txt")]));
        var first = workspace.Store.Build(policy, assembly);

        File.WriteAllText(text, "v22");
        var second = workspace.Store.Build(policy, assembly);

        Assert.AreNotEqual(first.GenerationId, second.GenerationId);
        Assert.AreEqual("v22", File.ReadAllText(Path.Combine(second.ShadowDirectory, "content", "readme.txt")));
    }

    [TestMethod]
    public void Missing_shadow_is_rebuilt()
    {
        using var workspace = new GenerationWorkspace();
        var assembly = workspace.CopyManaged("sample.dll");
        var policy = new FixedPolicy(workspace.Plan(assembly, [(assembly, "sample.dll")]));
        var first = workspace.Store.Build(policy, assembly);
        Directory.Delete(first.ShadowDirectory, recursive: true);

        var second = workspace.Store.Build(policy, assembly);

        Assert.AreEqual(first.GenerationId, second.GenerationId);
        Assert.IsTrue(File.Exists(second.ShadowAssemblyPath));
    }

    [TestMethod]
    public void Build_retries_when_a_source_changes_during_publish()
    {
        using var workspace = new GenerationWorkspace();
        var assembly = workspace.CopyManaged("sample.dll");
        var changing = workspace.Write("content/changing.txt", "before");
        var plan = workspace.Plan(assembly, [
            (assembly, "sample.dll"),
            (changing, @"content\changing.txt"),
        ]);
        var changed = false;
        workspace.Store.AfterFileCopied = source =>
        {
            if (!changed && string.Equals(source, changing, StringComparison.OrdinalIgnoreCase))
            {
                File.WriteAllText(changing, "after");
                changed = true;
            }
        };

        var manifest = workspace.Store.Build(new FixedPolicy(plan), assembly);

        Assert.IsTrue(changed);
        Assert.AreEqual("after", File.ReadAllText(Path.Combine(manifest.ShadowDirectory, "content", "changing.txt")));
    }

    [TestMethod]
    public void Concurrent_builds_publish_one_generation()
    {
        using var workspace = new GenerationWorkspace();
        var assembly = workspace.CopyManaged("sample.dll");
        var extra = workspace.Write("content/data.bin", "data");
        var plan = workspace.Plan(assembly, [
            (assembly, "sample.dll"),
            (extra, @"content\data.bin"),
        ]);

        var manifests = Enumerable.Range(0, 8)
            .AsParallel()
            .Select(_ => workspace.Store.Build(new FixedPolicy(plan), assembly))
            .ToList();

        var manifest = Assert.ContainsSingle(manifests.DistinctBy(item => item.GenerationId));
        Assert.IsTrue(File.Exists(Path.Combine(manifest.ShadowDirectory, "content", "data.bin")));
        Assert.IsFalse(Directory.EnumerateDirectories(Path.GetDirectoryName(manifest.ShadowDirectory)!)
            .Any(path => Path.GetFileName(path).StartsWith(".staging.", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Generations_live_in_a_process_folder()
    {
        using var workspace = new GenerationWorkspace();
        var assembly = workspace.CopyManaged("sample.dll");
        var manifest = workspace.Store.Build(new FixedPolicy(workspace.Plan(assembly, [(assembly, "sample.dll")])), assembly);
        var processFolder = Path.GetDirectoryName(manifest.ShadowDirectory)!;

        Assert.AreEqual(workspace.GenerationsRoot, Path.GetDirectoryName(processFolder));
        StringAssert.StartsWith(Path.GetFileName(processFolder), Environment.ProcessId + "-");
    }

    [TestMethod]
    public void Dispose_removes_the_process_folder()
    {
        using var workspace = new GenerationWorkspace();
        var assembly = workspace.CopyManaged("sample.dll");
        var store = new TestingGenerationStore(workspace.GenerationsRoot);
        var manifest = store.Build(new FixedPolicy(workspace.Plan(assembly, [(assembly, "sample.dll")])), assembly);

        store.Dispose();

        Assert.IsFalse(Directory.Exists(Path.GetDirectoryName(manifest.ShadowDirectory)));
    }

    [TestMethod]
    public void Start_removes_only_ended_process_folders()
    {
        using var workspace = new GenerationWorkspace();
        using var other = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c ping -n 30 127.0.0.1 >nul")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        })!;
        try
        {
            var ended = Folder(int.MaxValue - 3, 1);
            var reusedId = Folder(Environment.ProcessId, 1);
            var live = Folder(other.Id, other.StartTime.ToUniversalTime().Ticks);
            var unrelated = Path.Combine(workspace.GenerationsRoot, "not-a-process");
            foreach (var folder in new[] { ended, reusedId, live, unrelated })
                Directory.CreateDirectory(Path.Combine(folder, "gen"));

            _ = new TestingGenerationStore(workspace.GenerationsRoot);

            Assert.IsFalse(Directory.Exists(ended));
            Assert.IsFalse(Directory.Exists(reusedId));
            Assert.IsTrue(Directory.Exists(live));
            Assert.IsTrue(Directory.Exists(unrelated));
        }
        finally
        {
            other.Kill(entireProcessTree: true);
        }

        string Folder(int processId, long startTicks) =>
            Path.Combine(workspace.GenerationsRoot, ProcessFolders.Name(processId, startTicks));
    }

    [TestMethod]
    public void Start_removes_ended_sessions()
    {
        using var workspace = new GenerationWorkspace();
        var ended = Session(workspace, ProcessFolders.Name(int.MaxValue - 3, 1));
        File.WriteAllText(Path.Combine(ended, "host.dwg"), "x");
        var live = Session(workspace, ProcessFolders.Current);
        var shared = Session(workspace, ProcessFolders.Name(int.MaxValue - 3, 1));
        Directory.CreateDirectory(Path.Combine(shared, "DevTools.NUnit", ProcessFolders.Current));
        var unowned = Directory.CreateDirectory(Path.Combine(workspace.Root, Guid.NewGuid().ToString("D"))).FullName;
        var unrelated = Directory.CreateDirectory(
            Path.Combine(workspace.Root, "project", "DevTools.MSTest", ProcessFolders.Name(int.MaxValue - 3, 1))).FullName;

        _ = new TestingGenerationStore(SessionRoot(workspace));

        Assert.IsFalse(Directory.Exists(ended));
        Assert.IsTrue(Directory.Exists(live));
        Assert.IsTrue(Directory.Exists(shared));
        Assert.IsTrue(Directory.Exists(unowned));
        Assert.IsTrue(Directory.Exists(unrelated));
    }

    [TestMethod]
    public void Session_cleanup_keeps_link_targets()
    {
        using var workspace = new GenerationWorkspace();
        var kept = workspace.Write(Path.Combine("target", "model.rvt"), "keep");
        var ended = Session(workspace, ProcessFolders.Name(int.MaxValue - 3, 1));
        using (var link = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                   "cmd.exe", $"/c mklink /J \"{Path.Combine(ended, "link")}\" \"{Path.GetDirectoryName(kept)}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        })!)
        {
            link.WaitForExit();
            Assert.AreEqual(0, link.ExitCode);
        }

        _ = new TestingGenerationStore(SessionRoot(workspace));

        Assert.IsFalse(Directory.Exists(ended));
        Assert.AreEqual("keep", File.ReadAllText(kept));
    }

    [TestMethod]
    public void Plain_temp_keeps_session_folders()
    {
        using var workspace = new GenerationWorkspace();
        var ended = Session(workspace, ProcessFolders.Name(int.MaxValue - 3, 1));

        _ = new TestingGenerationStore(Path.Combine(workspace.Root, "DevTools.MSTest"));

        Assert.IsTrue(Directory.Exists(ended));
    }

    private static string SessionRoot(GenerationWorkspace workspace) =>
        Path.Combine(workspace.Root, Guid.NewGuid().ToString("D"), "DevTools.MSTest");

    private static string Session(GenerationWorkspace workspace, string processFolder)
    {
        var root = SessionRoot(workspace);
        Directory.CreateDirectory(Path.Combine(root, processFolder, "gen"));
        return Path.GetDirectoryName(root)!;
    }

    [TestMethod]
    public void CopyDirectory_publishes_nested_files_when_move_is_unavailable()
    {
        using var workspace = new GenerationWorkspace();
        var staging = Path.Combine(workspace.GenerationsRoot, ".staging.copy");
        var shadow = Path.Combine(workspace.GenerationsRoot, "copied");
        Directory.CreateDirectory(Path.Combine(staging, "nested"));
        Directory.CreateDirectory(Path.Combine(staging, "empty"));
        File.WriteAllText(Path.Combine(staging, "nested", "payload.txt"), "ok");

        TestingGenerationPublisher.CopyDirectory(staging, shadow);

        Assert.AreEqual("ok", File.ReadAllText(Path.Combine(shadow, "nested", "payload.txt")));
        Assert.IsTrue(Directory.Exists(Path.Combine(shadow, "empty")));
    }

    [TestMethod]
    public void Publish_copies_when_directory_move_fails()
    {
        using var workspace = new GenerationWorkspace();
        var staging = Path.Combine(workspace.GenerationsRoot, ".staging.move-fail");
        var shadow = Path.Combine(workspace.GenerationsRoot, "copied-from-lock");
        Directory.CreateDirectory(staging);
        var payload = Path.Combine(staging, "payload.txt");
        File.WriteAllText(payload, "ok");

        using (var stream = new FileStream(payload, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            TestingGenerationPublisher.Publish(staging, shadow);
            GC.KeepAlive(stream);
        }

        Assert.IsTrue(Directory.Exists(shadow));
        Assert.AreEqual("ok", File.ReadAllText(Path.Combine(shadow, "payload.txt")));
    }

    [TestMethod]
    public void Build_publishes_every_plan_file_and_indexes_only_managed_identities()
    {
        using var workspace = new GenerationWorkspace();
        var managed = workspace.CopyManaged("provider/module.dll");
        var native = workspace.Write("native/asset.bin", "native");
        var symbols = workspace.Write("symbols/debug.bin", "symbols");
        var other = workspace.Write("data/config.bin", "other");
        var plan = workspace.Plan(managed, [
            (managed, @"provider\module.dll"),
            (native, @"native\asset.bin"),
            (symbols, @"symbols\debug.bin"),
            (other, @"data\config.bin"),
        ]);

        var manifest = workspace.Store.Build(new FixedPolicy(plan), managed);

        Assert.ContainsSingle(manifest.ManagedAssemblies);
        Assert.IsTrue(File.Exists(Path.Combine(manifest.ShadowDirectory, "provider", "module.dll")));
        Assert.IsTrue(File.Exists(Path.Combine(manifest.ShadowDirectory, "native", "asset.bin")));
        Assert.IsTrue(File.Exists(Path.Combine(manifest.ShadowDirectory, "symbols", "debug.bin")));
        Assert.IsTrue(File.Exists(Path.Combine(manifest.ShadowDirectory, "data", "config.bin")));
    }

    [TestMethod]
    public void Runtime_manager_retires_an_obsolete_session_after_the_current_generation_changes()
    {
        using var workspace = new GenerationWorkspace();
        var first = workspace.CopyManaged("first.dll");
        var second = workspace.CopyManaged("second.dll");
        var policy = new MappingPolicy(first, workspace.Plan(first, [(first, "first.dll")]),
            second, workspace.Plan(second, [(second, "second.dll")]));
        var factory = new RecordingSessionFactory();
        using var manager = new TestingRuntimeSessionManager(workspace.Store, policy, factory);

        manager.Run(Request(first), NullTestEventSink.Instance, TestContext.CancellationToken);
        manager.Run(Request(second), NullTestEventSink.Instance, TestContext.CancellationToken);

        Assert.IsTrue(factory.Sessions.Single(session => session.GenerationId != manager.CurrentGenerationId).Disposed);
        Assert.AreEqual(0, manager.RetainedGenerationCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Failed_session_is_retired(bool argumentFailure)
    {
        using var workspace = new GenerationWorkspace();
        var assembly = workspace.CopyManaged("sample.dll");
        var policy = new FixedPolicy(workspace.Plan(assembly, [(assembly, "sample.dll")]));
        var factory = new RecordingSessionFactory
        {
            RunFailure = argumentFailure ? new ArgumentException("bad filter") : new InvalidOperationException("crashed"),
        };
        using var manager = new TestingRuntimeSessionManager(workspace.Store, policy, factory);

        Assert.Throws<Exception>(() => manager.Run(Request(assembly), NullTestEventSink.Instance, TestContext.CancellationToken));
        factory.RunFailure = null;
        manager.Run(Request(assembly), NullTestEventSink.Instance, TestContext.CancellationToken);

        Assert.HasCount(argumentFailure ? 1 : 2, factory.Sessions);
        Assert.AreNotEqual(argumentFailure, factory.Sessions[0].Disposed);
    }

    [TestMethod]
    public async Task Run_token_reaches_the_active_session()
    {
        using var workspace = new GenerationWorkspace();
        var assembly = workspace.CopyManaged("sample.dll");
        var policy = new FixedPolicy(workspace.Plan(assembly, [(assembly, "sample.dll")]));
        var factory = new RecordingSessionFactory(blockRuns: true);
        using var manager = new TestingRuntimeSessionManager(workspace.Store, policy, factory);
        using var cancellation = new CancellationTokenSource();

        var run = Task.Run(() => manager.Run(Request(assembly), NullTestEventSink.Instance, cancellation.Token), TestContext.CancellationToken);
        Assert.IsTrue(factory.RunStarted.Wait(TimeSpan.FromSeconds(5), TestContext.CancellationToken));
        await cancellation.CancelAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);

        Assert.IsTrue(factory.Sessions.Single().Cancelled);
    }
    [TestMethod]
    public async Task Runtime_manager_dispose_cancels_and_waits_for_an_active_run_before_retiring_its_session()
    {
        using var workspace = new GenerationWorkspace();
        var assembly = workspace.CopyManaged("sample.dll");
        var policy = new FixedPolicy(workspace.Plan(assembly, [(assembly, "sample.dll")]));
        var factory = new RecordingSessionFactory(blockUntilReleasedAfterCancel: true, retainOnDispose: true);
        var manager = new TestingRuntimeSessionManager(workspace.Store, policy, factory);
        var request = Request(assembly);

        var run = Task.Run(() => manager.Run(request, NullTestEventSink.Instance), TestContext.CancellationToken);
        Assert.IsTrue(factory.RunStarted.Wait(TimeSpan.FromSeconds(5), TestContext.CancellationToken));
        var disposing = Task.Run(manager.Dispose, TestContext.CancellationToken);
        Assert.IsTrue(factory.CancelObserved.Wait(TimeSpan.FromSeconds(5), TestContext.CancellationToken));
        Assert.IsFalse(factory.Sessions.Single().Disposed);
        Assert.IsFalse(disposing.IsCompleted);

        factory.AllowRunToFinish.Set();
        await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);
        await disposing.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);

        Assert.IsTrue(factory.Sessions.Single().Disposed);
        Assert.AreEqual("generation.retained", Assert.ContainsSingle(manager.RetainedGenerationDiagnostics).Code);
    }

    [TestMethod]
    public async Task Dispose_abandons_a_run_between_turns()
    {
        using var workspace = new GenerationWorkspace();
        var assembly = workspace.CopyManaged("sample.dll");
        var policy = new FixedPolicy(workspace.Plan(assembly, [(assembly, "sample.dll")]));
        var factory = new RecordingSessionFactory(waitsForTurn: true);
        var manager = new TestingRuntimeSessionManager(workspace.Store, policy, factory);
        var run = manager.RunAsync(Request(assembly), NullTestEventSink.Instance, new QueuedTurns(), TestContext.CancellationToken);
        Assert.IsFalse(run.IsCompleted);

        await Task.Run(manager.Dispose, TestContext.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);

        await Assert.ThrowsAsync<OperationCanceledException>(() => run);
        Assert.IsTrue(factory.Sessions.Single().Disposed);
    }

    [TestMethod]
    public void Runtime_manager_exposes_provider_retained_generation_diagnostics()
    {
        using var workspace = new GenerationWorkspace();
        var first = workspace.CopyManaged("first.dll");
        var second = workspace.CopyManaged("second.dll");
        var policy = new MappingPolicy(first, workspace.Plan(first, [(first, "first.dll")]),
            second, workspace.Plan(second, [(second, "second.dll")]));
        var factory = new RecordingSessionFactory(retainOnDispose: true);
        using var manager = new TestingRuntimeSessionManager(workspace.Store, policy, factory);

        manager.Run(Request(first), NullTestEventSink.Instance, TestContext.CancellationToken);
        manager.Run(Request(second), NullTestEventSink.Instance, TestContext.CancellationToken);

        var diagnostic = Assert.ContainsSingle(manager.RetainedGenerationDiagnostics);
        Assert.AreEqual("generation.retained", diagnostic.Code);
    }

    private static TestRunRequest Request(string path) => new(
        Guid.NewGuid(), TestFrameworkId.NUnit, new TestAssemblyReference(path),
        TestSelection.All);

    private sealed class FixedPolicy(TestingGenerationPlan plan) : ITestingGenerationPolicy
    {
        public TestFrameworkId FrameworkId => plan.FrameworkId;

        public TestingGenerationPlan CreatePlan(string testAssemblyPath) => plan;
        public void ValidatePublished(TestingGenerationManifest manifest) { }
    }

    private sealed class MappingPolicy(string firstPath, TestingGenerationPlan first, string secondPath, TestingGenerationPlan second) : ITestingGenerationPolicy
    {
        public TestFrameworkId FrameworkId => first.FrameworkId;

        public TestingGenerationPlan CreatePlan(string testAssemblyPath)
        {
            if (string.Equals(Path.GetFullPath(testAssemblyPath), Path.GetFullPath(firstPath), StringComparison.OrdinalIgnoreCase))
                return first;
            if (string.Equals(Path.GetFullPath(testAssemblyPath), Path.GetFullPath(secondPath), StringComparison.OrdinalIgnoreCase))
                return second;
            throw new InvalidOperationException("Unexpected test assembly.");
        }
        public void ValidatePublished(TestingGenerationManifest manifest) { }
    }

    private sealed class RecordingSessionFactory(bool blockRuns = false, bool blockUntilReleasedAfterCancel = false, bool retainOnDispose = false, bool waitsForTurn = false) : ITestingRuntimeSessionFactory
    {
        public List<RecordingSession> Sessions { get; } = [];
        public ManualResetEventSlim RunStarted { get; } = new();
        public ManualResetEventSlim CancelObserved { get; } = new();
        public ManualResetEventSlim AllowRunToFinish { get; } = new();
        public Exception? RunFailure { get; set; }

        public ITestingRuntimeSession Create(TestingGenerationManifest generation)
        {
            var session = new RecordingSession(generation.GenerationId, blockRuns, blockUntilReleasedAfterCancel, retainOnDispose, RunStarted, CancelObserved, AllowRunToFinish, () => RunFailure, waitsForTurn);
            Sessions.Add(session);
            return session;
        }
    }

    private sealed class RecordingSession(string generationId, bool blockRuns, bool blockUntilReleasedAfterCancel, bool retainOnDispose, ManualResetEventSlim runStarted, ManualResetEventSlim cancelObserved, ManualResetEventSlim allowRunToFinish, Func<Exception?> runFailure, bool waitsForTurn) : ITestingRuntimeSession, ITestingRuntimeSessionRetirementDiagnostics
    {
        private readonly ManualResetEventSlim _cancelled = new();
        public string GenerationId { get; } = generationId;
        public bool Cancelled { get; private set; }
        public bool Disposed { get; private set; }
        public Task<TestRunResponse> RunAsync(TestRunRequest request, ITestEventSink eventSink, IHostTurns turns, CancellationToken cancellationToken)
        {
            if (waitsForTurn)
            {
                runStarted.Set();
                return new TaskCompletionSource<TestRunResponse>().Task;
            }

            using var onCancel = cancellationToken.Register(() =>
            {
                Cancelled = true;
                cancelObserved.Set();
                _cancelled.Set();
            });
            runStarted.Set();
            if (runFailure() is { } failure)
                throw failure;
            if (blockRuns)
                _cancelled.Wait(TimeSpan.FromSeconds(5));
            if (blockUntilReleasedAfterCancel)
            {
                _cancelled.Wait(TimeSpan.FromSeconds(5));
                allowRunToFinish.Wait(TimeSpan.FromSeconds(5));
            }
            return Task.FromResult(new TestRunResponse(request.RunId, request.FrameworkId, GenerationId, [], false, null, null));
        }
        public void Dispose() => Disposed = true;
        public TestingGenerationRetirementDiagnostic? GetRetirementDiagnostic() => retainOnDispose
            ? new TestingGenerationRetirementDiagnostic(GenerationId, "generation.retained", "retained by provider") : null;
    }

    private sealed class GenerationWorkspace : IDisposable
    {
        public GenerationWorkspace()
        {
            Root = Path.Combine(Path.GetTempPath(), "DevTools.Testing.Host.Tests", Guid.NewGuid().ToString("N"));
            GenerationsRoot = Path.Combine(Root, "generations");
            Directory.CreateDirectory(Root);
            Store = new TestingGenerationStore(GenerationsRoot);
        }
        public string Root { get; }
        public string GenerationsRoot { get; }
        public TestingGenerationStore Store { get; }
        public string CopyManaged(string relativePath)
        {
            var destination = Path.Combine(Root, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(typeof(TestingGenerationStoreTests).Assembly.Location, destination, true);
            return destination;
        }
        public string Write(string relativePath, string contents)
        {
            var destination = Path.Combine(Root, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.WriteAllText(destination, contents);
            return destination;
        }
        public TestingGenerationPlan Plan(string assembly, IReadOnlyList<(string SourcePath, string RelativePath)> files) =>
            new(TestFrameworkId.NUnit, assembly, files, files[0].RelativePath);
        public void Dispose()
        {
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
        }
    }
}

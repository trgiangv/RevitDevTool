using DevTools.FileMetadata.Core;
using DevTools.Hosting;
using DevTools.Mcp.Engine.Prompts;
using DevTools.Mcp.Engine.Tools;
using DevTools.Mcp.Server.Tests.Harness;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Moq;
using System.Diagnostics;
using System.IO.Pipelines;
using System.Text.Json;

namespace DevTools.Mcp.Server.Tests;

[TestClass]
public sealed class LocalToolsAndPromptsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReadFileInfoTool_ReadsSummaryAndHandlesErrors()
    {
        var path = Path.Combine(Path.GetTempPath(), $"mcp-read-{Guid.NewGuid():N}.rvt");
        await File.WriteAllTextAsync(path, "demo", TestContext.CancellationToken);

        var reader = new Mock<IFileReader>();
        reader.Setup(r => r.SupportedExtensions).Returns([".rvt"]);
        reader.Setup(r => r.Read(It.IsAny<FileInfoRequest>()))
            .Returns(new TestFileInfoResult { HostApplication = HostApp.Revit, FilePath = path, FileName = Path.GetFileName(path) });

        var catalog = new Mock<IFileReaderCatalog>();
        catalog.Setup(c => c.GetReader(path)).Returns(reader.Object);
        catalog.Setup(c => c.FormatSupportedExtensions()).Returns(".rvt");

        var tool = ReadFileInfoTool.Create(catalog.Object);

        var summary = await McpToolInvoke.Invoke(tool, "read_file_info", new { filePath = path });
        Assert.AreEqual(path, JsonDocument.Parse(McpToolInvoke.Text(summary)).RootElement.GetProperty("filePath").GetString());

        var full = await McpToolInvoke.Invoke(tool, "read_file_info", new { filePath = path, detail = "full" });
        Assert.AreEqual(path, JsonDocument.Parse(McpToolInvoke.Text(full)).RootElement.GetProperty("filePath").GetString());

        var missing = await McpToolInvoke.Invoke(tool, "read_file_info", new { filePath = path + ".missing" });
        Assert.Contains("File not found", McpToolInvoke.Text(missing), StringComparison.Ordinal);

        var empty = await McpToolInvoke.Invoke(tool, "read_file_info", new { filePath = " " });
        Assert.Contains("filePath is required", McpToolInvoke.Text(empty), StringComparison.Ordinal);

        catalog.Setup(c => c.GetReader(It.IsAny<string>()))
            .Throws(new FileReadException(FileError.UnsupportedFormat, "bad"));
        var unsupported = await McpToolInvoke.Invoke(tool, "read_file_info", new { filePath = path });
        Assert.Contains("Unsupported file extension", McpToolInvoke.Text(unsupported), StringComparison.Ordinal);

        catalog.Setup(c => c.GetReader(It.IsAny<string>())).Throws(new InvalidOperationException("boom"));
        var failed = await McpToolInvoke.Invoke(tool, "read_file_info", new { filePath = path });
        Assert.Contains("Failed to read file", McpToolInvoke.Text(failed), StringComparison.Ordinal);

        try { File.Delete(path); } catch { /* ignored */ }
    }

    [TestMethod]
    public async Task LaunchHostTool_ValidatesInputAndLaunchesWhenSessionConnects()
    {
        var broker = new Mock<IHostSessions>();
        var session = new Mock<IHostSession>();
        broker.Setup(b => b.GetByProcessId(Environment.ProcessId)).Returns(session.Object);

        var launch = new Mock<IHostLaunchService>();
        launch.Setup(s => s.Start(It.IsAny<HostLaunchRequest>(), It.IsAny<CancellationToken>()))
            .Returns(new HostProcessStart(
                Process.GetCurrentProcess(),
                "2025",
                @"C:\Revit\Revit.exe",
                "fr-FR",
                ["/language", "FRA"],
                null));

        var tool = LaunchHostTool.Create(broker.Object, launch.Object);

        var missing = await McpToolInvoke.Invoke(tool, "launch_host", new { });
        Assert.Contains("hostApp is required", McpToolInvoke.Text(missing), StringComparison.Ordinal);

        launch.Setup(s => s.Start(It.IsAny<HostLaunchRequest>(), It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("already running"));
        var startError = await McpToolInvoke.Invoke(tool, "launch_host", new { hostApp = "Revit" });
        Assert.Contains("already running", McpToolInvoke.Text(startError), StringComparison.Ordinal);

        launch.Setup(s => s.Start(It.IsAny<HostLaunchRequest>(), It.IsAny<CancellationToken>()))
            .Returns(new HostProcessStart(
                Process.GetCurrentProcess(),
                "2025",
                @"C:\Revit\Revit.exe",
                "fr-FR",
                ["/language", "FRA"],
                null));

        var success = await McpToolInvoke.Invoke(tool, "launch_host", new { hostApp = "Revit", languageCode = "fr-FR" });
        var payload = JsonSerializer.Deserialize<LaunchHostResult>(McpToolInvoke.Text(success), McpServerJsonContext.Default.LaunchHostResult);
        Assert.IsNotNull(payload);
        Assert.AreEqual(HostApp.Revit, payload.HostApp);
        Assert.AreEqual("fr-FR", payload.LanguageCode);
    }

    [TestMethod]
    public async Task LaunchHostTool_returns_when_the_session_appears()
    {
        var broker = new Mock<IHostSessions>();
        IHostSession? session = null;
        broker.Setup(b => b.GetByProcessId(Environment.ProcessId)).Returns(() => session);
        var launch = new Mock<IHostLaunchService>();
        launch.Setup(s => s.Start(It.IsAny<HostLaunchRequest>(), It.IsAny<CancellationToken>()))
            .Returns(new HostProcessStart(Process.GetCurrentProcess(), "2025", @"C:\Revit\Revit.exe", null, [], null));
        var tool = LaunchHostTool.Create(broker.Object, launch.Object);

        var call = McpToolInvoke.Invoke(tool, "launch_host", new { hostApp = "Revit" });
        await Task.Delay(100, TestContext.CancellationToken);
        var clock = Stopwatch.StartNew();
        session = Mock.Of<IHostSession>();
        broker.Raise(b => b.Changed += null);
        var result = await call.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);

        Assert.IsLessThan(250, clock.ElapsedMilliseconds);
        Assert.Contains($"\"processId\":{Environment.ProcessId}", McpToolInvoke.Text(result), StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow(@"C:\models\demo.rvt", false, false, 1)]
    [DataRow(@"C:\models\demo.rvt", false, true, 1)]
    [DataRow(@"C:\models\demo.rvt", true, false, 0)]
    [DataRow("cloud://US/11111111-1111-1111-1111-111111111111/22222222-2222-2222-2222-222222222222", false, false, 1)]
    public async Task Launch_opens_file_after_connect(string path, bool onCommandLine, bool openFails, int expectedCalls)
    {
        CallToolRequestParams? opened = null;
        var session = new Mock<IHostSession>();
        session.Setup(s => s.CallToolAsync(It.IsAny<CallToolRequestParams>(), It.IsAny<CancellationToken>()))
            .Callback<CallToolRequestParams, CancellationToken>((call, _) => opened = call)
            .ReturnsAsync(openFails
                ? """{"content":[{"type":"text","text":"bad file"}],"isError":true}"""
                : """{"content":[{"type":"text","text":"ok"}]}""");
        var broker = new Mock<IHostSessions>();
        broker.Setup(b => b.GetByProcessId(Environment.ProcessId)).Returns(session.Object);
        var launch = new Mock<IHostLaunchService>();
        launch.Setup(s => s.Start(It.Is<HostLaunchRequest>(r => r.FilePath == (path.Contains("://") ? null : path)), It.IsAny<CancellationToken>()))
            .Returns(new HostProcessStart(
                Process.GetCurrentProcess(), "2025", @"C:\Revit\Revit.exe", null, onCommandLine ? [path] : [], null));

        var result = await McpToolInvoke.Invoke(
            LaunchHostTool.Create(broker.Object, launch.Object), "launch_host", new { hostApp = "Revit", filePath = path });

        session.Verify(
            s => s.CallToolAsync(It.IsAny<CallToolRequestParams>(), It.IsAny<CancellationToken>()), Times.Exactly(expectedCalls));
        Assert.AreEqual(openFails, result.IsError is true);
        if (openFails)
            Assert.Contains("bad file", McpToolInvoke.Text(result), StringComparison.Ordinal);
        if (expectedCalls > 0)
        {
            Assert.AreEqual("open_document", opened?.Name);
            Assert.AreEqual(path, opened?.Arguments?["filePath"].GetString());
        }
    }

    [TestMethod]
    public async Task LaunchHostTool_InfersHostFromFilePath_AndReportsExitedProcess()
    {
        using var exited = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit") { CreateNoWindow = true, UseShellExecute = false });
        Assert.IsNotNull(exited);
        exited.WaitForExit();

        var broker = new Mock<IHostSessions>();
        var launch = new Mock<IHostLaunchService>();
        launch.Setup(s => s.Start(It.IsAny<HostLaunchRequest>(), It.IsAny<CancellationToken>()))
            .Returns(new HostProcessStart(
                exited,
                "2025",
                @"C:\Revit\Revit.exe",
                null,
                [],
                null));

        var tool = LaunchHostTool.Create(broker.Object, launch.Object);
        var inferred = await McpToolInvoke.Invoke(tool, "launch_host", new { filePath = @"C:\models\demo.rvt" });
        Assert.Contains("Revit", McpToolInvoke.Text(inferred), StringComparison.Ordinal);

        var exitedResult = await McpToolInvoke.Invoke(tool, "launch_host", new { hostApp = "Revit" });
        Assert.Contains("exited before the session connected", McpToolInvoke.Text(exitedResult), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task LaunchHostTool_CancelledToken_PropagatesCancellation()
    {
        var broker = new Mock<IHostSessions>();
        var launch = new Mock<IHostLaunchService>();
        launch.Setup(s => s.Start(It.IsAny<HostLaunchRequest>(), It.IsAny<CancellationToken>()))
            .Returns(new HostProcessStart(
                Process.GetCurrentProcess(),
                "2025",
                @"C:\Revit\Revit.exe",
                null,
                [],
                null));
        broker.Setup(b => b.GetByProcessId(It.IsAny<int>())).Returns((IHostSession?)null);

        var tool = LaunchHostTool.Create(broker.Object, launch.Object);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () =>
            await tool.InvokeAsync(McpServerConfigurationTests.CreateToolRequest(tool), cts.Token));
    }

    [TestMethod]
    public async Task RevitCodePrompt_EmitsManualAndReadonlyTemplates()
    {
        await using var harness = await PromptHarness.StartAsync(RevitCodePrompt.Create());
        var manual = await harness.Client.GetPromptAsync(
            "revit_code",
            new Dictionary<string, object?> { ["task"] = "list walls" },
            cancellationToken: TestContext.CancellationToken);
        var manualText = Assert.IsInstanceOfType<TextContentBlock>(manual.Messages[0].Content).Text;
        Assert.Contains("TransactionMode.Manual", manualText, StringComparison.Ordinal);
        Assert.Contains("list walls", manualText, StringComparison.Ordinal);

        var readOnly = await harness.Client.GetPromptAsync(
            "revit_code",
            new Dictionary<string, object?> { ["task"] = "count doors", ["mode"] = "readonly" },
            cancellationToken: TestContext.CancellationToken);
        var readOnlyText = Assert.IsInstanceOfType<TextContentBlock>(readOnly.Messages[0].Content).Text;
        Assert.Contains("TransactionMode.Manual", readOnlyText, StringComparison.Ordinal);
        Assert.DoesNotContain("TransactionMode.ReadOnly", readOnlyText, StringComparison.Ordinal);
        Assert.Contains("Do NOT create a Transaction", readOnlyText, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task AcadCodePrompt_EmitsModifyAndReadonlyTemplates()
    {
        await using var harness = await PromptHarness.StartAsync(AcadCodePrompt.Create());
        var modify = await harness.Client.GetPromptAsync(
            "acad_code",
            new Dictionary<string, object?> { ["task"] = "draw line" },
            cancellationToken: TestContext.CancellationToken);
        var modifyText = Assert.IsInstanceOfType<TextContentBlock>(modify.Messages[0].Content).Text;
        Assert.Contains("tr.Commit()", modifyText, StringComparison.Ordinal);

        var readOnly = await harness.Client.GetPromptAsync(
            "acad_code",
            new Dictionary<string, object?> { ["task"] = "list layers", ["mode"] = "readonly" },
            cancellationToken: TestContext.CancellationToken);
        var readOnlyText = Assert.IsInstanceOfType<TextContentBlock>(readOnly.Messages[0].Content).Text;
        Assert.Contains("OpenMode.ForRead", readOnlyText, StringComparison.Ordinal);
        Assert.Contains("Do NOT call tr.Commit()", readOnlyText, StringComparison.Ordinal);
    }

    private sealed class PromptHarness : IAsyncDisposable
    {
        private readonly Pipe _clientToServer;
        private readonly Pipe _serverToClient;
        private readonly CancellationTokenSource _cts;
        private readonly Task _serverTask;
        private readonly McpServer _server;

        private PromptHarness(McpClient client, McpServer server, Task serverTask, Pipe clientToServer, Pipe serverToClient, CancellationTokenSource cts)
        {
            Client = client;
            _server = server;
            _serverTask = serverTask;
            _clientToServer = clientToServer;
            _serverToClient = serverToClient;
            _cts = cts;
        }

        public McpClient Client { get; }

        public static async Task<PromptHarness> StartAsync(McpServerPrompt prompt)
        {
            var clientToServer = new Pipe();
            var serverToClient = new Pipe();
            var cts = new CancellationTokenSource();
            var prompts = new McpServerPrimitiveCollection<McpServerPrompt>();
            prompts.TryAdd(prompt);

            var options = new McpServerOptions
            {
                ServerInfo = new Implementation { Name = "prompt-host", Version = "1.0.0" },
                PromptCollection = prompts,
                Capabilities = new ServerCapabilities { Prompts = new PromptsCapability() },
            };

            var transport = new StreamServerTransport(
                clientToServer.Reader.AsStream(),
                serverToClient.Writer.AsStream(),
                "prompt-server",
                NullLoggerFactory.Instance);
            var server = McpServer.Create(transport, options, NullLoggerFactory.Instance, TestMcpAppServices.Create());
            var serverTask = server.RunAsync(cts.Token);

            var client = await McpClient.CreateAsync(
                new StreamClientTransport(
                    clientToServer.Writer.AsStream(),
                    serverToClient.Reader.AsStream(),
                    NullLoggerFactory.Instance),
                loggerFactory: NullLoggerFactory.Instance,
                cancellationToken: CancellationToken.None);

            return new PromptHarness(client, server, serverTask, clientToServer, serverToClient, cts);
        }

        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            await _cts.CancelAsync();
            _clientToServer.Writer.Complete();
            _serverToClient.Writer.Complete();
            try { await _serverTask; } catch { /* ignored */ }
            await _server.DisposeAsync();
            _cts.Dispose();
        }
    }

    private sealed class TestFileInfoResult : FileInfoResult;
}

using DevTools.Ipc;
using DevTools.Mcp.Engine.Code;
using DevTools.Mcp.Engine.Contracts;
using DevTools.Mcp.Engine.Hosts;
using ModelContextProtocol.Protocol;
using Moq;
using System.Text.Json;

namespace DevTools.Mcp.Engine.Tests.Support;

internal sealed class ScriptHost
{
    private readonly Catalogs _catalogs = new();
    private readonly Dictionary<int, IHostSession> _sessions = [];

    public bool ReadOnly { get; init; }

    public CodeModeLimits Limits { get; init; } = CodeModeLimits.Default;

    public ScriptHost AddAsync(
        int processId,
        string toolName,
        Func<CallToolRequestParams, Task<Result>> onCall,
        bool readOnlyHint = false,
        string description = "a tool",
        Func<string, ReadResourceResult>? onRead = null)
    {
        _catalogs.Replace(Catalog(processId, toolName, description, readOnlyHint));
        _sessions[processId] = Session(onCall, onRead);
        return this;
    }

    public ScriptHost Add(
        int processId,
        string toolName,
        Func<CallToolRequestParams, CallToolResult> onCall,
        bool readOnlyHint = false,
        Func<string, ReadResourceResult>? onRead = null,
        string description = "a tool") =>
        AddAsync(processId, toolName, parameters => Task.FromResult<Result>(onCall(parameters)), readOnlyHint, description, onRead);

    public Task<string?> RunJsonAsync(string code, CancellationToken cancellationToken = default)
    {
        var sessions = new Mock<IHostSessions>();
        sessions.Setup(item => item.Catalog).Returns(_catalogs);
        sessions.Setup(item => item.GetByProcessId(It.IsAny<int>())).Returns<int>(id => _sessions.GetValueOrDefault(id));
        return new ScriptRunner(Limits).RunAsync(code, new CodeModeGlobals(sessions.Object, ReadOnly, cancellationToken), cancellationToken);
    }

    public async Task<CallToolResult> RunAsync(string code, CodeModeResultStore? store = null)
    {
        var json = await RunJsonAsync(code);
        return CodeModeResult.ToCallToolResult(json, store);
    }

    public async Task<JsonElement> RunValueAsync(string code)
    {
        var result = await RunAsync(code);
        return JsonSerializer.Deserialize<JsonElement>(result.Content.OfType<TextContentBlock>().Single().Text);
    }

    private static IHostSession Session(Func<CallToolRequestParams, Task<Result>> onCall, Func<string, ReadResourceResult>? onRead)
    {
        var session = new Mock<IHostSession>();
        session
            .Setup(item => item.CallToolAsync(It.IsAny<CallToolRequestParams>(), It.IsAny<CancellationToken>()))
            .Returns<CallToolRequestParams, CancellationToken>(async (parameters, _) => McpToolJson.WriteRuntime(await onCall(parameters)));
        if (onRead is not null)
        {
            session
                .Setup(item => item.ReadResourceAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns<string, CancellationToken>((uri, _) => Task.FromResult(onRead(uri)));
        }

        return session.Object;
    }

    private static HostCatalog Catalog(int processId, string toolName, string description, bool readOnlyHint) => new()
    {
        ProcessId = processId,
        Info = new HostInfo { HostApp = "Revit", ProcessId = processId, VersionNumber = "2025" },
        PipeName = HostPipeName.FormatMcp("Revit", "2025", processId),
        Tools =
        [
            new Tool
            {
                Name = toolName,
                Description = description,
                InputSchema = JsonSerializer.SerializeToElement(new
                {
                    type = "object",
                    properties = new { category = new { type = "string" } },
                }),
                Annotations = readOnlyHint ? new ToolAnnotations { ReadOnlyHint = true } : null,
            },
        ],
        Resources = [new Resource { Uri = "revit://version", Name = "version", Description = "version of the host" }],
        ResourceTemplates = [],
    };
}

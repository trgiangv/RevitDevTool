using DevTools.Mcp.Engine.Contracts;
using DevTools.Mcp.Engine.Hosts;
using ModelContextProtocol.Protocol;
using System.Collections.Concurrent;
using System.Text.Json;

namespace DevTools.Mcp.Engine.Code;

public sealed class CodeModeGlobals(IHostSessions sessions, bool readOnly, CancellationToken cancellationToken)
{
    private const int DefaultLimit = 8;

    private readonly ConcurrentDictionary<int, SemaphoreSlim> _gates = new();

    public async Task<string> CallAsync(string operation, string argumentsJson)
    {
        using var document = JsonDocument.Parse(argumentsJson);
        var args = document.RootElement;
        return operation switch
        {
            "search" => Write(Search(Text(args, 0), Number(args, 1), Number(args, 2), Optional(args, 3))),
            "describe" => Write(Describe(Text(args, 0), Number(args, 1))),
            "invoke" => await InvokeAsync(Text(args, 0), Arguments(args, 1), Number(args, 2)).ConfigureAwait(false),
            "read" => Write(await ReadAsync(Text(args, 0), Arguments(args, 1), Number(args, 2)).ConfigureAwait(false)),
            _ => throw new InvalidOperationException($"Unknown operation '{operation}'."),
        };
    }

    private Match[] Search(string query, int? limit, int? processId, string? primitiveType)
    {
        if (string.IsNullOrWhiteSpace(query))
            return [];

        var type = primitiveType is null ? PrimitiveType.Tool : ParsePrimitive(primitiveType);
        return sessions.Catalog.Search(query, [type], processId, limit ?? DefaultLimit)
            .Select(item => new Match(item.Target, item.Description, item.ProcessId, item.Type))
            .ToArray();
    }

    private Tool Describe(string name, int? processId)
    {
        var item = Resolve(name, processId, PrimitiveType.Tool);
        return item.Tool ?? throw new InvalidOperationException($"'{name}' has no tool declaration.");
    }

    private Task<string> InvokeAsync(string name, Dictionary<string, JsonElement>? arguments, int? processId)
    {
        var item = Resolve(name, processId, PrimitiveType.Tool);
        if (readOnly && item.Tool?.Annotations?.ReadOnlyHint != true)
            throw new InvalidOperationException($"'{name}' is not marked read-only.");

        var session = Connected(item.ProcessId);
        return OneAtATime(
            item.ProcessId,
            () => session.CallToolAsync(new CallToolRequestParams { Name = item.Target, Arguments = arguments }, cancellationToken));
    }

    private async Task<ReadResourceResult> ReadAsync(string name, Dictionary<string, JsonElement>? arguments, int? processId)
    {
        var matches = sessions.Catalog.FindMatches(name, processId);
        if (matches.Count > 0 && matches.All(item => item.Type == PrimitiveType.Tool))
            throw new InvalidOperationException($"'{name}' is a tool. Use invoke.");

        var reads = matches.Where(item => item.Type != PrimitiveType.Tool).ToArray();
        if (reads.Length == 0)
            throw new InvalidOperationException($"'{name}' was not found.");
        if (reads.Length > 1)
            throw new InvalidOperationException($"'{name}' matches more than one host. Pass processId.");

        var item = reads[0];
        var session = Connected(item.ProcessId);
        var template = arguments ?? new Dictionary<string, JsonElement>();
        return await OneAtATime(item.ProcessId, () => item.Type == PrimitiveType.Resource
            ? session.ReadResourceAsync(item.Target, cancellationToken)
            : session.ReadResourceAsync(item.Target, template, cancellationToken)).ConfigureAwait(false);
    }

    private async Task<T> OneAtATime<T>(int processId, Func<Task<T>> call)
    {
        var gate = _gates.GetOrAdd(processId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await call().ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    private IHostSession Connected(int processId) =>
        sessions.GetByProcessId(processId) ?? throw new InvalidOperationException($"Host {processId} is not connected.");

    private CatalogItem Resolve(string name, int? processId, PrimitiveType type)
    {
        var matches = sessions.Catalog.FindMatches(name, processId, type);
        if (matches.Count == 0)
            throw new InvalidOperationException($"'{name}' was not found.");
        if (matches.Count > 1)
            throw new InvalidOperationException($"'{name}' matches more than one host. Pass processId.");
        return matches[0];
    }

    private static PrimitiveType ParsePrimitive(string primitiveType) => primitiveType.Trim().ToLowerInvariant() switch
    {
        "tool" => PrimitiveType.Tool,
        "resource" => PrimitiveType.Resource,
        "resource_template" => PrimitiveType.ResourceTemplate,
        _ => throw new ArgumentException(
            $"primitiveType must be tool, resource, or resource_template. Got '{primitiveType}'.",
            nameof(primitiveType)),
    };

    private static string Write<T>(T value) => McpToolJson.Write(value);

    private static string Text(JsonElement args, int index) =>
        Optional(args, index) ?? throw new ArgumentException($"Argument {index + 1} must be a string.");

    private static string? Optional(JsonElement args, int index) =>
        args[index].ValueKind == JsonValueKind.String ? args[index].GetString() : null;

    private static int? Number(JsonElement args, int index) =>
        args[index].ValueKind == JsonValueKind.Number ? args[index].GetInt32() : null;

    private static Dictionary<string, JsonElement>? Arguments(JsonElement args, int index)
    {
        var value = args[index];
        if (value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("arguments must be an object.");

        return value.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.Clone());
    }
}

public sealed record Match(string Name, string? Description, int ProcessId, PrimitiveType PrimitiveType);

using Jint;
using Jint.Native;
using Jint.Runtime;
using Jint.Runtime.Interop;
using System.Threading.Channels;

namespace DevTools.Mcp.Engine.Code;

public sealed class ScriptRunner(CodeModeLimits limits)
{
    private const string Prelude =
        """
        const __c = (op, a) => new Promise((res, rej) => __call(op, JSON.stringify(a), res, m => rej(new Error(m))));
        const __j = s => JSON.parse(s);
        globalThis.search = async (query, o) => { o = o ?? {}; return __j(await __c('search', [query, o.limit, o.processId, o.primitiveType])); };
        globalThis.describe = async (name, processId) => __j(await __c('describe', [name, processId]));
        globalThis.invoke = async (name, args, processId) => __j(await __c('invoke', [name, args, processId]));
        globalThis.read = async (name, args, processId) => __j(await __c('read', [name, args, processId]));
        """;

    private const string Entry =
        """
        (async function () {
        """;

    private const string Exit =
        """

        })().then(
            v => __done(true, v === undefined ? null : JSON.stringify(v)),
            e => __done(false, e && e.message !== undefined ? e.message + (e.stack ? '\n' + e.stack : '') : String(e)));
        """;

    public async Task<string?> RunAsync(string code, CodeModeGlobals globals, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("code is empty.", nameof(code));

        var queue = Channel.CreateUnbounded<Action>();
        var outcome = new ScriptOutcome();
        var pending = 0;
        var engine = CreateEngine(cancellationToken);
        engine.SetValue("__done", new ClrFunction(engine, "__done", (_, a) => outcome.Finish(a)));
        engine.SetValue("__call", new ClrFunction(engine, "__call", (_, a) =>
        {
            pending++;
            Start(globals, a, queue.Writer, () => pending--);
            return JsValue.Undefined;
        }));

        try
        {
            engine.Execute(Prelude);
            engine.Execute(Entry + code + Exit);
            engine.Advanced.ProcessTasks();
            while (!outcome.Done)
            {
                if (pending == 0)
                    throw new InvalidOperationException("Script ended with a promise that never settles.");
                (await queue.Reader.ReadAsync(cancellationToken).ConfigureAwait(false))();
                engine.Advanced.ProcessTasks();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not InvalidOperationException)
        {
            throw new InvalidOperationException(Describe(ex), ex);
        }

        return outcome.Failure is null ? outcome.Json : throw new InvalidOperationException(outcome.Failure);
    }

    private Jint.Engine CreateEngine(CancellationToken cancellationToken) => new(options => options
        .TimeoutInterval(limits.Timeout)
        .MaxStatements(limits.MaxStatements)
        .LimitMemory(limits.MemoryBytes)
        .LimitRecursion(limits.RecursionDepth)
        .CancellationToken(cancellationToken));

    private static void Start(CodeModeGlobals globals, JsValue[] args, ChannelWriter<Action> writer, Action finished)
    {
        var task = globals.CallAsync(args[0].AsString(), args[1].AsString());
        var resolve = args[2];
        var reject = args[3];
        task.ContinueWith(
            done => writer.TryWrite(() =>
            {
                finished();
                var failure = done.Exception?.GetBaseException().Message;
                if (failure is null)
                    resolve.Call(JsValue.Undefined, [new JsString(done.Result)]);
                else
                    reject.Call(JsValue.Undefined, [new JsString(failure)]);
            }),
            TaskScheduler.Default);
    }

    private string Describe(Exception ex) => ex switch
    {
        TimeoutException => $"Script exceeded the time limit of {limits.Timeout.TotalSeconds:0.##} seconds.",
        StatementsCountOverflowException => $"Script exceeded the limit of {limits.MaxStatements} statements.",
        MemoryLimitExceededException => $"Script exceeded the memory limit of {limits.MemoryBytes / (1024 * 1024)} MiB.",
        RecursionDepthOverflowException => $"Script exceeded the recursion depth limit of {limits.RecursionDepth}.",
        _ => ex.Message,
    };
}

internal sealed class ScriptOutcome
{
    public bool Done { get; private set; }

    public string? Json { get; private set; }

    public string? Failure { get; private set; }

    public JsValue Finish(JsValue[] args)
    {
        Done = true;
        if (args[0].AsBoolean())
            Json = args[1].IsNull() ? null : args[1].AsString();
        else
            Failure = args[1].AsString();
        return JsValue.Undefined;
    }
}

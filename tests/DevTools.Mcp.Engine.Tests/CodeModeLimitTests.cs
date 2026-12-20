using DevTools.Mcp.Engine.Code;
using DevTools.Mcp.Engine.Tests.Support;

namespace DevTools.Mcp.Engine.Tests;

[TestClass]
public sealed class CodeModeLimitTests
{
    private static ScriptHost Host(CodeModeLimits limits) => new() { Limits = limits };

    [TestMethod]
    public async Task Defaults_AreNamedInOnePlace()
    {
        var limits = CodeModeLimits.Default;

        Assert.AreEqual(TimeSpan.FromSeconds(10), limits.Timeout);
        Assert.AreEqual(5_000_000, limits.MaxStatements);
        Assert.AreEqual(128L * 1024 * 1024, limits.MemoryBytes);
        Assert.AreEqual(100, limits.RecursionDepth);
        var value = await new ScriptHost().RunValueAsync("""let s = 0; for (let i = 0; i < 1000; i++) { s += i } return s;""");
        Assert.AreEqual(499500, value.GetInt32());
    }

    [TestMethod]
    public async Task Timeout_StopsALoop()
    {
        var host = Host(CodeModeLimits.Default with { Timeout = TimeSpan.FromMilliseconds(200) });

        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => host.RunJsonAsync("while (true) {}"));

        StringAssert.Contains(error.Message, "time limit");
    }

    [TestMethod]
    public async Task Statements_StopALoop()
    {
        var host = Host(CodeModeLimits.Default with { MaxStatements = 1000 });

        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            host.RunJsonAsync("for (let i = 0; i < 1000000; i++) {}"));

        StringAssert.Contains(error.Message, "1000 statements");
    }

    [TestMethod]
    public async Task Memory_StopsGrowth()
    {
        var host = Host(CodeModeLimits.Default with { MemoryBytes = 4_000_000 });

        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => host.RunJsonAsync(
            "const a = []; while (true) { a.push(new Array(10000).fill('x'.repeat(100))); }"));

        StringAssert.Contains(error.Message, "memory limit");
    }

    [TestMethod]
    public async Task Recursion_StopsDepth()
    {
        var host = Host(CodeModeLimits.Default with { RecursionDepth = 50 });

        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            host.RunJsonAsync("function f() { return f() + 1 } return f();"));

        StringAssert.Contains(error.Message, "recursion depth limit of 50");
    }

    [TestMethod]
    public async Task Recursion_BelowTheLimitRuns()
    {
        var host = Host(CodeModeLimits.Default with { RecursionDepth = 50 });

        var value = await host.RunValueAsync("function f(n) { return n == 0 ? 0 : 1 + f(n - 1) } return f(30);");

        Assert.AreEqual(30, value.GetInt32());
    }

    [TestMethod]
    public async Task SyntaxError_NamesTheLine()
    {
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            new ScriptHost().RunJsonAsync("const a = 1;\nconst b = = 2;\nreturn a;"));

        StringAssert.Contains(error.Message, ":2:");
    }

    [TestMethod]
    public async Task RuntimeError_KeepsMessageAndLine()
    {
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            new ScriptHost().RunJsonAsync("const a = 1;\nthrow new Error('boom');"));

        StringAssert.Contains(error.Message, "boom");
        StringAssert.Contains(error.Message, ":2:");
    }

    [TestMethod]
    public async Task UndefinedName_IsARuntimeError()
    {
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            new ScriptHost().RunJsonAsync("return missingName.value;"));

        StringAssert.Contains(error.Message, "missingName");
    }

    [TestMethod]
    public async Task NeverSettling_Fails()
    {
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            new ScriptHost().RunJsonAsync("await new Promise(() => {}); return 1;"));

        StringAssert.Contains(error.Message, "never settles");
    }
}

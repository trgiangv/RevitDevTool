using DevTools.Execution.Models;
using Python.Runtime;

namespace DevTools.Execution.Tests;

[TestClass]
public sealed class PythonInitializerTests
{
    [TestMethod]
    public async Task InitializeAsync_WithPixi_SetsProviderAndGlobalScope()
    {
        var initializer = await ExecutionTestHelpers.EnsurePixiPythonInitializedAsync();

        Assert.IsTrue(initializer.IsInitialized);
        Assert.IsNotNull(initializer.Provider);
        Assert.IsFalse(initializer.HostOwnsInterpreter);
        Assert.AreEqual(PythonBackend.Pixi, initializer.Provider.Backend);
        Assert.IsNotNull(initializer.GlobalScope);
        Assert.IsTrue(PythonEngine.IsInitialized);
    }

    [TestMethod]
    public async Task InitializeAsync_SecondCall_IsIdempotent()
    {
        var initializer = await ExecutionTestHelpers.EnsurePixiPythonInitializedAsync();
        var provider = initializer.Provider;

        await initializer.InitializeAsync();

        Assert.AreSame(provider, initializer.Provider);
        Assert.IsTrue(initializer.IsInitialized);
    }

    [TestMethod]
    public async Task ShutdownAsync_WhenNotInitialized_IsNoOp()
    {
        if (PythonEngine.IsInitialized)
            Assert.Inconclusive("Python is already initialized in this process.");

        var initializer = ExecutionTestHelpers.CreatePythonInitializer();
        await initializer.ShutdownAsync();

        Assert.IsFalse(initializer.IsInitialized);
        Assert.IsFalse(PythonEngine.IsInitialized);
    }

    [TestMethod]
    public async Task InitializeAsync_SetsUpBuiltinsAndLogFunction()
    {
        var initializer = await ExecutionTestHelpers.EnsurePixiPythonInitializedAsync();

        using (Py.GIL())
        {
            dynamic builtins = Py.Import("builtins");
            Assert.IsNotNull(builtins.__log_func__);
            Assert.IsNotNull(initializer.GlobalScope);
            initializer.GlobalScope!.Exec("import sys; assert sys.version_info >= (3, 11)");
        }
    }
}

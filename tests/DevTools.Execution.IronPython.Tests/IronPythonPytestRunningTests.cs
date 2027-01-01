using DevTools.Execution.Providers.IronPython;
using IronPython.Hosting;
using Microsoft.Scripting.Hosting;
using Ipy = IronPython.Hosting.Python;

namespace DevTools.Execution.Tests;

[TestClass]
public sealed class IronPythonPytestRunningTests
{
    [TestMethod]
    public void IsIpyTestDriverScript_MatchesDriverFilenameOnly()
    {
        Assert.IsTrue(IronPythonExecutor.IsIpyTestDriverScript(@"C:\pixi-env\IpyTestDriver.py"));
        Assert.IsFalse(IronPythonExecutor.IsIpyTestDriverScript(@"C:\tests\test_foo_ipy_script.py"));
    }

    [TestMethod]
    public void Output_SkipsPrintHijackWhenPytestRunning()
    {
        var setupPath = Path.Combine(
            FindRepositoryRoot(),
            "source",
            "DevTools.Execution",
            "Resources",
            "scripts",
            "Output.py");
        Assert.IsTrue(File.Exists(setupPath), $"Output.py not found at '{setupPath}'.");
        var setup = File.ReadAllText(setupPath);

        var engineWithFlag = CreateEngine(pytestRunning: true);
        engineWithFlag.CreateScriptSourceFromString(setup, "Output.py").Execute(engineWithFlag.CreateScope());
        dynamic builtinsWithFlag = engineWithFlag.GetBuiltinModule();
        Assert.AreNotEqual("custom_print", builtinsWithFlag.print.__name__);

        var engineWithoutFlag = CreateEngine(pytestRunning: false);
        engineWithoutFlag.CreateScriptSourceFromString(setup, "Output.py").Execute(engineWithoutFlag.CreateScope());
        dynamic builtinsWithoutFlag = engineWithoutFlag.GetBuiltinModule();
        Assert.AreEqual("custom_print", builtinsWithoutFlag.print.__name__);
    }

    private static ScriptEngine CreateEngine(bool pytestRunning)
    {
        var engine = Ipy.CreateEngine();
        IronPythonInitializer.AddStdLib(engine);
        engine.GetBuiltinModule().SetVariable("__log_func__", new Action<object>(_ => { }));
        if (pytestRunning)
        {
            dynamic sys = engine.GetSysModule();
            sys.__pytest_running__ = true;
        }

        return engine;
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "RevitDevTool.slnx")))
                return current.FullName;
            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the RevitDevTool repository root.");
    }
}

using DevTools.Execution.Interfaces;
using DevTools.Execution.Models;
using DevTools.Execution.Providers.IronPython;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Diagnostics;
using System.Text;

namespace DevTools.Execution.Tests;

[TestClass]
public sealed class IronPythonRepeatedRunTests : IronPythonSessionTestBase
{
    private readonly string _root = ExecutionTestHelpers.CreateTempDirectory("ipy-repeat");
    private readonly string _startDirectory = Environment.CurrentDirectory;

    [TestCleanup]
    public void DeleteRoot()
    {
        Environment.CurrentDirectory = _startDirectory;
        Directory.Delete(_root, recursive: true);
    }

    [TestMethod]
    public async Task Early_run_waits_for_debugger()
    {
        Pydevd.EnsureInstalled();
        var script = Write("a/run_ipy_script.py", "import sys\nassert sys.platform != 'cli'\nassert sys.gettrace() is not None");
        var strategy = new IronPythonExecutionStrategy(script, _root, Initializer, Mock.Of<IIronPythonBridge>(),
            ExecutionTestHelpers.InlineHostContext(), NullLogger<IronPythonExecutionStrategy>.Instance);

        var starting = Initializer.InitializeAsync();
        Assert.IsFalse(starting.IsCompleted);
        var result = await strategy.ExecuteAsync();

        Assert.IsTrue(result.Success, result.Message);
        await starting;
    }

    [TestMethod]
    public void Edited_helper_is_reloaded()
    {
        Write("a/helper.py", "VALUE = 1");
        var script = Write("a/run_ipy_script.py", "import helper\nassert helper.VALUE == 1, helper.VALUE");
        AssertSucceeds(script);

        Write("a/helper.py", "VALUE = 2222");
        Write("a/run_ipy_script.py", "import helper\nassert helper.VALUE == 2222, helper.VALUE");

        AssertSucceeds(script);
    }

    [TestMethod]
    public void Folders_keep_their_own_helpers()
    {
        Write("a/utils.py", "NAME = 'a'");
        Write("b/utils.py", "NAME = 'b'");
        var first = Write("a/run_ipy_script.py", "import utils\nassert utils.NAME == 'a', utils.NAME");
        var second = Write("b/run_ipy_script.py", "import utils\nassert utils.NAME == 'b', utils.NAME");

        AssertSucceeds(first);
        AssertSucceeds(second);
        AssertSucceeds(first);
    }

    [TestMethod]
    public void Folders_without_init_keep_their_own_modules()
    {
        Write("a/shared/name.py", "NAME = 'a'");
        Write("b/shared/name.py", "NAME = 'b'");
        var first = Write("a/run_ipy_script.py", "from shared import name\nassert name.NAME == 'a', name.NAME");
        var second = Write("b/run_ipy_script.py", "from shared import name\nassert name.NAME == 'b', name.NAME");

        AssertSucceeds(first);
        AssertSucceeds(second);
        AssertSucceeds(first);
    }

    [TestMethod]
    public void New_helper_is_found()
    {
        var script = Write("a/run_ipy_script.py", "try:\n    import added\nexcept ImportError:\n    pass");
        AssertSucceeds(script);

        Write("a/added.py", "VALUE = 1");
        Write("a/run_ipy_script.py", "import added\nassert added.VALUE == 1");

        AssertSucceeds(script);
    }

    [TestMethod]
    public void Broken_module_entry_keeps_reload()
    {
        Write("a/helper.py", "VALUE = 1");
        var script = Write(
            "a/run_ipy_script.py",
            "import sys\nclass Bomb(object):\n    def __getattr__(self, name): raise ValueError(name)\n" +
            "sys.modules['aaa_bomb'] = Bomb()\nimport helper");
        AssertSucceeds(script);

        Write("a/helper.py", "VALUE = 2222");
        Write("a/run_ipy_script.py", "import helper\nassert helper.VALUE == 2222, helper.VALUE");

        AssertSucceeds(script);
    }

    [TestMethod]
    public void Script_path_changes_do_not_persist()
    {
        var first = Write("a/run_ipy_script.py", "import sys\nsys.path.insert(0, 'leftover')\nsys.path.append('tail')");
        var second = Write(
            "b/run_ipy_script.py",
            "import sys\nassert 'leftover' not in sys.path and 'tail' not in sys.path, sys.path");

        AssertSucceeds(first);
        AssertSucceeds(second);
    }

    [TestMethod]
    public void Cleared_path_is_restored()
    {
        Write("b/utils.py", "NAME = 'b'");
        var first = Write("a/run_ipy_script.py", "import sys\ndel sys.path[:]");
        var second = Write("b/run_ipy_script.py", "import utils, unittest\nassert utils.NAME == 'b'");

        AssertSucceeds(first);
        AssertSucceeds(second);
    }

    [TestMethod]
    public void Changed_directory_is_restored()
    {
        var script = Write("a/run_ipy_script.py", "import os\nos.chdir(os.path.dirname(__file__))\nraise ValueError()");

        Run(script);

        Assert.AreEqual(_startDirectory, Environment.CurrentDirectory);
    }

    [TestMethod]
    public void Replaced_stdout_does_not_persist()
    {
        var first = Write(
            "a/run_ipy_script.py",
            "import sys\nclass Silent(object):\n    def write(self, text): pass\n    def flush(self): pass\n" +
            "sys.stdout = Silent()\nsys.stderr = None");
        var second = Write("a/next_ipy_script.py", "import sys\nsys.stdout.write('after-silent\\n')\nsys.stderr.write('x')");

        AssertSucceeds(first);
        var log = CaptureLog(() => AssertSucceeds(second));

        Assert.Contains("after-silent", log, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Unflushed_write_reaches_the_log()
    {
        var script = Write("a/run_ipy_script.py", "import sys\nsys.stdout.write('no-flush-here')\nraise ValueError()");

        var log = CaptureLog(() => Run(script));

        Assert.Contains("no-flush-here", log, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Overwritten_builtins_do_not_persist()
    {
        var first = Write(
            "a/run_ipy_script.py",
            "try:\n    import builtins\nexcept ImportError:\n    pass\n" +
            "builtins.len = None\nbuiltins.open = None\nbuiltins.print = None");
        var second = Write(
            "a/next_ipy_script.py",
            "assert len([1]) == 1\nopen(__file__).close()\nprint('still-prints')");

        AssertSucceeds(first);
        var log = CaptureLog(() => AssertSucceeds(second));

        Assert.Contains("still-prints", log, StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("sys.exit()")]
    [DataRow("sys.exit(0)")]
    [DataRow("sys.exit(None)")]
    public void Zero_exit_is_success(string exit)
    {
        AssertSucceeds(Write("a/run_ipy_script.py", "import sys\n" + exit));
    }

    [TestMethod]
    [DataRow("sys.exit(1)", "code 1")]
    [DataRow("sys.exit(3)", "code 3")]
    [DataRow("sys.exit('no model open')", "no model open")]
    public void Nonzero_exit_shows_the_reason(string exit, string expected)
    {
        var result = Run(Write("a/run_ipy_script.py", "import sys\n" + exit));

        Assert.IsFalse(result.Success);
        Assert.Contains(expected, result.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Unprintable_exception_keeps_its_traceback()
    {
        var script = Write(
            "a/run_ipy_script.py",
            "class Broken(Exception):\n    def __str__(self): raise ValueError('inside str')\n" +
            "def fail_here():\n    raise Broken()\nfail_here()");

        var result = Run(script);

        Assert.IsFalse(result.Success);
        Assert.Contains("Broken", result.Message, StringComparison.Ordinal);
        Assert.Contains("fail_here", result.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Net_exception_names_script_line()
    {
        var result = Run(Write("a/run_ipy_script.py", "from System import Int32\ndef parse():\n    Int32.Parse('x')\nparse()"));

        Assert.IsFalse(result.Success);
        Assert.Contains("FormatException", result.Message, StringComparison.Ordinal);
        Assert.Contains("parse", result.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Callback_exception_keeps_python_message()
    {
        var result = Run(Write(
            "a/run_ipy_script.py",
            "from System import Action\ndef boom():\n    raise KeyError('from-python')\nAction(boom).Invoke()"));

        Assert.IsFalse(result.Success);
        Assert.Contains("from-python", result.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Non_ascii_paths_and_text()
    {
        Write("Mô hình 模型/phụ_trợ.py", "NAME = u'tường'");
        var script = Write(
            "Mô hình 模型/chạy_ipy_script.py",
            "import phụ_trợ\nraise ValueError(phụ_trợ.NAME)");

        var result = Run(script);

        Assert.IsFalse(result.Success);
        Assert.Contains("tường", result.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Background_thread_does_not_block_next_run()
    {
        var first = Write(
            "a/run_ipy_script.py",
            "import threading, time\ndef work():\n    time.sleep(0.5)\n    print('late')\n" +
            "t = threading.Thread(target=work)\nt.daemon = True\nt.start()");
        var second = Write("b/run_ipy_script.py", "a = []\na.append(a)\nprint(a)\nprint('x' * 1000000)");

        AssertSucceeds(first);
        AssertSucceeds(second);
    }

    private string Write(string relativePath, string text)
    {
        var path = Path.GetFullPath(Path.Combine(_root, relativePath));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, Encoding.UTF8);
        return path;
    }

    private ExecutionResult Run(string script) =>
        IronPythonExecutor.Execute(script, Path.GetDirectoryName(script)!, Mock.Of<IIronPythonBridge>(), Initializer);

    private void AssertSucceeds(string script)
    {
        var result = Run(script);
        Assert.IsTrue(result.Success, result.Message);
    }

    private static string CaptureLog(Action action)
    {
        var text = new StringWriter();
        using var listener = new TextWriterTraceListener(text);
        Trace.Listeners.Add(listener);
        try
        {
            action();
        }
        finally
        {
            Trace.Listeners.Remove(listener);
        }

        return text.ToString();
    }
}

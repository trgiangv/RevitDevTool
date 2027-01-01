using DevTools.Tests.Architecture;
using System.Text.RegularExpressions;

namespace Build.Tests.Architecture;

[TestClass]
public sealed class PlatformRulesTests
{
    private static readonly Lazy<IReadOnlyList<Reading>> Shape = new(() => ShapeScan.Read(Platform.Root, Platform.Projects));

    private static readonly Lazy<IReadOnlyList<Reading>> Catches = new(() => Hit.Count(SilentCatch.Scan(Platform.Root, Platform.Projects)));

    private static readonly Lazy<ShapeKnown> Known = new(() => new ShapeKnown(Platform.KnownList("platform.known.txt")));

    [TestMethod]
    [DataRow("type-lines", 200)]
    [DataRow("method-lines", 40)]
    [DataRow("complexity", 9)]
    [DataRow("ctor-params", 5)]
    [DataRow("code-behind-lines", 40)]
    [DataRow("files", 20)]
    public void Shape_stays_in_limits(string measure, int limit) =>
        Assert.AreEqual(string.Empty, Known.Value.Check(Shape.Value, measure, limit));

    [TestMethod]
    public void No_new_silent_catch() =>
        Assert.AreEqual(string.Empty, Known.Value.Check(Catches.Value, "silent-catch", 0,
            "catch the exception types you expect, or log or return the exception"));

    [TestMethod]
    public void No_thread_waits_for_dispatcher()
    {
        var blocking = Platform.Projects
            .SelectMany(project => ProjectFiles.Of(Platform.Root, project, "*.cs"))
            .Where(file => Regex.IsMatch(File.ReadAllText(file.Full), @"Dispatcher\??\.Invoke\("))
            .Select(file => file.Relative);

        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, blocking), "A host that closes waits for its workers on the UI thread; post with BeginInvoke or InvokeAsync.");
    }

    [TestMethod]
    [DataRow("try { A(); } catch { }", 1)]
    [DataRow("try { A(); } catch (Exception) { return; }", 1)]
    [DataRow("try { A(); } catch (Exception ex) { return; }", 1)]
    [DataRow("try { A(); } catch (Exception ex) { Log(ex); }", 0)]
    [DataRow("try { A(); } catch { B(); throw; }", 0)]
    [DataRow("try { A(); } catch (IOException) { }", 0)]
    [DataRow("try { A(); } catch (Exception ex) when (ex is IOException) { }", 0)]
    public void Silent_catch_is_found(string body, int expected) =>
        Assert.AreEqual(expected, SilentCatch.Find($"class C {{ void M() {{ {body} }} }}").Count());
}

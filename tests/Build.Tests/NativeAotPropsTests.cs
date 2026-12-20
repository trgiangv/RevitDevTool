using System.Diagnostics;

namespace Build.Tests;

[TestClass]
public sealed class NativeAotPropsTests
{
    private static readonly string[] Properties =
        ["IsAotCompatible", "EnableTrimAnalyzer", "EnableAotAnalyzer", "ILLinkTreatWarningsAsErrors", "WarningsAsErrors"];

    [TestMethod]
    public void Opt_in_sets_analyzers_and_errors()
    {
        var values = Evaluate("<EnableNativeAot>true</EnableNativeAot>");

        Assert.AreEqual("true", values["IsAotCompatible"]);
        Assert.AreEqual("true", values["EnableTrimAnalyzer"]);
        Assert.AreEqual("true", values["EnableAotAnalyzer"]);
        Assert.AreEqual("true", values["ILLinkTreatWarningsAsErrors"]);
        foreach (var code in new[] { "IL2026", "IL2070", "IL3050", "IL3053" })
        {
            StringAssert.Contains(values["WarningsAsErrors"], code);
        }
    }

    [TestMethod]
    public void Default_leaves_projects_alone()
    {
        var values = Evaluate(string.Empty);

        Assert.AreEqual(string.Empty, values["IsAotCompatible"]);
        Assert.AreEqual(string.Empty, values["WarningsAsErrors"]);
    }

    private static Dictionary<string, string> Evaluate(string body)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"native-aot-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var project = Path.Combine(folder, "probe.proj");
            File.WriteAllText(project, $"""
                <Project>
                  <PropertyGroup>{body}</PropertyGroup>
                  <Import Project="{Path.Combine(RepoRoot(), "props", "NativeAot.targets")}" />
                </Project>
                """);

            var start = new ProcessStartInfo("dotnet", $"msbuild \"{project}\" -getProperty:{string.Join(",", Properties)}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Assert.AreEqual(0, process.ExitCode, output + process.StandardError.ReadToEnd());

            var json = System.Text.Json.JsonDocument.Parse(output).RootElement.GetProperty("Properties");
            return Properties.ToDictionary(name => name, name => json.GetProperty(name).GetString() ?? string.Empty);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "RevitDevTool.slnx")))
        {
            directory = directory.Parent!;
        }

        return directory.FullName;
    }
}

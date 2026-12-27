using AcadDevTool.Settings;
using DevTools.Hosting;
using DevTools.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AcadDevTool.Tests;

[TestClass]
public sealed class HostSettingsTests
{
    private readonly string _folder = Directory.CreateTempSubdirectory("host-settings-").FullName;

    [TestCleanup]
    public void Delete() => Directory.Delete(_folder, recursive: true);

    [TestMethod]
    public void Each_product_starts_from_the_shared_file_then_keeps_its_own()
    {
        var autocad = Load(HostApp.AutoCad);
        autocad.ExecutionConfig.ScriptFolderPaths.Add(_folder);
        autocad.McpRegistryConfig.PythonPaths.Add(_folder);
        autocad.SaveSettings();

        var plant = Load(HostApp.Plant3D);
        CollectionAssert.AreEqual(new[] { _folder }, plant.ExecutionConfig.ScriptFolderPaths);
        CollectionAssert.AreEqual(new[] { _folder }, plant.McpRegistryConfig.PythonPaths);

        plant.ExecutionConfig.ScriptFolderPaths.Clear();
        plant.McpRegistryConfig.PythonPaths.Clear();
        plant.SaveSettings();

        Assert.IsEmpty(Load(HostApp.Plant3D).ExecutionConfig.ScriptFolderPaths);
        Assert.IsEmpty(Load(HostApp.Plant3D).McpRegistryConfig.PythonPaths);
        Assert.HasCount(1, Load(HostApp.AutoCad).ExecutionConfig.ScriptFolderPaths);
        Assert.HasCount(1, Load(HostApp.Civil3D).McpRegistryConfig.PythonPaths);
    }

    private SettingsService Load(HostApp host)
    {
        var options = Options.Create(new PathOptions { SettingsDirectory = _folder, LogsDirectory = _folder });
        var settings = new SettingsService(new FileConfig(options), new HostInfo(host), NullLogger<SettingsService>.Instance);
        settings.LoadSettings();
        return settings;
    }

    private sealed record HostInfo(HostApp Host) : IHostAppInfo
    {
        public string VersionNumber => "2027";
        public string? VersionBuild => null;
        public int ProcessId => 0;
    }
}

using DevTools.Execution.External.Handlers;
using DevTools.Execution.External.Testing;
using DevTools.Hosting;
using DevTools.Ipc;
using DevTools.Utilities;
using System.Reflection;
using System.Text.Json;

namespace DevTools.Execution.Tests;

[TestClass]

public sealed class InstanceRequestHandlerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task InstanceInfo_ReturnsHostVersionAndProcessId()
    {
        var hostInfo = new StubHostAppInfo(HostApp.Revit, "2025");
        var handler = new InstanceRequestHandler(hostInfo);

        var response = await handler.HandleAsync("42", IpcBridgeMethods.HostInfo, null, (_, _) => { }, TestContext.CancellationToken);

        Assert.IsFalse(response.IsError);
        Assert.IsNotNull(response.Result);
        var info = response.Result!.Value.Deserialize<HostInfo>();
        Assert.IsNotNull(info);
        Assert.AreEqual(hostInfo.Host.ToString(), info!.HostApp);
        Assert.AreEqual(hostInfo.VersionNumber, info.VersionNumber);
        Assert.AreEqual(Environment.ProcessId, info.ProcessId);
        Assert.IsFalse(string.IsNullOrWhiteSpace(info.ProductVersion));
        Assert.AreEqual(PytestProtocol.Range, info.Protocols![PytestProtocol.Name]);
        Assert.Contains("\"protocols\":{\"pytest\":{\"current\":1,\"min\":1}}", response.Result.Value.GetRawText(), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Info_reports_addin_version()
    {
        var addin = typeof(Assert).Assembly;
        var expected = addin.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
        AppVersion.UseAddin(addin);
        var handler = new InstanceRequestHandler(new StubHostAppInfo(HostApp.Revit, "2025"));

        var response = await handler.HandleAsync("7", IpcBridgeMethods.HostInfo, null, (_, _) => { }, TestContext.CancellationToken);

        Assert.AreEqual(expected, response.Result!.Value.Deserialize<HostInfo>()!.ProductVersion);
    }

    [TestMethod]
    public async Task UnknownMethod_ReturnsMethodNotFound()
    {
        var handler = new InstanceRequestHandler(new StubHostAppInfo(HostApp.AutoCad, "2026"));

        var response = await handler.HandleAsync("1", "instance/unknown", null, (_, _) => { }, TestContext.CancellationToken);

        Assert.IsTrue(response.IsError);
        Assert.AreEqual(IpcErrorCodes.MethodNotFound, response.ErrorDetail?.Code);
    }

    private sealed class StubHostAppInfo(HostApp host, string version) : IHostAppInfo
    {
        public HostApp Host { get; } = host;
        public string VersionNumber { get; } = version;
        public string? VersionBuild => null;
        public int ProcessId => Environment.ProcessId;
    }
}

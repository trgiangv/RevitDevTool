using Microsoft.Extensions.Logging.Abstractions;
using System.IO.Pipes;

namespace DevTools.Mcp.Client.Tests;

[TestClass]
public sealed class McpPipeScannerScanTests
{
    [TestMethod]
    public void Scan_finds_host_pipes_only()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var host = HostPipeName.FormatMcp("Revit", tag, 4242);
        var test = HostPipeName.FormatTest("Revit", tag, 4242);
        var broken = $"{IpcConstants.McpPipePrefix}_{tag}";
        var other = $"Other_{tag}_2026_4242";
        using var hostPipe = Serve(host);
        using var testPipe = Serve(test);
        using var brokenPipe = Serve(broken);
        using var otherPipe = Serve(other);

        var found = new McpPipeScanner(NullLogger<McpPipeScanner>.Instance).Scan().Where(name => name.Contains(tag, StringComparison.Ordinal)).ToArray();

        Assert.AreSequenceEqual([host], found);
    }

    [TestMethod]
    public void Scan_skips_a_closed_pipe()
    {
        var host = HostPipeName.FormatMcp("Revit", Guid.NewGuid().ToString("N")[..8], 4242);
        Serve(host).Dispose();

        Assert.DoesNotContain(host, new McpPipeScanner(NullLogger<McpPipeScanner>.Instance).Scan());
    }

    private static NamedPipeServerStream Serve(string name) =>
        new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
}

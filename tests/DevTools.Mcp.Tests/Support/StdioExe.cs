using DevTools.Utilities;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using System.Diagnostics;
using System.IO;

namespace DevTools.Mcp.Tests.Support;

internal sealed class StdioExe : IAsyncDisposable
{
    private readonly Process _process;
    private readonly string _dataDirectory;

    private StdioExe(Process process, McpClient client, string shutdownEvent, string dataDirectory)
    {
        _process = process;
        Client = client;
        ShutdownEvent = shutdownEvent;
        _dataDirectory = dataDirectory;
    }

    public McpClient Client { get; }

    public string ShutdownEvent { get; }

    public static async Task<StdioExe> StartAsync(string exePath, CancellationToken cancellationToken)
    {
        var shutdownEvent = $"DevToolsMcp_Test_{Guid.NewGuid():N}";
        var dataDirectory = Path.Combine(Path.GetTempPath(), shutdownEvent);
        var start = new ProcessStartInfo(exePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.Environment[DevTools.Ipc.IpcConstants.McpShutdownEventVariable] = shutdownEvent;
        start.Environment[AppUtils.DataDirectoryVariable] = dataDirectory;

        var process = Process.Start(start)!;
        _ = process.StandardError.ReadToEndAsync(cancellationToken);
        var transport = new StreamClientTransport(process.StandardInput.BaseStream, process.StandardOutput.BaseStream, NullLoggerFactory.Instance);
        var client = await McpClient.CreateAsync(transport, loggerFactory: NullLoggerFactory.Instance, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new StdioExe(process, client, shutdownEvent, dataDirectory);
    }

    public void CloseInput() => _process.StandardInput.Close();

    public async Task<int> WaitForExitAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        await _process.WaitForExitAsync(cancellationToken).WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
        return _process.ExitCode;
    }

    public async ValueTask DisposeAsync()
    {
        try { await Client.DisposeAsync().ConfigureAwait(false); } catch { /* ignore */ }
        if (!_process.HasExited)
            _process.Kill(entireProcessTree: true);

        _process.Dispose();
        try { Directory.Delete(_dataDirectory, recursive: true); } catch { /* ignore */ }
    }
}

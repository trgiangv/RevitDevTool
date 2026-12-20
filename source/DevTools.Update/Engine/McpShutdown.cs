using DevTools.Ipc;
using System.Diagnostics;
using Velopack.Locators;

namespace DevTools.Update.Engine;

public sealed class McpShutdown(Func<IReadOnlyList<int>> running, TimeSpan timeout, string? eventName = null)
{
    private const string McpProcessName = "DevTools.Mcp";

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    public static McpShutdown ForInstall() =>
        new(() => InFolder(VelopackLocator.Current.RootAppDir!), TimeSpan.FromSeconds(5));

    public bool Run()
    {
        Signal();

        var elapsed = Stopwatch.StartNew();
        while (running().Count > 0)
        {
            if (elapsed.Elapsed >= timeout)
                return false;

            Thread.Sleep(PollInterval);
        }

        return true;
    }

    internal static IReadOnlyList<int> InFolder(string folder)
    {
        var processes = Process.GetProcessesByName(McpProcessName);
        try
        {
            return processes.Where(process => IsIn(process, folder)).Select(process => process.Id).ToArray();
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }

    private static bool IsIn(Process process, string folder)
    {
        try
        {
            return process.MainModule!.FileName.StartsWith(folder, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void Signal()
    {
        if (EventWaitHandle.TryOpenExisting(EventName(), out var handle))
            using (handle) handle.Set();
    }

    private string EventName() =>
        eventName ?? (Environment.GetEnvironmentVariable(IpcConstants.McpShutdownEventVariable) is { Length: > 0 } custom ? custom : IpcConstants.McpShutdownEvent);
}

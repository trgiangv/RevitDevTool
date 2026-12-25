using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DevTools.Hosting.Tests;

internal static class LaunchProbe
{
    public const string Middle = "--launch-probe-middle";
    public const string Report = "--launch-probe-report";

    public static string ExePath => Path.ChangeExtension(typeof(LaunchProbe).Assembly.Location, ".exe");

    public static HostProcessStart Launch(string exePath, IReadOnlyList<string> arguments) =>
        new HostLaunchService([new FixedPath(exePath)], [new FixedArguments(arguments)], [])
            .Start(new HostLaunchRequest(HostApp.Revit, "2025", null, null), CancellationToken.None);

    [ModuleInitializer]
    internal static void RunWhenAsked()
    {
        var args = Environment.GetCommandLineArgs();
        if (args.Length < 3)
            return;

        if (args[1] == Middle)
            LaunchLongLivedChild(args[2]);
        else if (args[1] == Report)
            WriteReport(args[2], args.Skip(3));
        else
            return;

        Environment.Exit(0);
    }

    private static void LaunchLongLivedChild(string pidFile)
    {
        var started = Launch(
            Path.Combine(Environment.SystemDirectory, "PING.EXE"),
            ["-n", "60", "127.0.0.1"]);
        File.WriteAllText(pidFile, started.Process.Id.ToString());
    }

    private static void WriteReport(string reportFile, IEnumerable<string> arguments)
    {
        using var self = Process.GetCurrentProcess();
        var info = default(ProcessBasicInformation);
        _ = NtQueryInformationProcess(self.Handle, 0, ref info, Marshal.SizeOf<ProcessBasicInformation>(), out _);
        File.WriteAllLines(reportFile,
        [
            info.InheritedFromUniqueProcessId.ToString(),
            Environment.CurrentDirectory,
            .. arguments,
        ]);
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(
        IntPtr process, int informationClass, ref ProcessBasicInformation information, int length, out int returned);

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessBasicInformation
    {
        public IntPtr ExitStatus;
        public IntPtr PebBaseAddress;
        public IntPtr AffinityMask;
        public IntPtr BasePriority;
        public IntPtr UniqueProcessId;
        public IntPtr InheritedFromUniqueProcessId;
    }

    private sealed class FixedPath(string exePath) : IHostPathResolver
    {
        public bool Supports(HostApp hostApp) => true;

        public string? FindExecutable(HostApp hostApp, string version) => exePath;

        public IReadOnlyList<string> GetInstalledVersions(HostApp hostApp) => ["2025"];
    }

    private sealed class FixedArguments(IReadOnlyList<string> arguments) : IHostArgumentBuilder
    {
        public bool Supports(HostApp hostApp) => true;

        public IReadOnlyList<string> Build(HostLaunchRequest request, string executablePath) => arguments;
    }
}

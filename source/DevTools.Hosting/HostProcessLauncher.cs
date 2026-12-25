using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace DevTools.Hosting;

/// <summary>
/// Starts a host as a direct child that inherits no handle of this process.
/// <see cref="Process.Start(ProcessStartInfo)"/> cannot do that with redirected
/// stdio: every inheritable handle, such as the pipe a caller reads this
/// process through, then stays open for as long as the host runs.
/// </summary>
internal static class HostProcessLauncher
{
    private const uint CreateSuspended = 0x00000004;
    private const int UseStdHandles = 0x00000100;

    public static Process Start(string exePath, IReadOnlyList<string> arguments, string workingDirectory)
    {
        // Std handles stay zero, so a console host cannot pick up this process's pipes either.
        var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Flags = UseStdHandles };
        var commandLine = BuildCommandLine(exePath, arguments);
        if (!CreateProcess(
                exePath, commandLine, IntPtr.Zero, IntPtr.Zero, false,
                CreateSuspended, IntPtr.Zero, workingDirectory, ref startup, out var created))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        try
        {
            return Resume(created);
        }
        finally
        {
            CloseHandle(created.Thread);
            CloseHandle(created.Process);
        }
    }

    /// <summary>
    /// The host is still suspended here, so it cannot exit before the
    /// <see cref="Process"/> holds its own handle.
    /// </summary>
    private static Process Resume(ProcessInformation created)
    {
        var resumed = false;
        try
        {
            var process = Process.GetProcessById(created.ProcessId);
            _ = process.SafeHandle;
            if (ResumeThread(created.Thread) == uint.MaxValue)
                throw new Win32Exception(Marshal.GetLastWin32Error());

            resumed = true;
            return process;
        }
        finally
        {
            if (!resumed)
                TerminateProcess(created.Process, 1);
        }
    }

    private static char[] BuildCommandLine(string exePath, IReadOnlyList<string> arguments)
    {
        var line = new StringBuilder().Append('"').Append(exePath).Append('"');
        foreach (var argument in arguments)
            AppendArgument(line.Append(' '), argument);

        return line.Append('\0').ToString().ToCharArray();
    }

    /// <summary>Quotes by the rules the C runtime and .NET use to split a command line.</summary>
    private static void AppendArgument(StringBuilder line, string argument)
    {
        if (argument.Length > 0 && !argument.Any(c => char.IsWhiteSpace(c) || c == '"'))
        {
            line.Append(argument);
            return;
        }

        line.Append('"');
        var backslashes = 0;
        foreach (var c in argument)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            // Backslashes are literal unless a quote follows them.
            line.Append('\\', c == '"' ? backslashes * 2 + 1 : backslashes).Append(c);
            backslashes = 0;
        }

        line.Append('\\', backslashes * 2).Append('"');
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(
        string applicationName,
        char[] commandLine,
        IntPtr processAttributes,
        IntPtr threadAttributes,
        bool inheritHandles,
        uint creationFlags,
        IntPtr environment,
        string currentDirectory,
        ref StartupInfo startupInfo,
        out ProcessInformation processInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint ResumeThread(IntPtr thread);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr process, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public IntPtr Reserved;
        public IntPtr Desktop;
        public IntPtr Title;
        public int X;
        public int Y;
        public int XSize;
        public int YSize;
        public int XCountChars;
        public int YCountChars;
        public int FillAttribute;
        public int Flags;
        public short ShowWindow;
        public short Reserved2Size;
        public IntPtr Reserved2;
        public IntPtr StdInput;
        public IntPtr StdOutput;
        public IntPtr StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr Process;
        public IntPtr Thread;
        public int ProcessId;
        public int ThreadId;
    }
}

using System.Diagnostics;
using System.Globalization;

namespace DevTools.Testing.Host.Loading;

internal static class ProcessFolders
{
    internal static string Current { get; } = CurrentName();

    internal static string Name(int processId, long startTicks) =>
        processId.ToString(CultureInfo.InvariantCulture) + "-" + startTicks.ToString(CultureInfo.InvariantCulture);

    internal static IReadOnlyList<string> Ended(string root) =>
        Directories(root).Where(HasEnded).ToList();

    internal static void RemoveEndedSessions(string root)
    {
        var session = Path.GetDirectoryName(Path.GetFullPath(root));
        if (!IsSession(session))
            return;

        foreach (var other in Directories(Path.GetDirectoryName(session)!).Where(IsSession))
        {
            if (!string.Equals(other, session, StringComparison.OrdinalIgnoreCase) && OwnersHaveEnded(other))
                RemoveSession(other);
        }
    }

    private static bool IsSession(string? folder) =>
        Guid.TryParseExact(Path.GetFileName(folder), "D", out _);

    private static bool OwnersHaveEnded(string session)
    {
        var owners = Directories(session, "DevTools.*")
            .SelectMany(root => Directories(root))
            .Where(folder => TryParse(folder, out _, out _))
            .ToList();
        return owners.Count > 0 && owners.All(HasEnded);
    }

    private static void RemoveSession(string session)
    {
        try
        {
            RemoveTree(session);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // ignore
        }
    }

    private static void RemoveTree(string folder)
    {
        foreach (var child in Directory.EnumerateDirectories(folder).ToList())
        {
            if (File.GetAttributes(child).HasFlag(FileAttributes.ReparsePoint))
                Directory.Delete(child);
            else
                RemoveTree(child);
        }

        foreach (var file in Directory.EnumerateFiles(folder).ToList())
            File.Delete(file);
        Directory.Delete(folder);
    }

    private static List<string> Directories(string root, string pattern = "*")
    {
        try
        {
            return Directory.EnumerateDirectories(root, pattern).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static string CurrentName()
    {
        using var process = Process.GetCurrentProcess();
        return Name(process.Id, process.StartTime.ToUniversalTime().Ticks);
    }

    private static bool HasEnded(string folder) =>
        TryParse(folder, out var processId, out var startTicks) && !IsRunning(processId, startTicks);

    private static bool TryParse(string folder, out int processId, out long startTicks)
    {
        processId = 0;
        startTicks = 0;
        var parts = Path.GetFileName(folder).Split('-');
        return parts.Length == 2
               && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out processId)
               && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out startTicks);
    }

    private static bool IsRunning(int processId, long startTicks)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.StartTime.ToUniversalTime().Ticks == startTicks;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (Exception)
        {
            return true;
        }
    }
}

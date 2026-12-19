using DevTools.AssemblyIsolation;
using DevTools.Testing.Abstractions.Runtime;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace DevTools.Testing.Host.Loading;

public static class TestingGenerationFiles
{
    public static bool IsManagedIdentity(string path) =>
        TryReadIdentity(path, out var identity) && !IsSatelliteResourceAssembly(identity);

    public static string RequireManagedAssembly(string? assemblyPath)
    {
        if (string.IsNullOrWhiteSpace(assemblyPath))
            throw new TestingGenerationBuildException("Assembly path is required.");

        var fullPath = Path.GetFullPath(assemblyPath);
        if (!File.Exists(fullPath))
            throw new TestingGenerationBuildException($"Assembly not found: {fullPath}");
        if (!TryReadIdentity(fullPath, out _))
            throw new TestingGenerationBuildException($"Failed to read assembly metadata: {fullPath}");

        return fullPath;
    }

    public static string GetRelativePath(string relativeTo, string path)
    {
        var relativeToUri = new Uri(AppendDirectorySeparator(relativeTo));
        var pathUri = new Uri(path);
        var relativeUri = relativeToUri.MakeRelativeUri(pathUri);
        return Uri.UnescapeDataString(
            relativeUri.ToString().Replace('/', Path.DirectorySeparatorChar));
    }

    public static bool IsVolatileGenerationOutput(string relativePath)
    {
        var root = relativePath.Split('\\')[0];
        if (root.Equals("Log", StringComparison.OrdinalIgnoreCase)
            || root.Equals("TestResults", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var extension = Path.GetExtension(relativePath);
        return extension.Equals(".diag", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".log", StringComparison.OrdinalIgnoreCase);
    }

    private static string AppendDirectorySeparator(string path)
    {
        if (!path.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
            && !path.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal))
        {
            return path + Path.DirectorySeparatorChar;
        }

        return path;
    }

    /// <summary>
    /// Lists the output's files for a generation, reading each assembly's metadata once:
    /// the shared testing contract and volatile outputs are left out, and the managed
    /// identities are returned with the files.
    /// </summary>
    public static (IReadOnlyList<(string SourcePath, string RelativePath)> Files, IReadOnlyCollection<string> ManagedRelativePaths) ScanOutputDirectory(string outputDirectory)
    {
        outputDirectory = Path.GetFullPath(outputDirectory);
        var files = new List<(string SourcePath, string RelativePath)>();
        var managed = new List<string>();
        foreach (var path in Directory.EnumerateFiles(outputDirectory, "*", SearchOption.AllDirectories))
        {
            var relativePath = GetRelativePath(outputDirectory, path);
            if (IsVolatileGenerationOutput(relativePath))
                continue;

            if (TryReadIdentity(path, out var identity))
            {
                if (IsSharedTestingContract(identity))
                    continue;
                if (!IsSatelliteResourceAssembly(identity))
                    managed.Add(relativePath);
            }

            files.Add((path, relativePath));
        }

        files.Sort(static (left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.RelativePath, right.RelativePath));
        return (files, managed);
    }

    private static bool TryReadIdentity(string path, [NotNullWhen(true)] out AssemblyName? identity)
    {
        identity = null;
        var extension = Path.GetExtension(path);
        if (!extension.Equals(".dll", StringComparison.OrdinalIgnoreCase)
            && !extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return ManagedAssembly.TryGetName(path, out identity) && !string.IsNullOrWhiteSpace(identity.Name);
    }

    private static bool IsSharedTestingContract(AssemblyName identity) =>
        string.Equals(
            identity.Name,
            typeof(ITestingRuntimeSession).Assembly.GetName().Name,
            StringComparison.OrdinalIgnoreCase);

    private static bool IsSatelliteResourceAssembly(AssemblyName identity) =>
        identity.Name?.EndsWith(".resources", StringComparison.OrdinalIgnoreCase) == true
        && !string.IsNullOrWhiteSpace(identity.CultureName);
}

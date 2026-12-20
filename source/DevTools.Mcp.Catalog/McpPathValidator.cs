using DevTools.Execution.Abstractions;
using DevTools.Mcp.Core.Models;
using DevTools.Settings.Configs;
using Microsoft.Extensions.Logging;
using ZLogger;

namespace DevTools.Mcp;

public static class McpPathValidator
{
    public const string PythonToolPattern = "*mcp.py";
    private const string DotnetToolPattern = ".dll";

    public static ExecutionMode ClassifyInputPath(string path)
    {
        if (IsValidAssemblyPath(path))
            return ExecutionMode.Dotnet;
        if (IsValidPythonPath(path))
            return ExecutionMode.Python;

        return ExecutionMode.Unsupported;
    }

    public static bool IsValidAssemblyPath(string? path)
    {
        if (path is null || string.IsNullOrWhiteSpace(path))
            return false;
        return File.Exists(path)
            && string.Equals(Path.GetExtension(path), DotnetToolPattern, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsValidPythonPath(string? path)
    {
        if (path is null || string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return false;
        return Directory.EnumerateFiles(path, PythonToolPattern, SearchOption.AllDirectories).Any();
    }

    public static bool PathProducesCatalogItems(string path, ExecutionMode mode, RegistryCatalog catalog)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var normalized = NormalizePath(path);
        return catalog.Tools.Any(t => t.Binding.SourceKind == mode && IsItemFromPath(normalized, t.Binding.SourcePath))
            || catalog.Resources.Any(t => t.Binding.SourceKind == mode && IsItemFromPath(normalized, t.Binding.SourcePath));
    }

    public static bool BelongsTo(string path, PrimitiveBinding binding)
    {
        var mode = string.Equals(Path.GetExtension(path), DotnetToolPattern, StringComparison.OrdinalIgnoreCase)
            ? ExecutionMode.Dotnet
            : ExecutionMode.Python;
        return binding.SourceKind == mode && IsItemFromPath(NormalizePath(path), binding.SourcePath);
    }

    public static bool IsSamePath(string left, string right) =>
        string.Equals(NormalizePath(left), NormalizePath(right), StringComparison.OrdinalIgnoreCase);

    private static bool IsItemFromPath(string configuredPath, string? itemSourcePath)
    {
        if (itemSourcePath is null || string.IsNullOrWhiteSpace(itemSourcePath))
            return false;

        var normalizedItem = NormalizePath(itemSourcePath);
        if (string.Equals(configuredPath, normalizedItem, StringComparison.OrdinalIgnoreCase))
            return true;

        if (!Directory.Exists(configuredPath))
            return false;

        var withSep = configuredPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return normalizedItem.StartsWith(withSep, StringComparison.OrdinalIgnoreCase);
    }

    private static void RemoveInvalidPaths(
        List<string> paths,
        ExecutionMode mode,
        RegistryCatalog catalog,
        ILogger? logger = null)
    {
        for (var i = paths.Count - 1; i >= 0; i--)
        {
            if (PathProducesCatalogItems(paths[i], mode, catalog))
                continue;

            logger?.ZLogInformation($"Remove saved {mode.ToString()} path '{paths[i]}' because it loaded no primitives.");
            paths.RemoveAt(i);
        }
    }

    public static void PruneInvalidConfiguredPaths(
        McpRegistryConfig config,
        RegistryCatalog loadedCatalog,
        ILogger? logger = null)
    {
        RemoveInvalidPaths(config.DotnetPaths, ExecutionMode.Dotnet, loadedCatalog, logger);
        RemoveInvalidPaths(config.PythonPaths, ExecutionMode.Python, loadedCatalog, logger);
    }

    private static string NormalizePath(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    public static void AddDistinct(List<string> paths, string path)
    {
        if (!paths.Contains(path, StringComparer.OrdinalIgnoreCase))
            paths.Add(path);
    }

    public static List<string> ResolvePaths(IEnumerable<string> paths, Func<string?, bool> validator) =>
        paths
            .Where(validator)
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
}

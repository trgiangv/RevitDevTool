using DevTools.Execution.Abstractions;
using DevTools.Mcp.Core.Catalog;
using DevTools.Mcp.Core.Models;
using DevTools.Settings;
using ModelContextProtocol.Protocol;

namespace DevTools.Mcp;

public sealed class McpCatalogStore(ICatalogLoader catalogLoader, ISettingsService settingsService)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, RegisteredTool> _byToolId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, RegisteredResource> _byResourceId = new(StringComparer.OrdinalIgnoreCase);
    private string? _contentHash;
    private int _load;
    public event EventHandler? CatalogChanged;

    public IReadOnlyList<RegisteredTool> RegisteredTools { get; private set; } = [];
    public IReadOnlyDictionary<string, string> LoadFailures { get; private set; } = RegistryCatalog.Empty.Failures;
    public IReadOnlyList<RegisteredResource> ResourceCatalog { get; private set; } = [];

    public List<Tool> GetToolDescriptors() =>
        RegisteredTools.Select(tool => tool.Descriptor).ToList();

    public List<Resource> GetResourceDescriptors() =>
        ResourceCatalog.Where(r => r.Descriptor is not null).Select(r => r.Descriptor!).ToList();

    public List<ResourceTemplate> GetResourceTemplateDescriptors() =>
        ResourceCatalog.Where(r => r.TemplateDescriptor is not null).Select(r => r.TemplateDescriptor!).ToList();

    public IReadOnlyList<string> ToolsetPaths =>
        [.. settingsService.McpRegistryConfig.DotnetPaths, .. settingsService.McpRegistryConfig.PythonPaths];

    public async Task ReloadAsync()
    {
        var config = settingsService.McpRegistryConfig;
        var load = Interlocked.Increment(ref _load);
        var dotnet = config.DotnetPaths.ToList();
        var python = config.PythonPaths.ToList();
        var loaded = await Task.Run(() => catalogLoader.LoadCatalog(dotnet, python)).ConfigureAwait(false);

        lock (_gate)
        {
            if (load != Volatile.Read(ref _load))
                return;

            var saved = ToolsetPaths;
            McpPathValidator.PruneInvalidConfiguredPaths(config, loaded);
            ApplyLoadedCatalog(loaded);
            SaveIfPathsChanged(saved);
        }

        CatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<ToolsetChange> AddPathAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return ToolsetChange.Unsupported;

        var normalizedPath = Path.GetFullPath(path);
        var inputKind = McpPathValidator.ClassifyInputPath(normalizedPath);
        if (inputKind == ExecutionMode.Unsupported)
            return ToolsetChange.Unsupported;

        var config = settingsService.McpRegistryConfig;
        var load = Interlocked.Increment(ref _load);
        List<string> dotnetCandidates;
        List<string> pythonCandidates;
        bool registered;
        lock (_gate)
        {
            registered = ToolsetPaths.Any(p => McpPathValidator.IsSamePath(p, normalizedPath));
            dotnetCandidates = config.DotnetPaths.ToList();
            pythonCandidates = config.PythonPaths.ToList();
        }

        if (inputKind == ExecutionMode.Dotnet)
            McpPathValidator.AddDistinct(dotnetCandidates, normalizedPath);
        else
            McpPathValidator.AddDistinct(pythonCandidates, normalizedPath);

        var loaded = await Task.Run(() => catalogLoader.LoadCatalog(dotnetCandidates, pythonCandidates)).ConfigureAwait(false);
        var applied = false;
        lock (_gate)
        {
            var saved = ToolsetPaths;
            PersistAcceptedPath(inputKind, normalizedPath, loaded);
            if (load == Volatile.Read(ref _load))
            {
                ApplyLoadedCatalog(loaded);
                McpPathValidator.PruneInvalidConfiguredPaths(config, loaded);
                applied = true;
            }

            SaveIfPathsChanged(saved);
        }

        if (applied)
            CatalogChanged?.Invoke(this, EventArgs.Empty);

        return !McpPathValidator.PathProducesCatalogItems(normalizedPath, inputKind, loaded)
            ? ToolsetChange.NoItems
            : registered ? ToolsetChange.Reloaded : ToolsetChange.Added;
    }

    public async Task<ToolsetChange> RemovePathAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return ToolsetChange.NotRegistered;

        var config = settingsService.McpRegistryConfig;
        int load;
        List<string> dotnet;
        List<string> python;
        lock (_gate)
        {
            var removed = config.DotnetPaths.RemoveAll(p => McpPathValidator.IsSamePath(p, path))
                          + config.PythonPaths.RemoveAll(p => McpPathValidator.IsSamePath(p, path));
            if (removed == 0)
                return ToolsetChange.NotRegistered;

            settingsService.SaveSettings();
            load = Interlocked.Increment(ref _load);
            dotnet = config.DotnetPaths.ToList();
            python = config.PythonPaths.ToList();
        }

        var loaded = await Task.Run(() => catalogLoader.LoadCatalog(dotnet, python)).ConfigureAwait(false);
        lock (_gate)
        {
            if (load != Volatile.Read(ref _load))
                return ToolsetChange.Removed;

            ApplyLoadedCatalog(loaded);
        }

        CatalogChanged?.Invoke(this, EventArgs.Empty);
        return ToolsetChange.Removed;
    }

    public bool TryGetTool(string? toolId, string? toolName, out RegisteredTool? tool)
    {
        var tools = RegisteredTools;
        tool = tools.FirstOrDefault(item => toolId is not null && string.Equals(item.Id, toolId, StringComparison.OrdinalIgnoreCase))
               ?? tools.FirstOrDefault(item => toolName is not null && string.Equals(item.Descriptor.Name, toolName, StringComparison.OrdinalIgnoreCase));
        return tool is not null;
    }

    public IReadOnlyList<RegisteredTool> EnsureLoaded()
    {
        int load;
        lock (_gate)
        {
            if (HasLoadedCatalog())
                return RegisteredTools;

            load = Volatile.Read(ref _load);
        }

        var catalog = catalogLoader.LoadCatalog(
            settingsService.McpRegistryConfig.DotnetPaths.ToList(),
            settingsService.McpRegistryConfig.PythonPaths.ToList());

        lock (_gate)
        {
            if (load == Volatile.Read(ref _load) && !HasLoadedCatalog())
                TryApplyCatalog(catalog);

            return RegisteredTools;
        }
    }

    private void ApplyLoadedCatalog(RegistryCatalog catalog)
    {
        ApplyCatalog(catalog);
        _contentHash = McpCatalogHash.Compute(catalog);
    }

    private void SaveIfPathsChanged(IReadOnlyList<string> saved)
    {
        if (!saved.SequenceEqual(ToolsetPaths, StringComparer.OrdinalIgnoreCase))
            settingsService.SaveSettings();
    }

    private bool HasLoadedCatalog()
    {
        if (RegisteredTools.Count == 0 && ResourceCatalog.Count == 0)
            return false;

        return RegisteredTools.Count == _byToolId.Count
               && ResourceCatalog.Count == _byResourceId.Count
               && RegisteredTools.All(tool => _byToolId.ContainsKey(tool.Id))
               && ResourceCatalog.All(resource => _byResourceId.ContainsKey(resource.Id));
    }

    private void TryApplyCatalog(RegistryCatalog catalog)
    {
        var hash = McpCatalogHash.Compute(catalog);
        if (CatalogIdsMatch(catalog) && string.Equals(_contentHash, hash, StringComparison.Ordinal))
            return;

        ApplyCatalog(catalog);
        _contentHash = hash;
    }

    private bool CatalogIdsMatch(RegistryCatalog catalog) =>
        RegisteredTools.Count == catalog.Tools.Count
        && ResourceCatalog.Count == catalog.Resources.Count
        && catalog.Tools.All(tool => _byToolId.ContainsKey(tool.Id))
        && catalog.Resources.All(resource => _byResourceId.ContainsKey(resource.Id));

    private void ApplyCatalog(RegistryCatalog catalog)
    {
        LoadFailures = catalog.Failures;
        _byToolId.Clear();
        _byResourceId.Clear();
        foreach (var tool in catalog.Tools)
            _byToolId[tool.Id] = tool;
        foreach (var resource in catalog.Resources)
            _byResourceId[resource.Id] = resource;

        RegisteredTools = catalog.Tools;
        ResourceCatalog = catalog.Resources;
    }

    private void PersistAcceptedPath(ExecutionMode kind, string normalizedPath, RegistryCatalog loadedCatalog)
    {
        switch (kind)
        {
            case ExecutionMode.Dotnet when McpPathValidator.PathProducesCatalogItems(normalizedPath, ExecutionMode.Dotnet, loadedCatalog):
                McpPathValidator.AddDistinct(settingsService.McpRegistryConfig.DotnetPaths, normalizedPath);
                break;
            case ExecutionMode.Python when McpPathValidator.PathProducesCatalogItems(normalizedPath, ExecutionMode.Python, loadedCatalog):
                McpPathValidator.AddDistinct(settingsService.McpRegistryConfig.PythonPaths, normalizedPath);
                break;
        }
    }
}

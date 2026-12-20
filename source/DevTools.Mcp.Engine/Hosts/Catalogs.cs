using DevTools.Mcp.Engine.Search;

namespace DevTools.Mcp.Engine.Hosts;

public sealed class Catalogs
{
    private static readonly PrimitiveType[] AllTypes = Enum.GetValues<PrimitiveType>();
    private readonly Lock _lock = new();
    private readonly Dictionary<int, HostCatalog> _catalogs = new();
    private readonly SearchIndex _index = new();

    public void Replace(HostCatalog catalog)
    {
        lock (_lock)
        {
            _catalogs[catalog.ProcessId] = catalog;
            RebuildIndex();
        }
    }

    public bool Remove(int processId)
    {
        lock (_lock)
        {
            if (!_catalogs.Remove(processId))
                return false;
            RebuildIndex();
            return true;
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _catalogs.Clear();
            _index.Rebuild([]);
        }
    }

    public IReadOnlyList<HostCatalog> List()
    {
        lock (_lock)
            return _catalogs.Values.OrderBy(catalog => catalog.ProcessId).ToArray();
    }

    public IReadOnlyList<CatalogItem> Search(
        string? query,
        IReadOnlyCollection<PrimitiveType>? types = null,
        int? processId = null,
        int limit = 50)
    {
        limit = Math.Clamp(limit <= 0 ? 50 : limit, 1, 500);
        lock (_lock)
        {
            if (string.IsNullOrWhiteSpace(query))
                return [];

            return _index.Search(query.Trim(), processId, types, limit);
        }
    }

    public IReadOnlyList<CatalogItem> FindMatches(string name, int? processId = null, PrimitiveType? type = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            return [];

        IReadOnlyCollection<PrimitiveType> types = type is null ? AllTypes : [type.Value];
        lock (_lock)
        {
            return EnumerateItems(processId, types)
                .Where(item => NameEquals(item, name))
                .ToArray();
        }
    }

    private static bool NameEquals(CatalogItem item, string name) =>
        string.Equals(item.Target, name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(item.Resource?.Name, name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(item.ResourceTemplate?.Name, name, StringComparison.OrdinalIgnoreCase);

    private void RebuildIndex() => _index.Rebuild(EnumerateItems(null, AllTypes));

    private IEnumerable<CatalogItem> EnumerateItems(int? processId, IReadOnlyCollection<PrimitiveType> types) =>
        _catalogs.Values
            .Where(catalog => processId is null || catalog.ProcessId == processId)
            .OrderBy(catalog => catalog.ProcessId)
            .SelectMany(catalog => types.SelectMany(type => ItemsOfType(catalog, type)));

    private static IEnumerable<CatalogItem> ItemsOfType(HostCatalog catalog, PrimitiveType type) => type switch
    {
        PrimitiveType.Tool => catalog.Tools.Select(tool => new CatalogItem(PrimitiveType.Tool, tool.Name, tool.Description, catalog.ProcessId, catalog.Info, Tool: tool)),
        PrimitiveType.Resource => catalog.Resources.Select(resource => new CatalogItem(PrimitiveType.Resource, resource.Uri, resource.Description, catalog.ProcessId, catalog.Info, Resource: resource)),
        PrimitiveType.ResourceTemplate => catalog.ResourceTemplates.Select(template => new CatalogItem(PrimitiveType.ResourceTemplate, template.UriTemplate, template.Description, catalog.ProcessId, catalog.Info, ResourceTemplate: template)),
        _ => []
    };
}

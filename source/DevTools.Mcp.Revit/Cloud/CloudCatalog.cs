using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
#if NETFRAMEWORK
using System.Net.Http;
#endif

namespace DevTools.Mcp.Revit.Cloud;

internal sealed record CloudProject(string HubId, string Hub, string Region, string Id, string Name);

internal sealed record CloudModel(
    string Name, CloudProject Project, Guid ProjectGuid, Guid ModelGuid, int? Year, bool Workshared, DateTimeOffset? Modified);

internal sealed class CloudCatalog(HttpClient http, string token)
{
    private static readonly Uri Service = new("https://developer.api.autodesk.com/");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly List<string> _skipped = [];

    public IReadOnlyList<string> Skipped => _skipped;

    public async Task<IReadOnlyList<CloudProject>> ProjectsAsync(CancellationToken ct)
    {
        var projects = new List<CloudProject>();
        var hubs = await ListAsync("project/v1/hubs", "hubs", ct).ConfigureAwait(false);
        foreach (var hub in hubs.Where(hub => hub.Id.StartsWith("b.", StringComparison.Ordinal)))
        {
            var name = hub.Attributes?.Name ?? hub.Id;
            var items = await ListAsync($"project/v1/hubs/{Escape(hub.Id)}/projects", name, ct).ConfigureAwait(false);
            projects.AddRange(items.Select(item =>
                new CloudProject(hub.Id, name, hub.Attributes?.Region ?? "", item.Id, item.Attributes?.Name ?? item.Id)));
        }

        return projects;
    }

    public async Task<IReadOnlyList<CloudModel>> ModelsAsync(CloudProject project, CancellationToken ct)
    {
        var models = new Dictionary<Guid, CloudModel>();
        var folders = await ListAsync(
            $"project/v1/hubs/{Escape(project.HubId)}/projects/{Escape(project.Id)}/topFolders", project.Name, ct).ConfigureAwait(false);
        foreach (var folder in folders)
        {
            var versions = await ListAsync(
                $"data/v1/projects/{Escape(project.Id)}/folders/{Escape(folder.Id)}/search?filter[fileType]=rvt",
                $"{project.Name}/{folder.Attributes?.Name}", ct).ConfigureAwait(false);
            foreach (var version in versions)
            {
                if (Model(version.Attributes, project) is { } model)
                    models[model.ModelGuid] = model;
            }
        }

        return [.. models.Values];
    }

    private static CloudModel? Model(Attributes? version, CloudProject project) =>
        version?.Extension?.Data is { } data
        && Guid.TryParse(data.ProjectGuid, out var projectGuid)
        && Guid.TryParse(data.ModelGuid, out var modelGuid)
            ? new CloudModel(
                version.DisplayName ?? "", project, projectGuid, modelGuid,
                data.RevitProjectVersion, data.ModelType == "multiuser", version.LastModifiedTime)
            : null;

    private async Task<List<Item>> ListAsync(string path, string name, CancellationToken ct)
    {
        var items = new List<Item>();
        var url = new Uri(Service, path);
        while (url is not null)
        {
            if (await GetAsync(url, ct).ConfigureAwait(false) is not { } page)
            {
                _skipped.Add(name);
                break;
            }

            items.AddRange(page.Data ?? []);
            url = page.Links?.Next?.Href is { Length: > 0 } next ? new Uri(Service, next) : null;
        }

        return items;
    }

    private async Task<Page?> GetAsync(Uri url, CancellationToken ct)
    {
        if (url.Host != Service.Host || url.Scheme != Service.Scheme)
            throw new HttpRequestException("Autodesk Docs answered with a link to another server.");

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
            return null;

        return !response.IsSuccessStatusCode
            ? throw new HttpRequestException($"Autodesk Docs answered {(int)response.StatusCode} {response.ReasonPhrase}.")
            : JsonSerializer.Deserialize<Page>(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false), Json);
    }

    private static string Escape(string id) => Uri.EscapeDataString(id);

    private sealed record Page(List<Item>? Data, Links? Links);

    [UsedImplicitly]
    private sealed record Links(Link? Next);

    [UsedImplicitly]
    private sealed record Link(string? Href);

    [UsedImplicitly]
    private sealed record Item(string Id, Attributes? Attributes);

    [UsedImplicitly]
    private sealed record Attributes(
        string? Name, string? DisplayName, string? Region, DateTimeOffset? LastModifiedTime, Extension? Extension);

    [UsedImplicitly]
    private sealed record Extension(ModelData? Data);

    [UsedImplicitly]
    private sealed record ModelData(string? ProjectGuid, string? ModelGuid, int? RevitProjectVersion, string? ModelType);
}

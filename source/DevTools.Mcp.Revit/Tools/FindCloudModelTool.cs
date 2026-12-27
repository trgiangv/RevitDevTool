using DevTools.Execution.Abstractions;
using DevTools.Mcp.Core.Protocol;
using DevTools.Mcp.Core.Utils;
using DevTools.Mcp.Providers;
using DevTools.Mcp.Revit.Cloud;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using RevitDevTool.Core;
using System.ComponentModel;
using System.Reflection;
using System.Text.Json.Serialization;
#if NETFRAMEWORK
using System.Net.Http;
#endif

namespace DevTools.Mcp.Revit.Tools;

public sealed class FindCloudModelTool : IBuiltInMcpTool
{
    public const string ToolDescription =
        """
        Find Revit cloud models in Autodesk Docs/Forma by project and model name, with the Autodesk account signed in to the host.

        Each match has the path that open_document takes, the project, the release year, and the last change.
        With at most 5 matches, a workshared model also has the names of its user worksets, for the worksets argument of open_document. failures says what could not be read.
        Open a model in a host of its own year: a newer host upgrades it.
        skipped names the hubs, projects, and folders this account cannot read.

        Only cloud models are listed. An .rvt uploaded as a plain file has no cloud path.
        """;

    private const int MaxProjects = 5;
    private const int MaxListed = 50;
    private const int MaxWithWorksets = 5;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    private readonly IHostContextExecutor _hostContext;

    public FindCloudModelTool(IHostContextExecutor hostContext)
    {
        _hostContext = hostContext;
        ServerTool = McpServerTool.Create(
            FindAsync,
            new McpServerToolCreateOptions
            {
                Name = McpSpecKeys.Tool.FindCloudModel,
                Title = "Find Cloud Model",
                Description = ToolDescription,
                ReadOnly = true,
                Destructive = false,
                OpenWorld = true
            });
    }

    public string Name => McpSpecKeys.Tool.FindCloudModel;
    public McpServerTool ServerTool { get; }

    private async Task<CallToolResult> FindAsync(
        [Description("Project name or a part of it. Empty lists the project names.")] string? project = null,
        [Description("Model name or a part of it. Empty lists every cloud model of the project.")] string? model = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var token = await _hostContext.ExecuteAsync(AutodeskAuth.ReadToken, cancellationToken).ConfigureAwait(false);
            return await SearchAsync(new CloudCatalog(Http, token), project, model, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return ToolHelpers.ErrorResult(ex is TargetInvocationException { InnerException: { } inner } ? inner.Message : ex.Message);
        }
    }

    private async Task<CallToolResult> SearchAsync(
        CloudCatalog catalog, string? project, string? model, CancellationToken ct)
    {
        var all = await catalog.ProjectsAsync(ct).ConfigureAwait(false);
        var projects = Named(all, project, item => item.Name);
        if (string.IsNullOrWhiteSpace(project) || projects.Count is 0 or > MaxProjects)
        {
            var names = projects.Count == 0 ? all : projects;
            return ToolHelpers.Result(new
            {
                message = projects.Count == 0 ? $"No project matches '{project}'." : "Call again with one of these projects.",
                total = names.Count,
                projects = names.Take(MaxListed).Select(item => new { name = item.Name, hub = item.Hub }),
                skipped = catalog.Skipped
            });
        }

        var models = new List<CloudModel>();
        foreach (var item in projects)
            models.AddRange(await catalog.ModelsAsync(item, ct).ConfigureAwait(false));

        var matches = Named(models, model, item => item.Name);
        var withWorksets = matches.Count <= MaxWithWorksets;
        var listed = new List<Match>();
        foreach (var item in matches.Take(MaxListed))
            listed.Add(await DescribeAsync(item, withWorksets && item.Workshared, ct).ConfigureAwait(false));

        return ToolHelpers.Result(new { total = matches.Count, models = listed, skipped = catalog.Skipped });
    }

    private async Task<Match> DescribeAsync(CloudModel model, bool withWorksets, CancellationToken ct)
    {
        var path = DocumentPath.OfCloud(model.Project.Region, model.ProjectGuid, model.ModelGuid);
        var match = new Match(model.Name, model.Project.Name, path, model.Year, model.Workshared, model.Modified);
        if (!withWorksets)
            return match;

        try
        {
            var names = await _hostContext.ExecuteAsync(() => UserWorksets.Names(DocumentPath.Parse(path)), ct).ConfigureAwait(false);
            return match with { Worksets = names };
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            return match with { Failures = [$"Worksets not read: {ex.Message}"] };
        }
    }

    private static IReadOnlyList<T> Named<T>(IReadOnlyList<T> items, string? text, Func<T, string> name)
    {
        var wanted = text?.Trim() ?? "";
        var exact = items.Where(item => string.Equals(name(item), wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        return exact.Count > 0
            ? exact
            : [.. items.Where(item => name(item).Contains(wanted, StringComparison.OrdinalIgnoreCase))];
    }

    [UsedImplicitly]
    private sealed record Match(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("project")] string Project,
        [property: JsonPropertyName("path")] string Path,
        [property: JsonPropertyName("year")] int? Year,
        [property: JsonPropertyName("workshared")] bool Workshared,
        [property: JsonPropertyName("modified")] DateTimeOffset? Modified,
        [property: JsonPropertyName("worksets")] IReadOnlyList<string>? Worksets = null,
        [property: JsonPropertyName("failures")] IReadOnlyList<string>? Failures = null);
}

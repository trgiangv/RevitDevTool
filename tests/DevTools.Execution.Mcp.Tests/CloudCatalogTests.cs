using DevTools.Mcp.Revit.Cloud;
using System.Net;

namespace DevTools.Execution.Tests;

[TestClass]
public sealed class CloudCatalogTests
{
    private const string Hubs =
        """{"data":[{"id":"a.personal","attributes":{"name":"Mine","region":"US"}},{"id":"b.hub","attributes":{"name":"Hub","region":"EMEA"}}]}""";
    private const string Model =
        """{"attributes":{"displayName":"Tower.rvt","extension":{"data":{"modelType":"multiuser","revitProjectVersion":2026,"projectGuid":"11111111-1111-1111-1111-111111111111","modelGuid":"22222222-2222-2222-2222-222222222222"}}}}""";
    private const string PlainFile = """{"attributes":{"displayName":"Upload.rvt","extension":{"data":{}}}}""";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Finds_cloud_models_across_pages()
    {
        using var http = new HttpClient(new Replies(new()
        {
            ["/project/v1/hubs"] = Hubs,
            ["/project/v1/hubs/b.hub/projects"] = """{"data":[{"id":"b.p1","attributes":{"name":"Tower"}}]}""",
            ["/project/v1/hubs/b.hub/projects/b.p1/topFolders"] = """{"data":[{"id":"f1","attributes":{"name":"Files"}},{"id":"secret","attributes":{"name":"Secret"}}]}""",
            ["/data/v1/projects/b.p1/folders/f1/search"] = $$"""{"data":[{{PlainFile}}],"links":{"next":{"href":"https://developer.api.autodesk.com/page2"} } }""",
            ["/page2"] = $$"""{"data":[{{Model}}]}"""
        }));
        var catalog = new CloudCatalog(http, "token");

        var project = (await catalog.ProjectsAsync(TestContext.CancellationToken)).Single();
        var model = (await catalog.ModelsAsync(project, TestContext.CancellationToken)).Single();

        Assert.AreEqual("EMEA", project.Region);
        Assert.AreEqual("Tower.rvt", model.Name);
        Assert.AreEqual(2026, model.Year);
        Assert.IsTrue(model.Workshared);
        Assert.AreEqual("Tower/Secret", catalog.Skipped.Single());
    }

    [TestMethod]
    public async Task Token_stays_with_autodesk()
    {
        var replies = new Replies(new() { ["/project/v1/hubs"] = """{"data":[],"links":{"next":{"href":"https://example.com/page2"}}}""" });
        using var http = new HttpClient(replies);

        await Assert.ThrowsExactlyAsync<HttpRequestException>(
            () => new CloudCatalog(http, "token").ProjectsAsync(TestContext.CancellationToken));

        Assert.AreEqual(1, replies.Count);
    }

    private sealed class Replies(Dictionary<string, string> bodies) : HttpMessageHandler
    {
        public int Count { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            Assert.AreEqual("token", request.Headers.Authorization?.Parameter);
            return Task.FromResult(bodies.TryGetValue(request.RequestUri!.AbsolutePath, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }
                : new HttpResponseMessage(HttpStatusCode.Forbidden));
        }
    }
}

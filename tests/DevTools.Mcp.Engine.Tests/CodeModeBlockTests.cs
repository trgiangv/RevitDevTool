using DevTools.Mcp.Engine.Code;
using DevTools.Mcp.Engine.Tests.Support;
using ModelContextProtocol.Protocol;
using System.Text.Json;

namespace DevTools.Mcp.Engine.Tests;

[TestClass]
public sealed class CodeModeBlockTests
{
    [TestMethod]
    public async Task ReturnedImageBlock_StaysAnImage()
    {
        var result = await new ScriptHost().RunAsync("""return { type: "image", data: "AQID", mimeType: "image/png" };""");

        var image = Assert.IsInstanceOfType<ImageContentBlock>(result.Content.Single());
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, image.DecodedData.ToArray());
    }

    [TestMethod]
    public async Task ReturnedAudioBlock_StaysAudio()
    {
        var result = await new ScriptHost().RunAsync("""return { type: "audio", data: "CQg=", mimeType: "audio/wav" };""");

        Assert.IsInstanceOfType<AudioContentBlock>(result.Content.Single());
    }

    [TestMethod]
    public async Task InvokedImageResult_PassesThrough()
    {
        var shot = new CallToolResult { Content = [ImageContentBlock.FromBytes(new byte[] { 7, 8 }, "image/png")] };
        var host = new ScriptHost().Add(7, "view_screenshot", _ => shot);

        var result = await host.RunAsync("""return await invoke("view_screenshot", null, 7);""");

        var image = Assert.IsInstanceOfType<ImageContentBlock>(result.Content.Single());
        CollectionAssert.AreEqual(new byte[] { 7, 8 }, image.DecodedData.ToArray());
    }

    [TestMethod]
    public async Task ReadBlob_StaysABlob()
    {
        var read = new ReadResourceResult
        {
            Contents = [BlobResourceContents.FromBytes(new byte[] { 4, 5 }, "revit://version", "application/octet-stream")],
        };
        var host = new ScriptHost().Add(7, "ping", _ => new CallToolResult(), onRead: _ => read);

        var result = await host.RunAsync("""return await read("revit://version", null, 7);""");

        var embedded = Assert.IsInstanceOfType<EmbeddedResourceBlock>(result.Content.Single());
        Assert.IsInstanceOfType<BlobResourceContents>(embedded.Resource);
    }

    [TestMethod]
    public async Task ReadText_ReturnsTheContents()
    {
        var read = new ReadResourceResult { Contents = [new TextResourceContents { Uri = "revit://version", Text = "2026" }] };
        var host = new ScriptHost().Add(7, "ping", _ => new CallToolResult(), onRead: _ => read);

        var result = await host.RunAsync("""const r = await read("revit://version", null, 7); return r.contents[0].text;""");

        Assert.AreEqual("2026", result.Content.OfType<TextContentBlock>().Single().Text);
    }

    [TestMethod]
    public async Task ReadOfATool_Fails()
    {
        var host = new ScriptHost().Add(7, "ping", _ => new CallToolResult());

        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            host.RunJsonAsync("""return await read("ping", null, 7);"""));

        StringAssert.Contains(error.Message, "is a tool");
    }

    [TestMethod]
    public async Task PlainObject_IsJsonText()
    {
        var result = await new ScriptHost().RunAsync("""return { type: "wall", count: 3 };""");

        var text = Assert.IsInstanceOfType<TextContentBlock>(result.Content.Single());
        StringAssert.Contains(text.Text, "wall");
    }

    [TestMethod]
    public async Task LargeText_KeepsHeadTailAndSavesTheFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "code-mode-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new CodeModeResultStore(directory, 1);
            var host = new ScriptHost();

            var result = await host.RunAsync("""return "a".repeat(30000) + "b".repeat(30000);""", store);

            var text = Assert.IsInstanceOfType<TextContentBlock>(result.Content.Single()).Text;
            StringAssert.StartsWith(text, "aaaa");
            StringAssert.Contains(text, "characters truncated");
            StringAssert.Contains(text, "[Full output: ");
            var saved = Directory.GetFiles(directory).Single();
            Assert.AreEqual(60000, File.ReadAllText(saved).Length);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public async Task LargeImage_ExceedsTheLimit()
    {
        var big = new CallToolResult
        {
            Content = [ImageContentBlock.FromBytes(new byte[CodeModeResult.MaxBytes + 10], "image/png")],
        };
        var host = new ScriptHost().Add(7, "view_screenshot", _ => big);

        var result = await host.RunAsync("""return await invoke("view_screenshot", null, 7);""");

        Assert.IsTrue(result.IsError);
        StringAssert.Contains(result.Content.OfType<TextContentBlock>().Single().Text, "1 MiB");
    }
}

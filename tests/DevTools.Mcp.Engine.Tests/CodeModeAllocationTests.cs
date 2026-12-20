using DevTools.Mcp.Engine.Tests.Support;
using ModelContextProtocol.Protocol;

namespace DevTools.Mcp.Engine.Tests;

[DoNotParallelize]
[TestClass]
public sealed class CodeModeAllocationTests
{
    [TestMethod]
    [DataRow(500_000)]
    [DataRow(700_000)]
    public async Task Image_invoke_allocates_little(int imageBytes)
    {
        var shot = new CallToolResult { Content = [ImageContentBlock.FromBytes(new byte[imageBytes], "image/png")] };
        var wire = ((ImageContentBlock)shot.Content[0]).Data.Length;
        var host = new ScriptHost().Add(1, "shot", _ => shot);
        await host.RunAsync("return await invoke('shot', {});");

        var allocated = long.MaxValue;
        for (var run = 0; run < 5; run++)
        {
            var before = GC.GetTotalAllocatedBytes(precise: true);
            var result = await host.RunAsync("return await invoke('shot', {});");
            allocated = Math.Min(allocated, GC.GetTotalAllocatedBytes(precise: true) - before);
            Assert.IsInstanceOfType<ImageContentBlock>(result.Content.Single());
        }

        Assert.IsLessThan(wire * 17L / 2, allocated, $"{allocated} bytes for a {wire} byte image; the host JSON must reach the script without a CallToolResult copy.");
    }
}

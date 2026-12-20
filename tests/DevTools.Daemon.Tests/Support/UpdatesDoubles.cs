using DevTools.Daemon.Desktop.Updates;
using DevTools.Update.Apply;
using DevTools.Update.Autodesk;
using DevTools.Update.Engine;
using DevTools.Update.Installations;
using DevTools.Update.Releases;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace DevTools.Daemon.Tests.Support;

internal static class UpdatesDoubles
{
    public static UpdatesViewModel Create(IChannelIndexSource? index = null) => new(CreateEngine(index: index));

    public static UpdateEngine CreateEngine(DaemonUpdater? daemon = null, IChannelIndexSource? index = null)
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var bundles = new AutodeskBundles(root);
        var reader = new ReleaseReader(new HttpClient(), new ReleaseSignature(null));
        return new UpdateEngine(
            bundles,
            new InstallationStore(Path.Combine(root, "installation.json")),
            index ?? Mock.Of<IChannelIndexSource>(source => source.GetAsync(It.IsAny<CancellationToken>()) == Task.FromResult(new ChannelIndex())),
            reader,
            new PayloadInstaller(bundles, Mock.Of<IFolderLock>(), reader),
            daemon ?? Daemon(reader),
            [],
            NullLogger<UpdateEngine>.Instance);
    }

    public static DaemonUpdater Daemon(ReleaseReader? reader = null) =>
        new(reader ?? new ReleaseReader(new HttpClient(), new ReleaseSignature(null)), new McpShutdown(() => [], TimeSpan.Zero, $"DevToolsMcp_Test_{Guid.NewGuid():N}"));
}

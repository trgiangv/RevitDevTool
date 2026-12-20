using DevTools.Ipc;
using DevTools.Update.Installations;
using DevTools.Update.Releases;
using Velopack;
using Velopack.Locators;

namespace DevTools.Update.Engine;

/// <summary>
///     Updates the Daemon package with Velopack (0052, 0053). It operates only when Velopack installed the Daemon.
/// </summary>
public class DaemonUpdater(ReleaseReader reader, McpShutdown mcp)
{
    public const string PrereleaseChannel = "prerelease";
    public const string StableChannel = "win";

    private UpdateManager? _manager;
    private UpdateInfo? _pending;

    public virtual string? InstalledVersion =>
        VelopackLocator.IsCurrentSet && !VelopackLocator.Current.IsPortable
            ? VelopackLocator.Current.CurrentlyInstalledVersion?.ToString()
            : null;

    public bool IsInstalled => InstalledVersion is not null;

    public bool HoldsMajor(Installation installation, string target) =>
        InstalledVersion is { } installed
        && Versions.Major(target) > Versions.Major(installed)
        && installation.Payloads.Any(payload => payload.PendingVersion is { } pending && Versions.Major(pending) == Versions.Major(target));

    public bool RequiresNewer(UpdateManifest manifest) =>
        InstalledVersion is { } installed && manifest.MinUpdaterVersion is { } minimum && Versions.IsNewer(minimum, installed);

    /// <summary>
    ///     The update channel of the install: <c>prerelease</c> for a Setup from a prerelease, else <c>stable</c> (0054).
    /// </summary>
    public virtual string InstalledChannel =>
        IsInstalled && VelopackLocator.Current.Channel == PrereleaseChannel ? UpdatePolicy.PrereleaseChannel : UpdatePolicy.StableChannel;

    /// <summary>
    ///     Reads the Velopack feed of the <c>daemon</c> release, in the channel of that release, so the user can move between channels. If an update is available, downloads it and returns its version.
    /// </summary>
    public virtual async Task<string?> PrepareAsync(Release release, CancellationToken cancellationToken)
    {
        if (!IsInstalled) return null;

        var options = new UpdateOptions { ExplicitChannel = release.Prerelease ? PrereleaseChannel : StableChannel };
        var manager = new UpdateManager(new VelopackReleaseSource(reader, release), options);
        var info = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
        if (info is null) return null;

        await manager.DownloadUpdatesAsync(info, cancelToken: cancellationToken).ConfigureAwait(false);
        _manager = manager;
        _pending = info;
        return info.TargetFullRelease.Version.ToString();
    }

    /// <summary>
    ///     Stops the <c>DevTools.Mcp</c> processes of the install, then gives the update to Velopack. Velopack waits for this process to stop, swaps the files, and starts the Daemon again.
    ///     The Daemon opens the Updates tab if <paramref name="showUpdates"/> is true, else it starts in the background.
    /// </summary>
    public virtual void ApplyOnExit(bool showUpdates)
    {
        mcp.Run();
        HandOffOnExit(RestartArg(showUpdates));
    }

    /// <summary>
    ///     Stops the <c>DevTools.Mcp</c> processes of the install, applies the update now, and opens the Updates tab.
    /// </summary>
    public virtual void ApplyNow()
    {
        if (_pending is null) return;

        mcp.Run();
        HandOffNow(RestartArg(showUpdates: true));
    }

    protected virtual void HandOffOnExit(string restartArg) =>
        _manager!.WaitExitThenApplyUpdates(_pending!.TargetFullRelease, silent: true, restart: true, [restartArg]);

    protected virtual void HandOffNow(string restartArg) =>
        _manager!.ApplyUpdatesAndRestart(_pending!.TargetFullRelease, [restartArg]);

    private static string RestartArg(bool showUpdates) => showUpdates ? IpcConstants.DaemonArgs.ShowUpdates : IpcConstants.DaemonArgs.Background;
}

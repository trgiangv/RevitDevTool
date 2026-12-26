using DevTools.Hosting;
using DevTools.Update.Apply;
using DevTools.Update.Autodesk;
using DevTools.Update.Installations;
using DevTools.Update.Releases;
using Microsoft.Extensions.Logging;
using ZLogger;

namespace DevTools.Update.Engine;

public sealed class UpdateEngine(
    AutodeskBundles bundles,
    InstallationStore store,
    IChannelIndexSource channels,
    ReleaseReader reader,
    PayloadInstaller installer,
    DaemonUpdater daemon,
    IEnumerable<IHostPathResolver> resolvers,
    ILogger<UpdateEngine> logger) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly PayloadState _payloads = new(bundles, store, installer);
    private readonly HostTargets _targets = new(bundles, reader, resolvers);
    private readonly SelectionInstaller _selection = new(reader, installer, new PayloadState(bundles, store, installer));
    private LockerWatcher? _lockers;
    private readonly HashSet<string> _told = [];
    private UpdatePolicy? _chosenPolicy;

    public event Action<UpdateNotice>? NoticeRaised;

    public event Action? ShutdownRequested;

    public InstallationStore Store => store;

    public UpdatePolicy Policy => store.Load()?.Policy ?? _chosenPolicy ?? new UpdatePolicy { Channel = daemon.InstalledChannel };

    public void SetPolicy(UpdatePolicy policy)
    {
        if (store.Exists) store.Update(installation => installation.Policy = policy);
        else _chosenPolicy = policy;
    }

    public Task<UpdateCycleResult> CheckAsync(UpdateTrigger trigger, CancellationToken cancellationToken) =>
        OneAtATime(() => RunCycleAsync(trigger, cancellationToken), cancellationToken);

    public async Task<IReadOnlyList<TargetOption>> GetTargetsAsync(CancellationToken cancellationToken)
    {
        var installation = store.Load();
        var release = await FindSetupReleaseAsync(installation, cancellationToken).ConfigureAwait(false);
        return release is null ? [] : await _targets.ListAsync(installation, release, cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> GetLatestDaemonAsync(CancellationToken cancellationToken) =>
        (await PickAsync((store.Load()?.Policy ?? Policy).IsPrerelease, cancellationToken).ConfigureAwait(false)).Daemon?.Version;

    public Task<SelectionResult> ApplySelectionAsync(IReadOnlyList<AddinTarget> selection, UpdatePolicy? policy, IReadOnlyList<string>? offlineBundles,
        IProgress<PayloadProgress>? progress, CancellationToken cancellationToken) =>
        OneAtATime(async () =>
        {
            _told.Clear();
            var installation = store.Load() ?? new Installation { Policy = Policy };
            if (policy is not null) installation.Policy = policy;
            installation.Targets = selection.Distinct().ToList();
            installation.KnownTargets = installation.KnownTargets.Union(DetectInstalledTargets()).ToList();
            _payloads.RemoveUnselected(installation);

            var batch = offlineBundles is null or []
                ? await _selection.FromReleaseAsync(installation, await SetupReleaseAsync(installation, cancellationToken).ConfigureAwait(false), progress, cancellationToken).ConfigureAwait(false)
                : _selection.FromBundles(installation, offlineBundles);

            _payloads.Commit(installation);
            Report(batch, null, UpdateTrigger.UserApproved);
            return new SelectionResult(batch.Version, batch.Applied, batch.PendingTargets, batch.Unavailable);
        }, cancellationToken);

    public void ApplyDaemonNow() => daemon.ApplyNow();

    public IReadOnlyList<AddinTarget> DetectInstalledTargets() => _targets.DetectInstalled();

    public static void RemoveBundles(AutodeskBundles bundles, InstallationStore store)
    {
        foreach (var bundle in bundles.All.Where(bundle => Directory.Exists(bundle.Root))) Directory.Delete(bundle.Root, recursive: true);
        store.Delete();
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
        _gate.Dispose();
    }

    private async Task<T> OneAtATime<T>(Func<Task<T>> run, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await run().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<UpdateCycleResult> RunCycleAsync(UpdateTrigger trigger, CancellationToken cancellationToken)
    {
        var installation = store.Load();
        if (installation is null) return new UpdateCycleResult(UpdateCycleStatus.NotConfigured);
        if (installation.Policy.Mode == UpdateMode.Off && trigger == UpdateTrigger.Scheduled) return new UpdateCycleResult(UpdateCycleStatus.Disabled);

        StartCycle(installation, trigger);

        var (daemonRelease, addinRelease) = await PickAsync(installation.Policy.IsPrerelease, cancellationToken).ConfigureAwait(false);
        if (daemonRelease is null && addinRelease is null) return new UpdateCycleResult(UpdateCycleStatus.NoRelease);

        var manifest = addinRelease is null ? null : await reader.ReadManifestAsync(addinRelease, cancellationToken).ConfigureAwait(false);
        var outdated = OutdatedPayloads(installation, manifest, trigger);
        var newerDaemon = NewerDaemon(daemonRelease);
        if (NeedsApproval(installation.Policy, trigger))
            return Offer(manifest, outdated, newerDaemon);

        var daemonTarget = await PrepareDaemonAsync(newerDaemon, cancellationToken).ConfigureAwait(false);
        var batch = new PayloadBatch(manifest?.Version ?? "");
        if (manifest is not null && !daemon.RequiresNewer(manifest))
            await UpdatePayloadsAsync(installation, addinRelease!, outdated, batch, cancellationToken).ConfigureAwait(false);

        Report(batch, manifest?.NotesUrl, trigger);
        SwapUpdater(installation, daemonTarget, trigger);

        var status = batch.Changed || daemonTarget is not null ? UpdateCycleStatus.Updated : UpdateCycleStatus.UpToDate;
        return new UpdateCycleResult(status, manifest?.Version, batch.Applied, batch.PendingTargets);
    }

    private async Task<(Release? Daemon, Release? Addin)> PickAsync(bool prerelease, CancellationToken cancellationToken) =>
        (await channels.GetAsync(cancellationToken).ConfigureAwait(false)).Pick(prerelease);

    private static bool NeedsApproval(UpdatePolicy policy, UpdateTrigger trigger) =>
        policy.Mode != UpdateMode.Auto && trigger != UpdateTrigger.UserApproved;

    private void StartCycle(Installation installation, UpdateTrigger trigger)
    {
        if (trigger != UpdateTrigger.Scheduled) _told.Clear();
        RetryPending(installation, trigger);
        ReportNewTargets(installation);
    }

    private Release? NewerDaemon(Release? release) =>
        release is not null && daemon.InstalledVersion is { } installed && Versions.IsNewer(release.Version, installed) ? release : null;

    private static ManifestPayload[] OutdatedPayloads(Installation installation, UpdateManifest? manifest, UpdateTrigger trigger)
    {
        if (manifest is null || manifest.Version == installation.Policy.SkippedVersion && trigger != UpdateTrigger.UserApproved) return [];

        return installation.Targets.Distinct()
            .Select(manifest.FindPayload)
            .OfType<ManifestPayload>()
            .Where(payload => Versions.IsNewer(manifest.Version, installation.InstalledVersion(payload.Target)))
            .ToArray();
    }

    private UpdateCycleResult Offer(UpdateManifest? manifest, ManifestPayload[] outdated, Release? newerDaemon)
    {
        var addinVersion = outdated.Length > 0 ? manifest!.Version : null;
        if (addinVersion is null && newerDaemon is null) return new UpdateCycleResult(UpdateCycleStatus.UpToDate, manifest?.Version);

        if (addinVersion is not null) Raise(UpdateNotice.AddinAvailable(addinVersion, manifest!.NotesUrl));
        if (newerDaemon is not null) Raise(UpdateNotice.DaemonAvailable(newerDaemon.Version));
        return new UpdateCycleResult(UpdateCycleStatus.Notified, manifest?.Version);
    }

    private async Task<string?> PrepareDaemonAsync(Release? release, CancellationToken cancellationToken)
    {
        if (release is null) return null;

        try
        {
            return await daemon.PrepareAsync(release, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.ZLogWarning(ex, $"The Daemon update to {release.Version} failed. The payload update continues");
            return null;
        }
    }

    private async Task UpdatePayloadsAsync(Installation installation, Release release, ManifestPayload[] outdated, PayloadBatch batch, CancellationToken cancellationToken)
    {
        foreach (var payload in outdated)
        {
            try
            {
                _payloads.Apply(installation, payload.Target, await installer.StageAsync(release, payload, null, cancellationToken).ConfigureAwait(false), batch);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.ZLogError(ex, $"The update of {payload.Target} to {release.Version} failed");
                Raise(UpdateNotice.Failed(release.Version));
            }
        }

        if (batch.Changed) _payloads.Commit(installation);
        else _payloads.CleanStaging(installation);
    }

    private void RetryPending(Installation installation, UpdateTrigger trigger)
    {
        foreach (var batch in _payloads.RetryPending(installation))
            Report(batch, null, trigger);
    }

    private Task RetryPendingAsync() =>
        OneAtATime(() =>
        {
            if (store.Load() is { } installation) RetryPending(installation, UpdateTrigger.Scheduled);
            return Task.FromResult(true);
        }, _lifetime.Token);

    private void SwapUpdater(Installation installation, string? target, UpdateTrigger trigger)
    {
        if (target is null) return;

        if (daemon.HoldsMajor(installation, target))
        {
            Raise(UpdateNotice.DaemonPending(target));
            return;
        }

        daemon.ApplyOnExit(showUpdates: trigger != UpdateTrigger.Scheduled);
        ShutdownRequested?.Invoke();
    }

    private void Report(PayloadBatch batch, string? notesUrl, UpdateTrigger trigger)
    {
        if (batch.Pending.Count > 0)
            (_lockers ??= new LockerWatcher(RetryPendingAsync, logger)).Watch(batch.Pending.SelectMany(item => item.Lockers), _lifetime.Token);
        foreach (var notice in batch.Notices(notesUrl))
            Raise(notice with { Quiet = trigger == UpdateTrigger.Scheduled && notice.Kind == UpdateNoticeKind.Applied && Versions.IsPatch(batch.Version) });
    }

    private void ReportNewTargets(Installation installation)
    {
        var found = DetectInstalledTargets().Except(installation.KnownTargets).Except(installation.Targets).ToArray();
        if (found.Length == 0) return;

        installation.KnownTargets.AddRange(found);
        store.Save(installation);
        Raise(UpdateNotice.NewTarget(PackageContents.TemplateComponents().Where(component => found.Contains(component.Target)).Select(component => component.Description), found));
    }

    private void Raise(UpdateNotice notice)
    {
        if (notice.Kind == UpdateNoticeKind.Applied || _told.Add(notice.Message)) NoticeRaised?.Invoke(notice);
    }

    private async Task<Release> SetupReleaseAsync(Installation? installation, CancellationToken cancellationToken) =>
        await FindSetupReleaseAsync(installation, cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException("No release with update data is available.");

    private async Task<Release?> FindSetupReleaseAsync(Installation? installation, CancellationToken cancellationToken) =>
        (await PickAsync((installation?.Policy ?? Policy).IsPrerelease, cancellationToken).ConfigureAwait(false)).Addin;
}

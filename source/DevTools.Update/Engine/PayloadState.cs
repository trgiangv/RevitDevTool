using DevTools.Update.Apply;
using DevTools.Update.Autodesk;
using DevTools.Update.Installations;

namespace DevTools.Update.Engine;

internal sealed class PayloadState(AutodeskBundles bundles, InstallationStore store, PayloadInstaller installer)
{
    public void Apply(Installation installation, AddinTarget target, string stagedPath, PayloadBatch batch)
    {
        var payload = installation.Payload(target);
        var lockers = installer.TryApply(target, stagedPath);
        if (lockers.Count > 0)
        {
            payload.PendingVersion = batch.Version;
            batch.Pending.Add((target, lockers));
            return;
        }

        payload.RollbackVersion = payload.Version;
        payload.Version = batch.Version;
        payload.PendingVersion = null;
        batch.Applied.Add(target);
    }

    public List<PayloadBatch> RetryPending(Installation installation)
    {
        var batches = installation.Payloads
            .Where(payload => payload.PendingVersion is { } version && installer.IsStaged(version, payload.Target))
            .GroupBy(payload => payload.PendingVersion!)
            .Select(group => Retry(installation, group.Key, group.ToArray()))
            .ToList();

        if (batches.Any(batch => batch.Applied.Count > 0)) Commit(installation);
        return batches;
    }

    private PayloadBatch Retry(Installation installation, string version, InstalledPayload[] payloads)
    {
        var batch = new PayloadBatch(version);
        foreach (var payload in payloads)
            Apply(installation, payload.Target, installer.StagedPath(version, payload.Target), batch);
        return batch;
    }

    public bool IsInstalled(Installation installation, AddinTarget target, string version) =>
        installation.InstalledVersion(target) == version && Directory.Exists(bundles.PayloadPath(target));

    public void RemoveUnselected(Installation installation)
    {
        var selected = installation.Targets.ToHashSet();
        installation.Payloads.RemoveAll(payload => !selected.Contains(payload.Target) && installer.TryRemove(payload.Target));
    }

    public void Commit(Installation installation)
    {
        store.Save(installation);
        foreach (var bundle in bundles.All)
        {
            var versions = installation.Payloads.Where(payload => PackageContents.BundleOf(payload.Target) == bundle.Name).Select(payload => payload.Version);
            if (Versions.Max(versions) is { } version)
                PackageContents.Write(bundle, installation.Targets, version);
            else if (File.Exists(bundle.PackageContentsPath))
                File.Delete(bundle.PackageContentsPath);
        }

        CleanStaging(installation);
    }

    public void CleanStaging(Installation installation) =>
        installer.CleanStaging(installation.Payloads.Select(payload => payload.PendingVersion).OfType<string>());
}

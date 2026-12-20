using DevTools.Update.Apply;
using DevTools.Update.Autodesk;
using DevTools.Update.Installations;
using DevTools.Update.Releases;

namespace DevTools.Update.Engine;

internal sealed class SelectionInstaller(ReleaseReader reader, PayloadInstaller installer, PayloadState payloads)
{
    private const int ParallelDownloads = 3;

    public async Task<PayloadBatch> FromReleaseAsync(Installation installation, Release release, IProgress<PayloadProgress>? progress, CancellationToken cancellationToken)
    {
        var manifest = await reader.ReadManifestAsync(release, cancellationToken).ConfigureAwait(false);
        var wanted = installation.Targets.Distinct().ToArray();

        var batch = new PayloadBatch(manifest.Version);
        batch.Unavailable.AddRange(wanted.Where(target => manifest.FindPayload(target) is null));

        var missing = wanted.Select(manifest.FindPayload).OfType<ManifestPayload>()
            .Where(payload => !payloads.IsInstalled(installation, payload.Target, manifest.Version)).ToArray();
        foreach (var payload in missing) progress?.Report(new PayloadProgress(payload.Target, PayloadStage.Waiting, 0));

        var staged = new string[missing.Length];
        await Parallel.ForAsync(0, missing.Length, new ParallelOptions { MaxDegreeOfParallelism = ParallelDownloads, CancellationToken = cancellationToken },
            async (index, token) => staged[index] = await installer.StageAsync(release, missing[index], progress, token).ConfigureAwait(false)).ConfigureAwait(false);

        for (var index = 0; index < missing.Length; index++)
            payloads.Apply(installation, missing[index].Target, staged[index], batch);

        return batch;
    }

    public PayloadBatch FromBundles(Installation installation, IReadOnlyList<string> bundleZips)
    {
        var offline = bundleZips.Select(OfflineBundle.Read).ToArray();
        var versions = offline.Select(item => item.Version).Distinct(StringComparer.Ordinal).ToArray();
        if (versions.Length != 1)
            throw new InvalidOperationException($"The offline bundles have different versions ({string.Join(", ", versions)}); use the zips of one release.");

        var batch = new PayloadBatch(versions[0]);
        foreach (var target in installation.Targets.Distinct())
        {
            if (offline.FirstOrDefault(item => item.Bundle == PackageContents.BundleOf(target)) is { } source)
                payloads.Apply(installation, target, installer.StageFromBundle(source, target), batch);
            else
                batch.Unavailable.Add(target);
        }

        return batch;
    }
}

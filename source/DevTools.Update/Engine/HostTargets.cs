using DevTools.Hosting;
using DevTools.Update.Autodesk;
using DevTools.Update.Installations;
using DevTools.Update.Releases;

namespace DevTools.Update.Engine;

internal sealed class HostTargets(AutodeskBundles bundles, ReleaseReader reader, IEnumerable<IHostPathResolver> resolvers)
{
    public async Task<IReadOnlyList<TargetOption>> ListAsync(Installation? installation, Release release, CancellationToken cancellationToken)
    {
        var hosts = Detect();
        var selected = installation?.Targets.ToHashSet() ?? DefaultSelection(hosts.Keys.ToHashSet());
        var manifest = await reader.ReadManifestAsync(release, cancellationToken).ConfigureAwait(false);
        var released = manifest.Payloads.Select(payload => payload.Target).ToHashSet();
        var installed = installation?.Targets.ToHashSet() ?? [];
        return PackageContents.TemplateComponents()
            .Where(component => released.Contains(component.Target))
            .Select(component =>
            {
                var payload = installed.Contains(component.Target)
                    ? installation!.Payloads.Find(entry => entry.Target == component.Target)
                    : null;
                return new TargetOption(component, hosts.GetValueOrDefault(component.Target, []), selected.Contains(component.Target),
                    payload?.Version, payload?.PendingVersion, manifest.Version);
            })
            .ToArray();
    }

    public IReadOnlyList<AddinTarget> DetectInstalled() => Detect().Keys.ToArray();

    private HashSet<AddinTarget> DefaultSelection(HashSet<AddinTarget> onComputer)
    {
        var onDisk = PackageContents.TemplateComponents()
            .Where(component => File.Exists(Path.Combine(bundles.Named(component.Bundle).Root, component.ModulePath)))
            .Select(component => component.Target)
            .ToHashSet();
        return onDisk.Count > 0 ? onDisk : onComputer;
    }

    private Dictionary<AddinTarget, HostApp[]> Detect() => InstalledHosts.Detect(resolvers);
}

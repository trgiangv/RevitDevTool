using DevTools.Update.Apply;
using DevTools.Update.Autodesk;

namespace DevTools.Update.Engine;

internal sealed class PayloadBatch(string version)
{
    public string Version { get; } = version;
    public List<AddinTarget> Applied { get; } = [];
    public List<(AddinTarget Target, IReadOnlyList<LockingProcess> Lockers)> Pending { get; } = [];
    public List<AddinTarget> Unavailable { get; } = [];
    public bool Changed => Applied.Count > 0 || Pending.Count > 0;
    public AddinTarget[] PendingTargets => Pending.Select(item => item.Target).ToArray();

    public IEnumerable<UpdateNotice> Notices(string? notesUrl)
    {
        if (Applied.Count > 0)
            yield return new UpdateNotice(UpdateNoticeKind.Applied, "Update installed", $"{Version} is installed.", Version, notesUrl);

        if (Pending.Count == 0) yield break;
        var names = Pending.SelectMany(item => item.Lockers).Select(locker => locker.Name).Distinct();
        yield return new UpdateNotice(UpdateNoticeKind.Pending, "Update waits", $"{Version} is installed when {string.Join(", ", names)} closes.", Version);
    }
}

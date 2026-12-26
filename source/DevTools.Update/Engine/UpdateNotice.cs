using DevTools.Update.Autodesk;

namespace DevTools.Update.Engine;

public enum UpdateNoticeKind
{
    Available,
    Applied,
    Pending,
    DaemonPending,
    NewTarget,
    Failed
}

public sealed record UpdateNotice(
    UpdateNoticeKind Kind,
    string Title,
    string Message,
    string? Version = null,
    string? NotesUrl = null,
    IReadOnlyList<AddinTarget>? Targets = null,
    bool Quiet = false)
{
    internal static UpdateNotice AddinAvailable(string version, string? notesUrl) =>
        new(UpdateNoticeKind.Available, "Update available", $"{version} is available.", version, notesUrl);

    internal static UpdateNotice DaemonAvailable(string version) =>
        new(UpdateNoticeKind.Available, "Daemon update available", $"DevTools Daemon {version} is available.", version);

    internal static UpdateNotice Failed(string version) =>
        new(UpdateNoticeKind.Failed, "Update failed", $"{version} is not installed. The current version stays in use.", version);

    internal static UpdateNotice DaemonPending(string version) =>
        new(UpdateNoticeKind.DaemonPending, $"DevTools Daemon {version} is ready", "Close the host apps to finish the update. The add-ins update first.", version);

    internal static UpdateNotice NewTarget(IEnumerable<string> names, IReadOnlyList<AddinTarget> targets) =>
        new(UpdateNoticeKind.NewTarget, "New host found", $"{string.Join(", ", names)} is installed. Add RevitDevTool?", Targets: targets);
}

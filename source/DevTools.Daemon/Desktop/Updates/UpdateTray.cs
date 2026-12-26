using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevTools.Update.Autodesk;
using DevTools.Update.Engine;
using DevTools.Update.Installations;
using DevTools.Utilities;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using ZLogger;

namespace DevTools.Daemon.Desktop.Updates;

public sealed partial class UpdateTray : ObservableObject
{
    private readonly UpdateEngine _engine;
    private readonly UpdateScheduler _scheduler;
    private readonly ILogger<UpdateTray> _logger;

    public UpdateTray(UpdateEngine engine, UpdateScheduler scheduler, ILogger<UpdateTray> logger)
    {
        _engine = engine;
        _scheduler = scheduler;
        _logger = logger;
        engine.NoticeRaised += Notify;
        engine.ShutdownRequested += Shutdown;
        engine.Store.Changed += SyncWaiting;
        SyncWaiting();
    }

    public event Action<UpdateNotice>? NoticeRaised;

    public event Action<bool>? ShowUpdatesRequested;

    public event Action? QuitRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAction), nameof(ActionHeader), nameof(Status))]
    public partial UpdateNotice? Actionable { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    public partial string? Waiting { get; set; }

    public string? Status => Waiting ?? Actionable?.Title;

    public bool HasAction => Actionable is not null;

    public string ActionHeader => Actionable?.Kind switch
    {
        UpdateNoticeKind.Available => $"Install update {Actionable.Version}",
        UpdateNoticeKind.DaemonPending => $"Restart now to install {Actionable.Version}",
        UpdateNoticeKind.NewTarget => "Add the new hosts…",
        UpdateNoticeKind.Failed => "Open the update log",
        _ => ""
    };

    internal void Notify(UpdateNotice notice)
    {
        _logger.ZLogInformation($"Update notice {notice.Kind.ToString()}: {notice.Message}");
        Dispatcher.UIThread.Post(() =>
        {
            if (notice.Kind is UpdateNoticeKind.Available or UpdateNoticeKind.DaemonPending or UpdateNoticeKind.NewTarget or UpdateNoticeKind.Failed)
                Actionable = notice;
            else if (notice.Kind == UpdateNoticeKind.Applied && Actionable?.Kind is UpdateNoticeKind.Available or UpdateNoticeKind.Failed)
                Actionable = null;

            if (!notice.Quiet) NoticeRaised?.Invoke(notice);
        });
    }

    private void SyncWaiting()
    {
        try
        {
            var text = WaitingText(_engine.Store.Load());
            Dispatcher.UIThread.Post(() => Waiting = text);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            _logger.ZLogWarning(ex, $"The pending updates could not be read");
        }
    }

    private static string? WaitingText(Installation? installation)
    {
        var pending = installation?.Payloads.Where(payload => payload.PendingVersion is not null).Select(payload => payload.Target).ToArray() ?? [];
        return pending.Length switch
        {
            0 => null,
            1 => $"Waiting for {PackageContents.TemplateComponents().FirstOrDefault(component => component.Target == pending[0])?.Description ?? pending[0].HostVersion}",
            _ => $"Waiting for {pending.Length} hosts"
        };
    }

    private void Shutdown()
    {
        _logger.ZLogInformation($"The Daemon stops. Velopack applies the update and starts it again");
        QuitRequested?.Invoke();
    }

    public void ShowSetupIfNotConfigured(DaemonUpdater daemon)
    {
        if (daemon.IsInstalled && !_engine.Store.Exists) ChooseHosts();
    }

    [RelayCommand]
    private void CheckForUpdates() => Dispatcher.UIThread.Post(() => ShowUpdatesRequested?.Invoke(true));

    private void ChooseHosts() => Dispatcher.UIThread.Post(() => ShowUpdatesRequested?.Invoke(false));

    [RelayCommand]
    private async Task RunActionAsync()
    {
        var kind = Actionable?.Kind;
        if (kind != UpdateNoticeKind.DaemonPending) Actionable = null;

        switch (kind)
        {
            case UpdateNoticeKind.Available:
                _scheduler.Trigger(UpdateTrigger.UserApproved);
                break;
            case UpdateNoticeKind.DaemonPending:
                await Task.Run(_engine.ApplyDaemonNow).ConfigureAwait(true);
                break;
            case UpdateNoticeKind.NewTarget:
                ChooseHosts();
                break;
            case UpdateNoticeKind.Failed:
                Open(Path.Combine(AppUtils.GetApplicationDataPath(), "logs"));
                break;
        }
    }

    private static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
}

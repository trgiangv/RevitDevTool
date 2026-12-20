using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevTools.Update.Engine;
using DevTools.Utilities;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.IO;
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
    }

    public event Action<UpdateNotice>? NoticeRaised;

    public event Action<bool>? ShowUpdatesRequested;

    public event Action? QuitRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAction), nameof(ActionHeader))]
    public partial UpdateNotice? Actionable { get; set; }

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
            else if (notice.Kind == UpdateNoticeKind.Applied && Actionable?.Kind == UpdateNoticeKind.Available)
                Actionable = null;

            NoticeRaised?.Invoke(notice);
        });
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

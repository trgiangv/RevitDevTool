using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevTools.Hosting;
using DevTools.Update.Apply;
using DevTools.Update.Autodesk;
using DevTools.Update.Engine;
using DevTools.Update.Installations;
using DevTools.Utilities;
using System.Collections.ObjectModel;

namespace DevTools.Daemon.Desktop.Updates;

public sealed partial class UpdatesViewModel(UpdateEngine engine) : ObservableObject
{
    private static readonly Indicator Checking = new("Checking", Tone.Primary);
    private static readonly Indicator Updating = new("Updating", Tone.Primary);
    private static readonly Indicator Failed = new("Failed", Tone.Danger);
    private static readonly Indicator Ready = new("Ready", Tone.Success);
    private static readonly Indicator Available = new("Available", Tone.Warning);
    private static readonly Indicator UpToDate = new("Up to date", Tone.Success);

    private Task _load = Task.CompletedTask;
    private string? _error;
    private string? _latestDaemon;

    public ObservableCollection<TargetRow> Rows { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand), nameof(CheckForUpdatesCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial bool IsInstalling { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial string ProgressText { get; set; } = "";

    [ObservableProperty]
    public partial bool AutoUpdate { get; set; } = true;

    [ObservableProperty]
    public partial bool IncludePrereleases { get; set; }

    [ObservableProperty]
    public partial Indicator State { get; set; } = UpToDate;

    [ObservableProperty]
    public partial string? Detail { get; set; }

    [ObservableProperty]
    public partial bool HasUpdate { get; set; }

    [ObservableProperty]
    public partial string Daemon { get; set; } = $"Daemon {AppVersion.Current}";

    public Task LoadAsync() => _load = RunAsync(async () =>
    {
        IsLoading = true;
        try
        {
            var policy = await Task.Run(() => engine.Policy).ConfigureAwait(true);
            AutoUpdate = policy.Mode != UpdateMode.Notify;
            IncludePrereleases = policy.IsPrerelease;
            await LoadRowsAsync().ConfigureAwait(true);
        }
        finally
        {
            IsLoading = false;
        }
    });

    public async Task CheckAfterLoadAsync()
    {
        await _load.ConfigureAwait(true);
        await CheckForUpdatesCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task CheckForUpdatesAsync() => RunAsync(async () =>
    {
        await Task.Run(() => engine.CheckAsync(UpdateTrigger.Manual, CancellationToken.None)).ConfigureAwait(true);
        await LoadRowsAsync().ConfigureAwait(true);
    });

    [RelayCommand(CanExecute = nameof(CanInstall), AllowConcurrentExecutions = true)]
    private Task InstallAsync() => RunAsync(async () =>
    {
        Progress = 0;
        ProgressText = "Installing";
        IsInstalling = true;
        try
        {
            var selection = Rows.Where(row => row.IsSelected).Select(row => row.Component.Target).ToArray();
            var progress = TrackProgress();
            await Task.Run(() => engine.ApplySelectionAsync(selection, ChosenPolicy(), null, progress, CancellationToken.None)).ConfigureAwait(true);
        }
        finally
        {
            IsInstalling = false;
            foreach (var row in Rows) row.IsWorking = false;
        }

        await LoadRowsAsync().ConfigureAwait(true);
    });

    private Progress<PayloadProgress> TrackProgress()
    {
        var payloads = new Dictionary<AddinTarget, double>();
        return new Progress<PayloadProgress>(report =>
        {
            foreach (var row in Rows.Where(row => row.Component.Target == report.Target)) row.Show(report);

            payloads[report.Target] = report.Stage == PayloadStage.Installing ? 100 : report.Percent ?? 0;
            Progress = payloads.Values.Average();
            ProgressText = Progress < 100 ? $"Downloading {Progress:0}%" : "Installing";
        });
    }

    private async Task LoadRowsAsync()
    {
        var (options, latest) = await Task.Run(async () =>
            (await engine.GetTargetsAsync(CancellationToken.None).ConfigureAwait(false),
             await engine.GetLatestDaemonAsync(CancellationToken.None).ConfigureAwait(false))).ConfigureAwait(true);
        Rows.Clear();
        foreach (var option in options)
        {
            var row = new TargetRow(option);
            row.IsSelected = option.Selected && row.CanSelect;
            Rows.Add(row);
        }

        _latestDaemon = latest;
        Daemon = latest is null || latest == AppVersion.Current ? $"Daemon {AppVersion.Current}" : $"Daemon {AppVersion.Current} → {latest}";
        Refresh();
    }

    private void Refresh()
    {
        HasUpdate = Rows.Any(row => row.HasUpdate) || IsDaemonBehind();
        Detail = _error;
        State = Describe();
    }

    private bool IsDaemonBehind() => _latestDaemon is not null && _latestDaemon != AppVersion.Current;

    private Indicator Describe()
    {
        if (_error is not null) return Failed;
        if (IsInstalling) return Updating;
        if (IsBusy) return Checking;
        if (Rows.Any(row => row.IsPending)) return Ready;
        return HasUpdate ? Available : UpToDate;
    }
    partial void OnIsBusyChanged(bool value) => Refresh();

    partial void OnIsInstallingChanged(bool value) => Refresh();

    private bool IsIdle() => !IsBusy;

    private bool CanInstall() => !IsBusy || IsInstalling;

    partial void OnAutoUpdateChanged(bool value) => SavePolicy();

    partial void OnIncludePrereleasesChanged(bool value)
    {
        SavePolicy();
        if (!IsBusy) LoadAsync();
    }

    private UpdatePolicy ChosenPolicy()
    {
        var policy = engine.Policy;
        policy.Mode = AutoUpdate ? UpdateMode.Auto : UpdateMode.Notify;
        policy.Channel = IncludePrereleases ? UpdatePolicy.PrereleaseChannel : UpdatePolicy.StableChannel;
        return policy;
    }

    private void SavePolicy()
    {
        var saved = engine.Policy;
        var chosen = ChosenPolicy();
        if (saved.Mode != chosen.Mode || saved.Channel != chosen.Channel) engine.SetPolicy(chosen);
    }

    private async Task RunAsync(Func<Task> action)
    {
        _error = null;
        IsBusy = true;
        try
        {
            await action().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            IsBusy = false;
            Refresh();
        }
    }
}

public sealed partial class TargetRow(TargetOption option) : ObservableObject
{
    public AddinComponent Component { get; } = option.Component;
    public string Description { get; } = option.OnComputer ? option.Component.Description : $"{option.Component.Description} <Not installed>";
    public bool CanSelect { get; } = option.OnComputer || option.Installed is not null;
    public string? HostTip { get; } = option.OnComputer
        ? string.Join(", ", option.Hosts.Select(host => $"{host.ProductName()} {option.Component.Target.HostVersion}"))
        : null;
    public string? Installed { get; } = option.Installed;
    public bool IsPending { get; } = option.Pending is not null;
    public string? PendingTip { get; } = option.Pending is { } pending ? $"{pending} is installed when the host closes" : null;
    public string Latest { get; } = option.Latest;
    public bool HasUpdate { get; } = (option.Pending ?? option.Installed) is { } version && version != option.Latest;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial bool IsWorking { get; set; }

    [ObservableProperty]
    public partial bool IsIndeterminate { get; set; }

    [ObservableProperty]
    public partial double Percent { get; set; }

    [ObservableProperty]
    public partial string ProgressTip { get; set; } = "";

    public void Show(PayloadProgress progress)
    {
        IsWorking = true;
        IsIndeterminate = progress.Percent is null;
        Percent = progress.Percent ?? 0;
        ProgressTip = progress.Stage switch
        {
            PayloadStage.Waiting => "Waiting",
            PayloadStage.Downloading => $"Downloading {Percent:0}%",
            _ => "Installing"
        };
    }
}

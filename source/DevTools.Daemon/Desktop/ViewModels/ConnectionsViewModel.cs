using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using DevTools.Mcp.Engine.Contracts;
using DevTools.Mcp.Engine.Hosts;
using System.Collections.ObjectModel;

namespace DevTools.Daemon.Desktop.ViewModels;

public partial class ConnectionsViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(2);

    private readonly IHostSessions _sessions;
    private readonly DispatcherTimer _timer;

    [ObservableProperty]
    public partial int Count { get; set; }

    public ObservableCollection<HostRow> Rows { get; } = [];

    public ConnectionsViewModel(IHostSessions sessions)
    {
        _sessions = sessions;
        _sessions.Changed += OnChanged;
        _timer = new DispatcherTimer(ScanInterval, DispatcherPriority.Background, (_, _) => Refresh());
        Refresh();
        _timer.Start();
    }

    public void Refresh()
    {
        var rows = _sessions.List();
        if (rows.SequenceEqual(Rows)) return;

        Rows.Clear();
        foreach (var row in rows)
            Rows.Add(row);
        Count = rows.Count(row => row.Connected);
    }

    private void OnChanged() => Dispatcher.UIThread.Post(Refresh);

    public void Dispose()
    {
        _timer.Stop();
        _sessions.Changed -= OnChanged;
    }
}

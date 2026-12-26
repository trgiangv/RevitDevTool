using Avalonia.Controls;
using DevTools.Daemon.Desktop.ViewModels;

namespace DevTools.Daemon.Desktop.Views;

public partial class MainWindow : Window
{
    private readonly AppThemes? _themes;

    public MainWindow() => InitializeComponent();

    public MainWindow(ShellViewModel state, AppThemes themes) : this()
    {
        _themes = themes;
        DataContext = state;
        Icon = themes.Icon();
        themes.Changed += OnThemeChanged;
        Closed += (_, _) => themes.Changed -= OnThemeChanged;
    }

    private void OnThemeChanged() => Icon = _themes?.Icon();
}

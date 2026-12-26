using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace DevTools.Daemon.Desktop.Views;

public partial class NoticeWindow : Window
{
    private static readonly TimeSpan ShowTime = TimeSpan.FromSeconds(6);
    private const double ExpectedHeight = 64;

    public NoticeWindow() => InitializeComponent();

    public NoticeWindow(string title, string message, bool failed) : this()
    {
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        if (failed) Frame.BorderBrush = this.FindResource("DangerBrush") as IBrush;
        PointerPressed += (_, _) => Close();
        PlaceAtCorner(new Size(Width, ExpectedHeight));
        Opened += (_, _) => PlaceAtCorner(Bounds.Size);
        DispatcherTimer.RunOnce(Close, ShowTime);
    }

    private void PlaceAtCorner(Size expected)
    {
        if (Screens.Primary is not { } screen) return;

        var area = screen.WorkingArea;
        var size = PixelSize.FromSize(expected, screen.Scaling);
        Position = new PixelPoint(area.Right - size.Width - 16, area.Bottom - size.Height - 16);
    }
}

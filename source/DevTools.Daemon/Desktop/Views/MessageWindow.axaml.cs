using Avalonia.Controls;

namespace DevTools.Daemon.Desktop.Views;

public partial class MessageWindow : Window
{
    public MessageWindow() => InitializeComponent();

    public MessageWindow(string title, string message) : this()
    {
        Title = title;
        MessageText.Text = message;
        OkButton.Click += (_, _) => Close();
    }
}

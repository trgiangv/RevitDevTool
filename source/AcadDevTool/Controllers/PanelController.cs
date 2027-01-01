using AcadDevTool.View;
using Autodesk.AutoCAD.Windows;
using DevTools.Logging.Listeners;
using DevTools.UI;
using DevTools.Utilities;
using Microsoft.Extensions.Logging;
using System.Windows.Forms.Integration;
using ZLogger;
namespace AcadDevTool.Controllers;

public sealed class PanelController(ILogger<PanelController> logger)
{
    private static readonly Guid PaletteGuid = new("B7F3E2A1-4C8D-4F5E-9A1B-2D3E4F5A6B7C");

    private PaletteSet? _paletteSet;
    private MainPage? _mainPage;
    private int _showPending;

    public void Initialize()
    {
        if (_paletteSet is not null) return;

        _mainPage = new MainPage();

        _paletteSet = new PaletteSet($"DevTools {AppVersion.Current}", PaletteGuid)
        {
            Style = PaletteSetStyles.ShowAutoHideButton
                    | PaletteSetStyles.ShowCloseButton
                    | PaletteSetStyles.Snappable,
            MinimumSize = new Size(400, 300),
            DockEnabled = DockSides.Left | DockSides.Right,
            Dock = DockSides.Right,
            KeepFocus = true
        };

        var host = new ElementHost { Child = _mainPage, Dock = DockStyle.Fill };
        _paletteSet.Add("DevTools", host);

        NotifyListener.TraceReceived += OnTraceReceived;
    }

    public void Show()
    {
        if (_paletteSet is null) Initialize();
        _paletteSet!.Visible = true;
    }

    public void ToggleVisibility()
    {
        if (_paletteSet is null)
        {
            Initialize();
            _paletteSet!.Visible = true;
            return;
        }

        _paletteSet.Visible = !_paletteSet.Visible;
    }

    public void Shutdown()
    {
        NotifyListener.TraceReceived -= OnTraceReceived;
        _mainPage = null;
    }

    private void OnTraceReceived()
    {
        if (_paletteSet is null) return;
        if (Interlocked.Exchange(ref _showPending, 1) == 1) return;

        HostUiHelper.PostWhenIdle(ShowForTrace);
    }

    /// <summary>
    /// Shows the palette.
    /// Must run on the UI thread. A failure is logged here and never reaches the code that wrote the log line.
    /// </summary>
    private void ShowForTrace()
    {
        try
        {
            if (_paletteSet is { Visible: false }) _paletteSet.Visible = true;
        }
        catch (Exception ex)
        {
            logger.ZLogError($"Show on log line failed: {ex.Message}");
        }
        finally
        {
            Volatile.Write(ref _showPending, 0);
        }
    }
}

using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevTools.Daemon.Core.Auth;
using DevTools.Daemon.Core.Tunnel;
using DevTools.Mcp.Engine.Hosts;
using System.IO;
using System.Net.Http;

namespace DevTools.Daemon.Desktop.ViewModels;

public partial class AccountViewModel : ObservableObject, IDisposable
{
    private const string SignInFailedMessage = "Sign in failed.";

    private static readonly Indicator Off = new("Off", Tone.Default);
    private static readonly HttpClient AvatarHttp = new() { Timeout = TimeSpan.FromSeconds(10) };

    private readonly IAuthService _authService;
    private readonly ITunnelStatusProvider _tunnelStatus;
    private bool _isSignInInProgress;
    private string? _avatarUrl;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    public partial bool IsAuthenticated { get; set; }

    [ObservableProperty]
    public partial string DisplayName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Email { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Bitmap? AvatarImage { get; set; }

    [ObservableProperty]
    public partial Indicator Remote { get; set; } = Off;

    public string MachineName { get; } = DeviceMetadata.Collect().MachineName;

    public event Action<string>? SignInFailed;

    public AccountViewModel(IAuthService authService, ITunnelStatusProvider tunnelStatus)
    {
        _authService = authService;
        _tunnelStatus = tunnelStatus;

        RefreshAuthState();
        _authService.StateChanged += OnAuthChanged;
        _tunnelStatus.StatusChanged += OnTunnelChanged;
    }

    [RelayCommand(CanExecute = nameof(CanSignIn), AllowConcurrentExecutions = true)]
    private async Task SignInAsync()
    {
        if (_isSignInInProgress)
        {
            await _authService.SignInAsync().ConfigureAwait(false);
            return;
        }

        _isSignInInProgress = true;
        try
        {
            var result = await _authService.SignInAsync().ConfigureAwait(false);
            if (!result.Success)
                SignInFailure(result.Error ?? SignInFailedMessage);
        }
        catch (Exception ex)
        {
            SignInFailure(ex.Message);
        }
        finally
        {
            Dispatcher.UIThread.Post(() => _isSignInInProgress = false);
        }
    }

    private bool CanSignIn() => !IsAuthenticated;

    private void OnAuthChanged(object? sender, AuthStateArgs args) => Dispatcher.UIThread.Post(RefreshAuthState);

    private void OnTunnelChanged(object? sender, TunnelStatusChangedArgs args) =>
        Dispatcher.UIThread.Post(() => RefreshTunnelStatus(args.Status));

    private void RefreshAuthState()
    {
        IsAuthenticated = _authService.IsAuthenticated;
        DisplayName = _authService.DisplayName ?? string.Empty;
        Email = _authService.Email ?? string.Empty;
        LoadAvatar(_authService.AvatarUrl);

        if (!_authService.IsAuthenticated)
            Remote = Off;
        else
            RefreshTunnelStatus(_tunnelStatus.Status);
    }

    private void SignInFailure(string message) => Dispatcher.UIThread.Post(() => SignInFailed?.Invoke(message));

    private void LoadAvatar(string? url)
    {
        if (url == _avatarUrl) return;
        _avatarUrl = url;
        AvatarImage = null;
        if (!string.IsNullOrWhiteSpace(url)) _ = LoadAvatarAsync(url);
    }

    private async Task LoadAvatarAsync(string url)
    {
        var bytes = await DownloadAsync(url).ConfigureAwait(true);
        if (url == _avatarUrl) AvatarImage = CreateAvatar(bytes);
    }

    private static async Task<byte[]> DownloadAsync(string url)
    {
        try
        {
            return await AvatarHttp.GetByteArrayAsync(url).ConfigureAwait(false);
        }
        catch
        {
            return [];
        }
    }

    internal static Bitmap? CreateAvatar(byte[] bytes)
    {
        if (bytes.Length == 0)
            return null;

        using var stream = new MemoryStream(bytes);
        return new Bitmap(stream);
    }

    private void RefreshTunnelStatus(TunnelStatus status)
    {
        Remote = status switch
        {
            Core.Tunnel.TunnelStatus.Connected => new Indicator("Online", Tone.Success),
            Core.Tunnel.TunnelStatus.Connecting or Core.Tunnel.TunnelStatus.Reconnecting => new Indicator("Connecting", Tone.Warning),
            Core.Tunnel.TunnelStatus.Incompatible => new Indicator("Error", Tone.Danger),
            _ => Off,
        };
    }

    public void Dispose()
    {
        _authService.StateChanged -= OnAuthChanged;
        _tunnelStatus.StatusChanged -= OnTunnelChanged;
    }
}

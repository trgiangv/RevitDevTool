using DevTools.Daemon.Core.Auth;
using DevTools.Ipc;

namespace DevTools.Daemon.Core.AotProbe;

internal sealed class CountingAuth : IAuthService
{
    public int SignIns { get; private set; }

    public bool IsAuthenticated => false;
    public string? AccessToken => null;
    public string? UserId => null;
    public string? Email => null;
    public string? DisplayName => null;
    public string? AvatarUrl => null;

    public event EventHandler<AuthStateArgs>? StateChanged
    {
        add { }
        remove { }
    }

    public Task<AuthResult> SignInAsync(CancellationToken ct = default)
    {
        SignIns++;
        return Task.FromResult(new AuthResult(true));
    }

    public Task SignOutAsync() => Task.CompletedTask;

    public Task<bool> RefreshAsync() => Task.FromResult(false);
}

namespace DevTools.Daemon.Core.Auth;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public string Issuer { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public int LoopbackPort { get; set; } = 17823;
    public string Scope { get; set; } = "openid profile email offline_access";

    public string UriPrefix => $"http://127.0.0.1:{LoopbackPort}/";
    public string RedirectUri => $"{UriPrefix}callback";
}

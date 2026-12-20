using DevTools.Ipc;

namespace DevTools.Daemon.Core.Tunnel;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public sealed class GatewayOptions
{
    public const string SectionName = "Gateway";

    private const string WssScheme = "wss://";
    private const string HttpsScheme = "https://";

    public string Url { get; set; } = string.Empty;

    public string HttpBaseUrl => Url.Replace(WssScheme, HttpsScheme).Replace(IpcConstants.RoutePaths.Tunnel, string.Empty);
}

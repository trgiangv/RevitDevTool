using DevTools.Daemon.Core.Auth;
using DevTools.Daemon.Core.Control;
using DevTools.Daemon.Core.Settings;
using DevTools.Daemon.Core.Tunnel;
using DevTools.Daemon.Core.Update;
using DevTools.Ipc;
using DevTools.Settings.Configs;
using DevTools.Update;
using DevTools.Update.Engine;
using DevTools.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using System.IO.Pipes;
using System.Text.Json;
using ZLogger;

namespace DevTools.Daemon.Core.AotProbe;

public static class CoreProbe
{
    public static async Task<string> RunAsync(string dataDirectory)
    {
        Environment.SetEnvironmentVariable(AppUtils.DataDirectoryVariable, dataDirectory);

        var lines = new List<string>();
        lines.AddRange(Compose());
        lines.AddRange(await ControlPipeAsync().ConfigureAwait(false));
        lines.AddRange(Store(dataDirectory));
        lines.AddRange(await StopAsync().ConfigureAwait(false));
        lines.AddRange(Startup());
        lines.AddRange(await ScheduleAsync(dataDirectory).ConfigureAwait(false));
        return string.Join('\n', lines);
    }

    private static async Task<IEnumerable<string>> ScheduleAsync(string dataDirectory)
    {
        var messages = new List<string>();
        using var factory = LoggerFactory.Create(logging => logging.AddZLoggerInMemory(processor => processor.MessageReceived += message =>
        {
            lock (messages) messages.Add(message);
        }));
        var builder = AppHostBuilder.CreateDaemonBuilder();
        builder.Services.Configure<UpdateEngineOptions>(options =>
        {
            options.InstallationPath = Path.Combine(dataDirectory, "installation.json");
            options.ChannelIndexUrl = new Uri("http://127.0.0.1:1/channels.json");
        });
        using var host = builder.Build();
        var options = Options.Create(new UpdateEngineOptions { StartupDelay = TimeSpan.Zero });
        using var scheduler = new UpdateScheduler(host.Services.GetRequiredService<UpdateEngine>(), options, factory.CreateLogger<UpdateScheduler>());
        await scheduler.StartAsync(CancellationToken.None).ConfigureAwait(false);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (Count(messages) == 0 && DateTime.UtcNow < deadline)
            await Task.Delay(20).ConfigureAwait(false);
        await scheduler.StopAsync(CancellationToken.None).ConfigureAwait(false);

        var first = Count(messages) == 0 ? "none" : messages[0];
        var end = first.IndexOf(". The next", StringComparison.Ordinal);
        return [$"schedule={(end < 0 ? first : first[..end])}"];
    }

    private static int Count(List<string> messages)
    {
        lock (messages) return messages.Count;
    }

    private static IEnumerable<string> Compose()
    {
        using var host = AppHostBuilder.CreateDaemonBuilder().Build();
        var services = host.Services;
        var auth = services.GetRequiredService<IOptions<AuthOptions>>().Value;
        var update = services.GetRequiredService<IOptions<UpdateEngineOptions>>().Value;
        var user = services.GetRequiredService<IOptions<UserSettings>>().Value;

        yield return $"auth={auth.Issuer}|{auth.ClientId}|{auth.LoopbackPort}|{auth.Scope}";
        yield return $"gateway={services.GetRequiredService<IOptions<GatewayOptions>>().Value.Url}";
        yield return $"update={update.PublicKey?.Length}|{update.ChannelIndexUrl}|{update.StartupDelay}";
        yield return $"user={user.Theme}|{user.AutoStartEnabled}";
        yield return $"hosted={string.Join(',', services.GetServices<IHostedService>().Select(service => service.GetType().Name).Order())}";
        yield return $"tools={string.Join(',', services.GetServices<McpServerTool>().Select(tool => tool.ProtocolTool.Name).Order())}";
        yield return $"resolved={string.Join(',', ResolvedNames(services))}";
    }

    private static IEnumerable<string> ResolvedNames(IServiceProvider services) =>
    [
        services.GetRequiredService<ControlHandler>().GetType().Name,
        services.GetRequiredService<ITunnelStatusProvider>().GetType().Name,
        services.GetRequiredService<IAuthService>().GetType().Name,
        services.GetRequiredService<UpdateEngine>().GetType().Name,
        services.GetRequiredService<DaemonUpdater>().GetType().Name,
        services.GetRequiredService<UserSettingsStore>().GetType().Name
    ];

    private static async Task<IEnumerable<string>> ControlPipeAsync()
    {
        var auth = new CountingAuth();
        var pipe = $"DevToolsDaemon_Probe_{Guid.NewGuid():N}";
        var service = new ControlHostedService(new ControlHandler(auth, NullLogger<ControlHandler>.Instance), NullLogger<ControlHostedService>.Instance) { PipeName = pipe };
        await service.StartAsync(CancellationToken.None).ConfigureAwait(false);

        await using (var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            await client.ConnectAsync(10_000).ConfigureAwait(false);
            await client.WriteAsync("{\"method\":\"control/sign_in\"}\n"u8.ToArray()).ConfigureAwait(false);
            await client.FlushAsync().ConfigureAwait(false);
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (auth.SignIns == 0 && DateTime.UtcNow < deadline)
                await Task.Delay(20).ConfigureAwait(false);
        }

        await service.StopAsync(CancellationToken.None).ConfigureAwait(false);
        return [$"signIns={auth.SignIns}"];
    }

    private static IEnumerable<string> Store(string dataDirectory)
    {
        var tokens = new TokenStore(Path.Combine(dataDirectory, "probe.dat"), NullLogger.Instance);
        tokens.Save(new TokenData { AccessToken = "access", RefreshToken = "refresh", ExpiresAt = 42, UserId = "user" });
        var loaded = tokens.TryLoad();
        tokens.Delete();
        yield return $"token={loaded?.AccessToken}|{loaded?.RefreshToken}|{loaded?.ExpiresAt}|{loaded?.UserId}|{File.Exists(Path.Combine(dataDirectory, "probe.dat"))}";

        var register = new GatewayRegisterMessage("register", "machine", "name", ["Revit"], new ProtocolSender("1.0.0", new ProtocolRange(1, 1)));
        yield return $"register={JsonSerializer.Serialize(register, ControlJsonContext.Default.GatewayRegisterMessage)}";

        using var host = AppHostBuilder.CreateDaemonBuilder().Build();
        host.Services.GetRequiredService<UserSettingsStore>().Update(settings => settings.Theme = AppTheme.Dark);
        yield return $"settings={File.ReadAllText(UserSettings.FilePath)}";
    }

    private static async Task<IEnumerable<string>> StopAsync()
    {
        var name = $"DevToolsMcp_Probe_{Guid.NewGuid():N}";
        using var signal = new EventWaitHandle(false, EventResetMode.ManualReset, name);
        var running = true;
        var process = Task.Run(() =>
        {
            signal.WaitOne();
            running = false;
        });

        var stopped = new McpShutdown(() => running ? [1] : [], TimeSpan.FromSeconds(10), name).Run();
        await process.ConfigureAwait(false);
        return [$"stopped={stopped}"];
    }

    private static IEnumerable<string> Startup()
    {
        var plain = new DaemonStartup([]).Run();
        var unknown = new DaemonStartup(["--select", "No such host"]).Run();
        return [$"startup={plain?.ToString() ?? "none"}|{unknown}"];
    }
}

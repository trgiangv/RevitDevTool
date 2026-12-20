using DevTools.Daemon.Core.Control;
using DevTools.Update.Autodesk;
using DevTools.Update.Engine;
using DevTools.Update.Installations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Velopack;
using Velopack.Locators;

namespace DevTools.Daemon.Core.Update;

public sealed class DaemonStartup(string[] args)
{
    public int? Run()
    {
        RunVelopackHooks();

        if (VelopackLocator.IsCurrentSet && VelopackLocator.Current.CurrentlyInstalledVersion is not null)
            StartupRegistration.CurrentUserRun.Refresh();

        return args.Contains(AppConstants.SelectArg, StringComparer.OrdinalIgnoreCase)
            ? RunSelectAsync().GetAwaiter().GetResult()
            : null;
    }

    private void RunVelopackHooks() =>
        VelopackApp.Build()
            .SetArgs(args)
            .SetAutoApplyOnStartup(false)
            .OnAfterInstallFastCallback(_ => StartupRegistration.CurrentUserRun.Enable())
            .OnBeforeUninstallFastCallback(_ =>
            {
                StartupRegistration.CurrentUserRun.Disable();
                UpdateEngine.RemoveBundles(new AutodeskBundles(AutodeskBundles.DefaultRoot), new InstallationStore(InstallationStore.DefaultPath));
            })
            .Run();

    private async Task<int> RunSelectAsync()
    {
        var components = PackageContents.TemplateComponents().ToDictionary(component => component.Description, StringComparer.OrdinalIgnoreCase);
        var names = Values(AppConstants.SelectArg).ToArray();
        var unknown = names.Where(name => !components.ContainsKey(name)).ToArray();
        if (names.Length == 0 || unknown.Length > 0)
        {
            Console.Error.WriteLine($"Unknown or missing --select value: {string.Join(", ", unknown)}. Known values: {string.Join(", ", components.Keys)}.");
            return 2;
        }

        using var host = AppHostBuilder.CreateUpdateHost();
        var engine = host.Services.GetRequiredService<UpdateEngine>();
        var policy = engine.Policy;
        policy.Mode = args.Contains(AppConstants.NotifyArg, StringComparer.OrdinalIgnoreCase) ? UpdateMode.Notify : UpdateMode.Auto;
        var selection = names.Select(name => components[name].Target).ToArray();
        var result = await engine.ApplySelectionAsync(selection, policy, Values(AppConstants.SourceArg).ToArray(), null, CancellationToken.None).ConfigureAwait(false);

        Console.WriteLine($"RevitDevTool {result.Version}: installed [{string.Join(", ", result.Applied)}], pending [{string.Join(", ", result.Pending)}], unavailable [{string.Join(", ", result.Unavailable)}].");
        StartupRegistration.CurrentUserRun.Enable();
        return result.Unavailable.Count == 0 ? 0 : 3;
    }

    private IEnumerable<string> Values(string name) =>
        args.Select((arg, index) => (arg, index))
            .Where(item => string.Equals(item.arg, name, StringComparison.OrdinalIgnoreCase) && item.index + 1 < args.Length)
            .Select(item => args[item.index + 1]);
}

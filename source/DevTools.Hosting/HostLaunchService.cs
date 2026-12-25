using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Diagnostics;

namespace DevTools.Hosting;

public sealed class HostLaunchService : IHostLaunchService
{
    private readonly IReadOnlyList<IHostPathResolver> _pathResolvers;
    private readonly IReadOnlyList<IHostArgumentBuilder> _argumentBuilders;
    private readonly IReadOnlyList<IHostStartupDialogSpec> _dialogSpecs;

    public HostLaunchService(
        IEnumerable<IHostPathResolver> pathResolvers,
        IEnumerable<IHostArgumentBuilder> argumentBuilders,
        IEnumerable<IHostStartupDialogSpec> dialogSpecs)
    {
        _pathResolvers = pathResolvers as IReadOnlyList<IHostPathResolver> ?? pathResolvers.ToArray();
        _argumentBuilders = argumentBuilders as IReadOnlyList<IHostArgumentBuilder> ?? argumentBuilders.ToArray();
        _dialogSpecs = dialogSpecs as IReadOnlyList<IHostStartupDialogSpec> ?? dialogSpecs.ToArray();
    }

    public static T? SingleFor<T>(IEnumerable<T> items, HostApp hostApp, Func<T, bool> supports)
    {
        return items.Where(supports).ToArray() switch
        {
            [] => default,
            [var one] => one,
            _ => throw new InvalidOperationException(
                $"Multiple {typeof(T).Name} registrations support {hostApp}."),
        };
    }

    public HostProcessStart Start(HostLaunchRequest request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.FilePath) && !File.Exists(request.FilePath))
            throw new InvalidOperationException($"File not found: {request.FilePath}");

        var pathResolver = SingleFor(_pathResolvers, request.HostApp, r => r.Supports(request.HostApp));
        var argumentBuilder = SingleFor(_argumentBuilders, request.HostApp, b => b.Supports(request.HostApp));
        if (pathResolver is null || argumentBuilder is null)
            throw new InvalidOperationException($"Launch not yet supported for {request.HostApp}.");

        var version = ResolveVersion(request, pathResolver);
        if (string.IsNullOrWhiteSpace(version))
            throw new InvalidOperationException($"No compatible {request.HostApp} version found.");

        var exePath = pathResolver.FindExecutable(
            request.HostApp,
            version ?? throw new InvalidOperationException($"No compatible {request.HostApp} version found."));
        if (string.IsNullOrWhiteSpace(exePath))
            throw new InvalidOperationException($"{request.HostApp} {version} installation not found.");

        var resolved = request with { Version = version };
        var arguments = argumentBuilder.Build(
            resolved,
            exePath ?? throw new InvalidOperationException($"{request.HostApp} {version} installation not found."));
        if (arguments.Count == 0)
            throw new InvalidOperationException($"Launch not yet supported for {request.HostApp}.");

        var process = StartProcess(request.HostApp, exePath, arguments);
        var dialogSpec = SingleFor(_dialogSpecs, request.HostApp, s => s.Supports(request.HostApp));
        var dialogSession = StartupDialogResolver.Start(dialogSpec, process.Id, cancellationToken);

        return new HostProcessStart(
            process,
            version,
            exePath,
            resolved.LanguageCulture,
            arguments,
            dialogSession);
    }

    /// <summary>
    /// Newest installed year when the request omits Version.
    /// Revit file-year selection lives in Hosting.Revit
    /// (<c>RevitFileAwareHostLaunchService</c>) and supplies Version before this runs.
    /// </summary>
    private static string? ResolveVersion(HostLaunchRequest request, IHostPathResolver pathResolver)
    {
        if (!string.IsNullOrWhiteSpace(request.Version))
            return request.Version;

        var installed = pathResolver.GetInstalledVersions(request.HostApp);
        return installed.Count > 0 ? installed[0] : null;
    }

    private static Process StartProcess(HostApp hostApp, string exePath, IReadOnlyList<string> arguments)
    {
        try
        {
            return HostProcessLauncher.Start(
                exePath,
                arguments,
                Path.GetDirectoryName(exePath) ?? Environment.CurrentDirectory);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to launch {hostApp}: {ex.Message}", ex);
        }
    }
}

public static class HostLaunchServiceCollectionExtensions
{
    public static IServiceCollection AddHostLaunchCore(this IServiceCollection services)
    {
        services.TryAddSingleton<HostLaunchService>();
        services.TryAddSingleton<IHostLaunchService>(static sp => sp.GetRequiredService<HostLaunchService>());
        return services;
    }
}

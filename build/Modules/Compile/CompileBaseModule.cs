using Build.Pipeline;
using ModularPipelines;
using ModularPipelines.Context;

namespace Build.Modules;

/// <summary>
///     Builds the first release configuration. Shared projects are mapped to
///     <c>Release</c>, so this produces <c>bin/Release/&lt;tfm&gt;</c> once.
/// </summary>
[DependsOn<ResolveConfigsModule>]
public sealed class CompileBaseModule(BuildRun run) : Module<string>
{
    protected override async Task<string> ExecuteAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        var configurationsResult = await context.GetModule<ResolveConfigsModule>();
        var configuration = configurationsResult.Value[0];

        await context.RunSubModuleAsync(configuration, token => SolutionCompile.RunAsync(context, run, configuration, token), cancellationToken);
        return configuration;
    }
}

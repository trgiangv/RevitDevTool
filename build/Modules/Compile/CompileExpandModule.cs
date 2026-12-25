using Build.Pipeline;
using ModularPipelines;
using ModularPipelines.Context;

namespace Build.Modules;

/// <summary>
///     Compile every release configuration after <see cref="CompileBaseModule"/>.
/// </summary>
[DependsOn<CompileBaseModule>]
[DependsOn<ResolveConfigsModule>]
public sealed class CompileExpandModule(BuildRun run) : Module
{
    protected override async Task ExecuteAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        var configurationsResult = await context.GetModule<ResolveConfigsModule>();
        var configurations = configurationsResult.Value;

        // Index 0 is CompileBaseModule. Later years stay sequential
        // because they still share bin\Release for mapped projects.
        foreach (var configuration in configurations.Skip(1))
        {
            await context.RunSubModuleAsync(configuration, token => SolutionCompile.RunAsync(context, run, configuration, token), cancellationToken);
        }
    }
}

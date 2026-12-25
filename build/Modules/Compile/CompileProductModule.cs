using Build.Pipeline;
using Build.Tools;
using ModularPipelines;
using ModularPipelines.Context;

namespace Build.Modules;

public sealed class CompileProductModule(BuildRun run) : Module
{
    protected override async Task ExecuteAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        foreach (var root in run.Product.Roots)
        {
            await context.RunSubModuleAsync(Path.GetFileNameWithoutExtension(root), token =>
                ModuleShell.DotNetAsync(context, run.Root, ["build", root, "-c", "Release"], token), cancellationToken);
        }
    }
}

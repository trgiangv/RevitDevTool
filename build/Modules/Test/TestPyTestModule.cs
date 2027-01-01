using Build.Pipeline;
using Build.Tools;
using ModularPipelines;
using ModularPipelines.Context;

namespace Build.Modules;

/// <summary>
///     Runs the pixi <c>lint</c> and <c>test</c> tasks of the pytest package. <c>lint</c> also covers the scripts the add-in
///     embeds, and no Python file of either may switch a check off inline.
/// </summary>
public sealed class TestPyTestModule(BuildRun run) : Module
{
    protected override async Task ExecuteAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        var suppressions = PythonSuppressions.Find(run.Root);
        if (suppressions.Count > 0)
        {
            throw new InvalidOperationException($"Move these into ruff.toml or ty.toml, or fix the code:{Environment.NewLine}{string.Join(Environment.NewLine, suppressions)}");
        }

        await ModuleShell.PixiAsync(context, run.Root, ["lint"], cancellationToken);
        await ModuleShell.PixiAsync(context, run.Root, ["test"], cancellationToken);
    }
}

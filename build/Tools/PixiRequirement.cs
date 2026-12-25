using ModularPipelines;
using ModularPipelines.Exceptions;
using ModularPipelines.Options;
using ModularPipelines.Requirements;

namespace Build.Tools;

/// <summary>
///     Stops a pytest run before its first module when <c>pixi</c> is missing.
/// </summary>
internal sealed class PixiRequirement : PipelineRequirement
{
    private const string Missing = "pixi is not on PATH; install it from https://pixi.sh to build the pytest product.";

    public override async Task<RequirementDecision> EvaluateAsync(IPipelineContext context, CancellationToken cancellationToken)
    {
        try
        {
            await context.Shell.RunAsync("pixi", ["--version"], new CommandExecutionOptions(), cancellationToken);
            return RequirementDecision.Passed;
        }
        catch (ToolNotFoundException)
        {
            return RequirementDecision.Failed(Missing);
        }
    }
}

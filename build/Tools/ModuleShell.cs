using ModularPipelines;
using ModularPipelines.Context;
using ModularPipelines.Options;

namespace Build.Tools;

/// <summary>
///     Runs <c>dotnet</c> and <c>pixi</c> inside a pipeline module, so the output lands in the module's log.
/// </summary>
internal static class ModuleShell
{
    public const string PyTestProject = "source/RevitDevTool.PyTest";

    public static Task<CommandResult> DotNetAsync(IModuleContext context, string root, IEnumerable<string> arguments, CancellationToken cancellationToken, bool throwOnError = true) =>
        RunAsync(context, "dotnet", root, arguments, cancellationToken, throwOnError);

    public static Task<CommandResult> PixiAsync(IModuleContext context, string root, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        var project = Path.Combine(root, PyTestProject);
        return RunAsync(context, "pixi", project, ["run", "--manifest-path", Path.Combine(project, "pyproject.toml"), .. arguments], cancellationToken, throwOnError: true);
    }

    private static Task<CommandResult> RunAsync(IModuleContext context, string tool, string workingDirectory, IEnumerable<string> arguments, CancellationToken cancellationToken, bool throwOnError) =>
        context.Shell.RunAsync(
            tool,
            arguments.ToArray(),
            new CommandExecutionOptions { WorkingDirectory = workingDirectory, ThrowOnNonZeroExitCode = throwOnError },
            cancellationToken);
}

using Build.Modules;
using Build.Options;
using Build.Products;
using Build.Tools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModularPipelines;

namespace Build.Pipeline;

/// <summary>
///     The modules of each stage of one run. The add-in pack bundles what the compile left in <see cref="AddinHosts"/>;
///     the other packs build what they ship themselves. <c>pytest</c> has no .NET compile.
/// </summary>
public static class ProductPipeline
{
    private const int KeptRuns = 10;

    public static async Task RunAsync(BuildRun run) => await Create(run).RunAsync();

    public static PipelineBuilder Create(BuildRun run)
    {
        var builder = ModularPipelines.Pipeline.CreateBuilder();
        builder.Configuration.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"));
        builder.Configuration.AddUserSecrets<BuildRun>();
        builder.Configuration.AddEnvironmentVariables();

        builder.Services.AddOptions<BundleOptions>().Bind(builder.Configuration.GetSection("Bundle"));
        builder.Services.AddOptions<UpdateOptions>().Bind(builder.Configuration.GetSection("Update"));
        builder.Services.AddSingleton(run);
        builder.ConfigureOptions(options => options with
        {
            RunReport = options.RunReport with
            {
                HistoryRetention = KeptRuns,
                PipelineIdentity = $"{run.Product.Name} {run.Stages} {run.HostVersion}".TrimEnd()
            }
        });
        if (run.Product == Product.PyTest) builder.AddRequirement<PixiRequirement>();
        AddModules(builder, run);
        return builder;
    }

    private static void AddModules(PipelineBuilder builder, BuildRun run)
    {
        var product = run.Product;
        if (run.Has(Stage.Compile) && product.IsDotNet) AddCompile(builder, product);
        if (run.Has(Stage.Test)) AddTests(builder, product);
        if (run.Has(Stage.Pack)) AddPack(builder, product);
    }

    private static void AddCompile(PipelineBuilder builder, Product product)
    {
        if (product != Product.Addin)
        {
            builder.AddModule<CompileProductModule>();
            return;
        }

        builder.AddModule<ResolveConfigsModule>();
        builder.AddModule<CompileBaseModule>();
        builder.AddModule<CompileExpandModule>();
    }

    private static void AddTests(PipelineBuilder builder, Product product)
    {
        if (product == Product.PyTest) builder.AddModule<TestPyTestModule>();
        else builder.AddModule<TestProductModule>();
    }

    private static void AddPack(PipelineBuilder builder, Product product)
    {
        if (product == Product.Daemon) builder.AddModule<PackDaemonModule>();
        if (product == Product.NetTest) builder.AddModule<PackTestAdapterModule>();
        if (product == Product.PyTest) builder.AddModule<PackPyTestModule>();
        if (product != Product.Addin) return;

        builder.AddModule<CreateBundleModule>();
        builder.AddModule<PackPayloadsModule>();
        builder.AddModule<GenerateUpdateManifestModule>();
    }
}

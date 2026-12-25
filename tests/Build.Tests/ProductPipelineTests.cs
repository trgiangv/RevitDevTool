using Build.Pipeline;

namespace Build.Tests;

[TestClass]
public sealed class ProductPipelineTests
{
    public static IEnumerable<object[]> Runs =>
        from product in Product.All
        from stages in new[] { Stage.Compile, Stage.Test, Stage.Compile | Stage.Test, Stage.Pack, Stage.Release }
        where product.IsDotNet || stages != Stage.Compile
        select new object[] { product.Name, stages };

    [TestMethod]
    [DynamicData(nameof(Runs))]
    public async Task Every_product_and_stage_builds_a_valid_pipeline(string productName, Stage stages)
    {
        var product = Product.All.Single(item => item.Name == productName);
        var version = new ProductVersion(product, "0.0.0-test", true, null);

        await using var pipeline = await ProductPipeline.Create(new BuildRun(Path.GetTempPath(), product, stages, version)).BuildAsync();
        var plan = await pipeline.PlanAsync();

        Assert.IsNotEmpty(plan.Waves);
    }
}

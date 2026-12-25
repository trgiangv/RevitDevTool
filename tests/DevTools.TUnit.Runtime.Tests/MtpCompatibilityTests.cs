using DevTools.Testing.Abstractions.Contracts;
using Microsoft.Testing.Platform.Extensions.Messages;

namespace DevTools.TUnit.Runtime.Tests;

[TestClass]
public sealed class MtpCompatibilityTests
{
    [TestMethod]
    public void Runtime_references_no_api_removed_in_mtp_3()
    {
        var removed = RemovedPlatformApis.ReferencedBy(typeof(TUnitRuntimeSession).Assembly.Location);

        Assert.IsEmpty(removed, string.Join(", ", removed));
    }

#pragma warning disable CS0618, MTP0001
    [TestMethod]
    public void Mtp_2_cancelled_state_maps_to_cancelled()
    {
        var exception = Thrown(new OperationCanceledException("stopped"));
        var node = new TestNode
        {
            Uid = new TestNodeUid("case"),
            DisplayName = "Case",
            Properties = new PropertyBag(new CancelledTestNodeStateProperty(exception, "run stopped")),
        };

        var result = TUnitEngineResults.Map([node]).Single();

        Assert.IsTrue(TUnitEngineResults.IsTerminal(node));
        Assert.AreEqual(TestOutcomes.Cancelled, result.Outcome);
        Assert.AreEqual("run stopped", result.Message);
        Assert.AreEqual(exception.StackTrace, result.StackTrace);
    }

    [TestMethod]
    public void Mtp_2_cancelled_state_without_explanation_uses_the_exception_message()
    {
        var node = new TestNode
        {
            Uid = new TestNodeUid("case"),
            DisplayName = "Case",
            Properties = new PropertyBag(new CancelledTestNodeStateProperty(new OperationCanceledException("stopped"))),
        };

        var result = TUnitEngineResults.Map([node]).Single();

        Assert.AreEqual("stopped", result.Message);
    }
#pragma warning restore CS0618, MTP0001

    private static Exception Thrown(Exception exception)
    {
        try
        {
            throw exception;
        }
        catch (Exception caught)
        {
            return caught;
        }
    }
}

using Absent;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NoExecute;

[TestClass]
public sealed class HostTypeTests
{
    [TestMethod]
    [DataRow(1)]
    public void ListedBesideHostTypes(int value)
    {
        var kind = (HostKind)value;
        Func<HostKind, bool> same = found => found == kind;
        Assert.IsTrue(same(HostKind.Sheet) && new Handler() is IHostHandler);
    }

    private sealed class Handler : IHostHandler;
}

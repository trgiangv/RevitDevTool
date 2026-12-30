using Absent;

namespace HostMembers;

[TestClass]
public sealed class PlainTests
{
    [TestMethod]
    public void Listed()
    {
    }
}

[TestClass]
public sealed class HostBaseTests : IHostHandler
{
    [TestMethod]
    public void NotListed()
    {
    }
}

public static class Outer
{
    [TestClass]
    public sealed class HostFieldTests
    {
        private readonly HostKind _kind = HostKind.Sheet;

        [TestMethod]
        public void NotListed()
        {
            Assert.AreEqual(HostKind.Sheet, _kind);
        }
    }
}

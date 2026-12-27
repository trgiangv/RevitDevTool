using MissingReferenceDependency;

namespace MissingReferenceConsumer;

public sealed class BrokenCommand : MissingBase, IMissingContract
{
    public void Run()
    {
    }
}

[Obsolete("marker")]
public sealed class MarkedCommand : MissingBase;

public sealed class WorkingCommand : IDisposable
{
    public MissingValue? Value { get; set; }

    [MissingMarker]
    [Obsolete("marker")]
    public void Run()
    {
    }

    public void Dispose()
    {
    }
}

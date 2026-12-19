namespace DevTools.Testing.Host.Loading;

public class TestingGenerationBuildException : Exception
{
    public TestingGenerationBuildException(string message)
        : base(message)
    {
    }

    public TestingGenerationBuildException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

using System.IO;

namespace DevTools.Execution.Providers;

internal sealed class TempFileCollection(IEnumerable<string> files) : IDisposable
{
    private readonly string[] _files = files.ToArray();

    public void Dispose()
    {
        foreach (var file in _files)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // ignore
            }
        }
    }
}

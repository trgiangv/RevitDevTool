using System.Text;

namespace DevTools.Daemon.Core.AotProbe;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var output = await CoreProbe.RunAsync(args[0]).ConfigureAwait(false);
        await Console.Out.WriteAsync(output).ConfigureAwait(false);
        return 0;
    }
}

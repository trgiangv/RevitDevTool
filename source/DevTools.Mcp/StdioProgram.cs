using DevTools.FileMetadata.Acad;
using DevTools.FileMetadata.Core;
using DevTools.FileMetadata.Revit;
using DevTools.Hosting;
using DevTools.Hosting.Acad;
using DevTools.Hosting.Revit;
using DevTools.Ipc;
using DevTools.Mcp.Engine;
using DevTools.Mcp.Stdio;
using DevTools.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.IO;
using ZLogger;
using ZLogger.Providers;

namespace DevTools.Mcp;

internal sealed class StdioProgram
{
    public static async Task<int> Main()
    {
        try
        {
            var streams = new StdioStreams(Console.OpenStandardInput(), Console.OpenStandardOutput());
            var builder = CreateBuilder(streams, Environment.GetEnvironmentVariable(IpcConstants.McpShutdownEventVariable) is { Length: > 0 } custom ? custom : IpcConstants.McpShutdownEvent);
            AddFileLogging(builder.Logging);
            using var host = builder.Build();
            await host.RunAsync().ConfigureAwait(false);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    internal static HostApplicationBuilder CreateBuilder(StdioStreams streams, string shutdownEvent)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.Services.AddLogging();
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(3));
        builder.Services
            .AddFileMetadataReaders()
            .AddRevitFileMetadataReader()
            .AddAcadFileMetadataReader();
        builder.Services.AddMcp().AddHostScan();
        builder.Services.AddHostLaunchCore();
        builder.Services.AddRevitLaunch(RevitFileMetadataReader.TryReadRevitVersion);
        builder.Services.AddAcadLaunch();
        builder.Services.AddSingleton(streams);
        builder.Services.AddSingleton(new ShutdownEvent(shutdownEvent));
        builder.Services.AddHostedService<ShutdownEventService>();
        builder.Services.AddHostedService<StdioService>();
        return builder;
    }

    private static void AddFileLogging(ILoggingBuilder logging)
    {
        var folder = Path.Combine(AppUtils.GetApplicationDataPath(), "logs");
        Directory.CreateDirectory(folder);
        var pid = Environment.ProcessId;
        logging.AddZLoggerRollingFile(
            (timestamp, seq) => Path.Combine(folder, $"log_{pid}_{timestamp:yyyyMMddHH}_{seq:D3}.log"),
            RollingInterval.Hour);
        logging.AddFilter("ModelContextProtocol", LogLevel.Warning);
    }
}

using AcadDevTool.Logging.Enums;
using DevTools.Hosting;
using DevTools.Presentation;
using DevTools.Settings;
using DevTools.Settings.Configs;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.IO;
using ZLogger;
using AppUtils = DevTools.Utilities.AppUtils;

namespace AcadDevTool.Settings;

public sealed class SettingsService(IFileConfig<PathOptions> fileConfig, IHostAppInfo hostApp, ILogger<SettingsService> logger) : IAcadSettingsService
{
    public HashSet<AcadEnricher> AcadEnrichers { get; set; } =
        [AcadEnricher.AcadVersion, AcadEnricher.AcadDocumentTitle];

    private GeneralConfig? _generalConfig;
    private LogConfig? _logConfig;
    private AcadExecutionConfig? _executionConfig;
    private AcadMcpRegistryConfig? _mcpRegistryConfig;

    public GeneralConfig GeneralConfig
    {
        get
        {
            _generalConfig ??= CreateDefaultGeneralConfig();
            return _generalConfig;
        }
    }

    public LogConfig LogConfig
    {
        get
        {
            _logConfig ??= new LogConfig();
            EnsureLogFolder(_logConfig);
            return _logConfig;
        }
    }

    public ExecutionConfig ExecutionConfig
    {
        get
        {
            _executionConfig ??= new AcadExecutionConfig();
            return _executionConfig;
        }
    }

    public McpRegistryConfig McpRegistryConfig
    {
        get
        {
            _mcpRegistryConfig ??= new AcadMcpRegistryConfig();
            return _mcpRegistryConfig;
        }
    }

    public void SaveSettings()
    {
        SaveConfig(_generalConfig);
        SaveLogSettings();
        SaveExecutionSettings();
        SaveMcpRegistrySettings();
    }

    public void LoadSettings()
    {
        LoadApplicationSettings();
        LoadLogSettings();
        LoadExecutionSettings();
        LoadMcpRegistrySettings();
    }

    public void ResetSettings()
    {
        _generalConfig = CreateDefaultGeneralConfig();
        _logConfig = new LogConfig();
        EnsureLogFolder(_logConfig);
        PresentationTraceSources.DataBindingSource.Switch.Level = _logConfig.TraceListener.WpfTraceLevel;
        PresentationTraceListenerHelper.ApplyPresentationTraceSwitches(_logConfig.TraceListener.WpfTraceLevel);
    }

    private void SaveConfig<T>(T? config) where T : class
    {
        if (config is null) return;
        fileConfig.Save(config);
    }

    private void SaveLogSettings()
    {
        if (_logConfig is null) return;
        fileConfig.Save(_logConfig);
        PresentationTraceSources.DataBindingSource.Switch.Level = _logConfig.TraceListener.WpfTraceLevel;
    }

    private void SaveExecutionSettings()
    {
        if (_executionConfig is null) return;
        _executionConfig.DotnetAssemblyPaths.RemoveAll(path => !File.Exists(path));
        _executionConfig.ScriptFolderPaths.RemoveAll(path => !Directory.Exists(path));
        fileConfig.Save(_executionConfig, HostFileName(nameof(ExecutionConfig)));
    }

    private void SaveMcpRegistrySettings()
    {
        if (_mcpRegistryConfig is null) return;
        _mcpRegistryConfig.DotnetPaths.RemoveAll(path =>
            string.IsNullOrWhiteSpace(path) ||
            !File.Exists(path) ||
            !string.Equals(Path.GetExtension(path), ".dll", StringComparison.OrdinalIgnoreCase));
        _mcpRegistryConfig.PythonPaths.RemoveAll(path =>
            string.IsNullOrWhiteSpace(path) || !Directory.Exists(path));
        fileConfig.Save(_mcpRegistryConfig, HostFileName(nameof(McpRegistryConfig)));
    }

    private void LoadApplicationSettings()
    {
        try { _generalConfig = fileConfig.Load<GeneralConfig>(); }
        catch (Exception ex) { logger.ZLogError($"Application settings loading error: {ex.Message}"); }
        _generalConfig ??= CreateDefaultGeneralConfig();
    }

    private static GeneralConfig CreateDefaultGeneralConfig()
    {
        return new GeneralConfig { Theme = AppTheme.Auto };
    }

    private void LoadLogSettings()
    {
        try { _logConfig = fileConfig.Load<LogConfig>(); }
        catch (Exception ex) { logger.ZLogError($"Log settings loading error: {ex.Message}"); }

        if (_logConfig is null)
        {
            _logConfig = new LogConfig();
            EnsureLogFolder(_logConfig);
        }
        else
        {
            EnsureLogFolder(_logConfig);
            PresentationTraceSources.DataBindingSource.Switch.Level = _logConfig.TraceListener.WpfTraceLevel;
        }
    }

    private void LoadExecutionSettings()
    {
        try { _executionConfig = LoadHostConfig<AcadExecutionConfig>(nameof(ExecutionConfig)); }
        catch (Exception ex) { logger.ZLogError($"Code execute settings loading error: {ex.Message}"); }
        _executionConfig ??= new AcadExecutionConfig();
    }

    private void LoadMcpRegistrySettings()
    {
        try { _mcpRegistryConfig = LoadHostConfig<AcadMcpRegistryConfig>(nameof(McpRegistryConfig)); }
        catch (Exception ex) { logger.ZLogError($"MCP registry settings loading error: {ex.Message}"); }
        _mcpRegistryConfig ??= new AcadMcpRegistryConfig();
    }

    /// <summary>
    /// Each product of the AutoCAD family has its own file, such as Civil3DExecutionConfig.json.
    /// A product with no file yet starts from the one that they all shared, which plain AutoCAD keeps.
    /// </summary>
    private T? LoadHostConfig<T>(string name) where T : class
    {
        var file = HostFileName(name);
        if (File.Exists(fileConfig.Options.GetSettingsPath(file)))
            return fileConfig.Load<T>(file);

        var shared = fileConfig.Load<T>();
        if (shared is not null)
            fileConfig.Save(shared, file);
        return shared;
    }

    private string HostFileName(string name) => hostApp.Host is HostApp.AutoCad ? $"Acad{name}" : $"{hostApp.Host}{name}";

    private void EnsureLogFolder(LogConfig config)
    {
        if (AppUtils.IsValidPath(config.FileLogging.LogFolder)) return;
        config.FileLogging.LogFolder = fileConfig.Options.LogsDirectory;
    }
}

namespace DevTools.Settings;

/// <summary>
/// Abstraction for configuration persistence operations.
/// </summary>
public interface IFileConfig<out TOptions> where TOptions : class
{
    /// <summary>
    /// Configuration options.
    /// </summary>
    TOptions Options { get; }

    /// <summary>
    /// Load configuration of type T
    /// </summary>
    /// <typeparam name="T">Configuration type.</typeparam>
    /// <param name="name">File name without extension. The type name when null.</param>
    /// <returns>Loaded configuration or null if not found.</returns>
    T? Load<T>(string? name = null) where T : class;

    /// <summary>
    /// Save configuration
    /// </summary>
    /// <typeparam name="T">Configuration type.</typeparam>
    /// <param name="config">Configuration object to save.</param>
    /// <param name="name">File name without extension. The type name when null.</param>
    void Save<T>(T config, string? name = null) where T : class;
}

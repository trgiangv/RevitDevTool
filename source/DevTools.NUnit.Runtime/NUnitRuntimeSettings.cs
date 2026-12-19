using NUnit;

namespace DevTools.NUnit.Runtime;

internal static class NUnitRuntimeSettings
{
    public static Dictionary<string, object> Create(string workDirectory) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            [FrameworkPackageSettings.NumberOfTestWorkers] = 0,
            [FrameworkPackageSettings.WorkDirectory] = workDirectory,
            [FrameworkPackageSettings.RunOnMainThread] = true,
        };
}

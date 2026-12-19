using DevTools.Testing.Abstractions.Contracts;
using DevTools.Testing.Transport;
using System.Diagnostics;
using System.Reflection;

namespace DevTools.Testing.Host.Loading;

public sealed class TestingRuntimeIncompatibleException(string message) : Exception(message);

internal static class RuntimeCompatChecker
{
    public static RuntimeManifest Check(TestFrameworkId frameworkId, string outputDirectory)
    {
        var adapterVersion = RuntimeManifest.ReadAdapterVersion(outputDirectory);
        var manifest = RuntimeManifest.TryRead(outputDirectory, frameworkId)
            ?? throw new TestingRuntimeIncompatibleException(TestingProtocol.NoRuntimeManifest(adapterVersion));

        if (TestingProtocol.RuntimeMismatch(manifest, adapterVersion) is { } mismatch)
            throw new TestingRuntimeIncompatibleException(mismatch);

        if (!File.Exists(FrameworkPath(manifest, outputDirectory)))
        {
            throw new TestingRuntimeIncompatibleException(
                $"{manifest.Assembly}.dll was not found beside the {manifest.Framework} test assembly. " +
                $"Reference the {manifest.Framework} package in the test project.");
        }

        return manifest;
    }

    public static string ReadFrameworkVersion(RuntimeManifest manifest, string outputDirectory)
    {
        var path = FrameworkPath(manifest, outputDirectory);
        var product = FileVersionInfo.GetVersionInfo(path).ProductVersion;
        if (!string.IsNullOrWhiteSpace(product))
            return RuntimeManifest.DisplayVersion(product!);

        return RuntimeManifest.Display(
            AssemblyName.GetAssemblyName(path).Version
            ?? throw new TestingGenerationBuildException($"{manifest.Assembly}.dll has no assembly version."));
    }

    private static string FrameworkPath(RuntimeManifest manifest, string outputDirectory) =>
        Path.Combine(outputDirectory, manifest.Assembly + ".dll");
}

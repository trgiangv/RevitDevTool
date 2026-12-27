using System.Reflection;

namespace DevTools.Mcp.Revit.Cloud;

internal static class AutodeskAuth
{
    private const string AssemblyName = "SSONET";
    private const string SessionType = "Autodesk.Revit.AdWebServicesBase";

    public static string ReadToken()
    {
        var session = FindType()?.GetMethod("GetInstance", BindingFlags.Static | BindingFlags.Public)?.Invoke(null, null);
        var read = session?.GetType().GetMethod("GetOAuth2AccessToken", Type.EmptyTypes)
            ?? throw new InvalidOperationException("This host version does not expose its Autodesk sign-in.");

        return read.Invoke(session, null) is string { Length: > 0 } token
            ? token
            : throw new InvalidOperationException("Nobody is signed in to Autodesk in the host. Sign in there and retry.");
    }

    private static Type? FindType()
    {
        var assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(loaded => loaded.GetName().Name == AssemblyName)
            ?? Assembly.Load(AssemblyName);
        return assembly.GetType(SessionType);
    }
}

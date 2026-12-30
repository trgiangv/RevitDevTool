using DevTools.Testing.Mtp;
using Microsoft.VisualStudio.TestPlatform.MSTestAdapter.PlatformServices.SourceGeneration;
using System.Reflection;

namespace DevTools.MSTest.Runtime;

/// <summary>
/// Registers the test assembly with MSTest. The invokers MSTest calls for a constructor,
/// a fixture method or a test method run it on the <see cref="ThreadContext"/>. A generic
/// test method has no invoker: MSTest closes it itself.
/// </summary>
internal static class MSTestAssemblyRegistration
{
    private const BindingFlags Declared =
        BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static void Register(Assembly testAssembly, ThreadContext threadContext)
    {
        ArgumentNullException.ThrowIfNull(testAssembly);
        ArgumentNullException.ThrowIfNull(threadContext);
        var testClasses = testAssembly.GetTypes()
            .Where(type => type.IsClass && !type.ContainsGenericParameters && type.IsDefined(typeof(TestClassAttribute), inherit: true))
            .ToArray();
        ReflectionMetadataHook.Register(
            testAssembly,
            Type.EmptyTypes,
            new Dictionary<Type, MethodInfo[]>(),
            new Dictionary<Type, Attribute[]>(),
            [],
            MethodInvokers(testClasses, threadContext),
            testClasses.Where(type => !type.IsAbstract).ToDictionary(type => type, type => ConstructorInvokers(type, threadContext)),
            new Dictionary<PropertyInfo, Action<object?, object?>>());
    }

    private static Dictionary<MethodInfo, Func<object?, object?[]?, object?>> MethodInvokers(
        IEnumerable<Type> testClasses,
        ThreadContext threadContext) =>
        testClasses
            .SelectMany(WithBaseTypes)
            .Distinct()
            .SelectMany(type => type.GetMethods(Declared))
            .Where(method => !method.ContainsGenericParameters)
            .ToDictionary(
                method => method,
                method => new Func<object?, object?[]?, object?>(
                    (instance, arguments) => threadContext.InvokeMember(() => method.Invoke(instance, arguments))));

    private static ConstructorInvokerInfo[] ConstructorInvokers(Type testClass, ThreadContext threadContext) =>
        testClass.GetConstructors()
            .Select(constructor => new ConstructorInvokerInfo(
                constructor.GetParameters().Select(parameter => parameter.ParameterType).ToArray(),
                arguments => threadContext.Invoke(() => constructor.Invoke(arguments))))
            .ToArray();

    private static IEnumerable<Type> WithBaseTypes(Type testClass)
    {
        for (var type = testClass; type is not null && type != typeof(object); type = type.BaseType)
            yield return type;
    }
}

using Build.Tools;
using DevTools.BindingFixer;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Build.Tests;

[TestClass]
public sealed class InitSetterBindingTests
{
    private string _folder = null!;

    [TestInitialize]
    public void Create() => _folder = Directory.CreateTempSubdirectory("init-setter").FullName;

    [TestCleanup]
    public void Delete() => Directory.Delete(_folder, recursive: true);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Caller_of_another_build_is_named(bool compiledAgainstOwn)
    {
        WriteCaller(Library(compiledAgainstOwn));
        File.WriteAllBytes(Path.Combine(_folder, "Lib.dll"), Library(!compiledAgainstOwn));

        var broken = InitSetterBinding.Broken(_folder);

        Assert.HasCount(1, broken);
        Assert.StartsWith("App calls Lib.Options.set_Value", broken[0]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Fixer_binds_the_caller_to_the_shipped_build(bool compiledAgainstOwn)
    {
        WriteCaller(Library(compiledAgainstOwn));
        File.WriteAllBytes(Path.Combine(_folder, "Lib.dll"), Library(!compiledAgainstOwn));
        Assert.ThrowsExactly<MissingMethodException>(RunCaller);

        var changed = InitSetterFixer.Fix(_folder, []);

        Assert.AreEqual(("App.dll", 1), Assert.ContainsSingle(changed));
        Assert.IsEmpty(InitSetterBinding.Broken(_folder));
        RunCaller();
    }

    [TestMethod]
    [DataRow("Copy.dll")]
    [DataRow("Other.dll")]
    public void Copy_under_another_name_is_ignored(string copy)
    {
        var compiled = Library(ownIsExternalInit: false);
        WriteCaller(compiled);
        File.WriteAllBytes(Path.Combine(_folder, "Lib.dll"), Library(ownIsExternalInit: true));
        File.WriteAllBytes(Path.Combine(_folder, copy), compiled);

        Assert.HasCount(1, InitSetterBinding.Broken(_folder));
        Assert.AreEqual(("App.dll", 1), Assert.ContainsSingle(InitSetterFixer.Fix(_folder, [])));

        Assert.IsEmpty(InitSetterBinding.Broken(_folder));
        RunCaller();
    }

    [TestMethod]
    public void Fixer_leaves_a_working_caller_alone()
    {
        var library = Library(ownIsExternalInit: true);
        WriteCaller(library);
        File.WriteAllBytes(Path.Combine(_folder, "Lib.dll"), library);
        var before = File.ReadAllBytes(Path.Combine(_folder, "App.dll"));

        Assert.IsEmpty(InitSetterFixer.Fix(_folder, []));
        Assert.AreSequenceEqual(before, File.ReadAllBytes(Path.Combine(_folder, "App.dll")));
    }

    [TestMethod]
    public void Fixer_reads_compile_references_before_its_own_runtime()
    {
        var windowsBase = WindowsBase();
        var reference = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, "ref")).FullName, "WindowsBase.dll");
        File.WriteAllBytes(reference, windowsBase);
        WriteCaller(Library(ownIsExternalInit: false), Assembly.Load(windowsBase).GetType("Lib.Priority", throwOnError: true));
        File.WriteAllBytes(Path.Combine(_folder, "Lib.dll"), Library(ownIsExternalInit: true));

        Assert.AreEqual(("App.dll", 1), Assert.ContainsSingle(InitSetterFixer.Fix(_folder, [reference])));
        RunCaller();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Caller_of_the_same_build_passes(bool ownIsExternalInit)
    {
        var library = Library(ownIsExternalInit);
        WriteCaller(library);
        File.WriteAllBytes(Path.Combine(_folder, "Lib.dll"), library);

        Assert.IsEmpty(InitSetterBinding.Broken(_folder));
    }

    [TestMethod]
    public void Library_that_is_not_shipped_is_skipped()
    {
        WriteCaller(Library(ownIsExternalInit: false));
        File.WriteAllText(Path.Combine(_folder, "native.dll"), "not a managed image");

        Assert.IsEmpty(InitSetterBinding.Broken(_folder));
    }

    private void RunCaller()
    {
        var context = new AssemblyLoadContext("app", isCollectible: true);
        context.Resolving += (_, name) => Load(name.Name!);
        try
        {
            Load("App").GetType("App.Program", throwOnError: true)!.GetMethod("Run")!.CreateDelegate<Action>()();
        }
        finally
        {
            context.Unload();
        }

        Assembly Load(string name) => context.LoadFromStream(new MemoryStream(File.ReadAllBytes(Path.Combine(_folder, name + ".dll"))));
    }

    /// <summary><c>Lib.Options.Value { init; }</c>, as a net8 build or as a netstandard2.0 build has it.</summary>
    private static byte[] Library(bool ownIsExternalInit)
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName("Lib"), typeof(object).Assembly);
        var module = assembly.DefineDynamicModule("Lib");
        var modifier = ownIsExternalInit
            ? module.DefineType(typeof(IsExternalInit).FullName!, TypeAttributes.Abstract | TypeAttributes.Sealed).CreateType()
            : typeof(IsExternalInit);
        var options = module.DefineType("Lib.Options", TypeAttributes.Public);
        options.DefineMethod(
                "set_Value", MethodAttributes.Public | MethodAttributes.Static, CallingConventions.Standard,
                typeof(void), [modifier], null, [typeof(int)], null, null)
            .GetILGenerator().Emit(OpCodes.Ret);
        options.CreateType();
        return Save(assembly);
    }

    /// <summary>.NET has a WindowsBase of its own, without this enum.</summary>
    private static byte[] WindowsBase()
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName("WindowsBase"), typeof(object).Assembly);
        var priority = assembly.DefineDynamicModule("WindowsBase").DefineEnum("Lib.Priority", TypeAttributes.Public, typeof(int));
        priority.DefineLiteral("Background", 4);
        priority.CreateType();
        return Save(assembly);
    }

    private void WriteCaller(byte[] compiledAgainst, Type? defaultValue = null)
    {
        var setter = Assembly.Load(compiledAgainst).GetType("Lib.Options", throwOnError: true)!.GetMethod("set_Value")!;
        var assembly = new PersistedAssemblyBuilder(new AssemblyName("App"), typeof(object).Assembly);
        var type = assembly.DefineDynamicModule("App").DefineType("App.Program", TypeAttributes.Public);
        var il = type.DefineMethod("Run", MethodAttributes.Public | MethodAttributes.Static).GetILGenerator();
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Call, setter);
        il.Emit(OpCodes.Ret);
        if (defaultValue != null)
        {
            var method = type.DefineMethod("Wait", MethodAttributes.Public | MethodAttributes.Static, typeof(void), [defaultValue]);
            method.DefineParameter(1, ParameterAttributes.Optional | ParameterAttributes.HasDefault, "priority").SetConstant(4);
            method.GetILGenerator().Emit(OpCodes.Ret);
        }

        type.CreateType();
        File.WriteAllBytes(Path.Combine(_folder, "App.dll"), Save(assembly));
    }

    private static byte[] Save(PersistedAssemblyBuilder assembly)
    {
        using var stream = new MemoryStream();
        assembly.Save(stream);
        return stream.ToArray();
    }
}

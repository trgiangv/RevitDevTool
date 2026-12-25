# MSTest patterns

Opt in with `TestingFramework=mstest`. The project is `Sdk="MSTest.Sdk/<version>"`
(or `Microsoft.NET.Sdk` with `EnableMSTestRunner=true`).

Project setup: [project-setup.md](project-setup.md). Shared rules:
[test-patterns.md](test-patterns.md). Filters: [mtp-filter.md](mtp-filter.md).

```xml
<Project Sdk="MSTest.Sdk/4.5.3">
  <PropertyGroup>
    <TestingFramework>mstest</TestingFramework>
  </PropertyGroup>
</Project>
```

`MSTest.Sdk` brings the framework; no other test adapter or `.runsettings`
file is needed. `NetFxModuleInitializer` does not apply.

In the host, the test class constructor, the initialize and cleanup methods, and
test bodies (also after an `await`) run on the host API thread. Generic test
methods, `DynamicData` sources, and `Dispose` do not: keep Autodesk API calls out of
them and clean up in `[TestCleanup]`. An `AsyncLocal` set in one of these methods is
not visible in the next one.

Selecting one test also runs its `[DependsOn]` prerequisites (method and
class, transitive). Both the testhost discoverer and the in-host session add
them before `--filter-uid`.

## Paths

MSTest has no generation work directory for assets. Use `[CallerFilePath]` —
see [test-patterns.md](test-patterns.md#paths--default-to-source).

## Smoke

```csharp
[TestClass]
public sealed class HostSmokeTests
{
    [TestMethod]
    public void Runs_inside_host()
    {
        var api = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a =>
                string.Equals(a.GetName().Name, "RevitAPI", StringComparison.OrdinalIgnoreCase));
        Assert.IsNotNull(api);
    }
}
```

`Console.WriteLine`, `Trace`, and `Debug` land on the test's standard output,
including when the test passes.

# RevitDevTool.TestAdapter

Microsoft Testing Platform adapter that runs tests inside a CAD/BIM host.
Requires [RevitDevTool](https://github.com/trgiangv/RevitDevTool) and the .NET 10 runtime or later

Supports **NUnit** (default), **TUnit**, and **MSTest**. Reference the framework
in the test project — the adapter does not pull it. It depends on
`Microsoft.Testing.Platform.MSBuild`; do not add or override it.

Reference the version below or a newer one. An older version stops the
build. A framework update needs no
adapter or RevitDevTool update, unless it changed an API the adapter uses; then the
run stops with one sentence that names the version found and the version below.

| Package | Built against (lowest version) |
|---------|----------|
| `NUnit` | 5.0.0 |
| `TUnit` | 1.95.10 |
| `MSTest` (`MSTest.Sdk` / `MSTest.TestFramework`) | 4.5.3 |

MSTest 5 has no net8 build: use it in net10 and .NET Framework projects, and
MSTest 4 in net8 projects.

Test bodies, setup, and cleanup run on the host API thread. In TUnit and MSTest, an
unfinished `await` gives the host its thread back until the test goes on: the host can
draw a view or run an external event. Close every transaction before an `await`.
NUnit keeps the thread for the whole run. In a net8 project, the
build repairs init setter calls in the test output that would throw
`MissingMethodException`; `<FixInitSetters>false</FixInitSetters>` turns it off.

All three work with every host below. Set `HostName` and `HostVersion` to
the version you run. Include a compile-only host API package (discovery
needs it). Do not copy host API DLLs next to the test output.

HostName: `Revit`, `AutoCad`, `Civil3D`, `Plant3D`, `AcadArch`, `AcadMech`,
`AcadElec`, `AcadMep`, `AcadMap3D`.

Default engine is NUnit. Set `TestingFramework` to `tunit` or `mstest`.
Do not use `.runsettings`.

With several matching hosts open, a run reuses the oldest process. Pass
`--pid <host process id>` (or set `HostPid`) to run in one host process; that
run never launches a host and stops with one sentence when the process is not a
running host of `HostName` and `HostVersion`.

### NUnit (default)

NUnit is one copy per host process. To run another NUnit version, restart the host.

```xml
<PropertyGroup>
  <HostName>Revit</HostName>
  <HostVersion>2025</HostVersion>
  <ForceLaunch>false</ForceLaunch>
  <PerTestTimeout>60</PerTestTimeout>
  <LaunchTimeout>180</LaunchTimeout>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="RevitDevTool.TestAdapter" Version="0.5.0" />
  <PackageReference Include="NUnit" Version="5.0.0" />
  <PackageReference Include="Revit_All_Main_Versions_API_x64" Version="2025.0.*"
    IncludeAssets="build; compile" PrivateAssets="All" />
</ItemGroup>
```

### TUnit

Reference the `TUnit` package, not only `TUnit.Core`.

```xml
<PropertyGroup>
  <HostName>Revit</HostName>
  <HostVersion>2025</HostVersion>
  <ForceLaunch>false</ForceLaunch>
  <PerTestTimeout>60</PerTestTimeout>
  <LaunchTimeout>180</LaunchTimeout>
  <TestingFramework>tunit</TestingFramework>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="RevitDevTool.TestAdapter" Version="0.5.0" />
  <PackageReference Include="TUnit" Version="1.95.10" />
  <PackageReference Include="Revit_All_Main_Versions_API_x64" Version="2025.0.*"
    IncludeAssets="build; compile" PrivateAssets="All" />
</ItemGroup>
```

### MSTest

Use `Sdk="MSTest.Sdk"` (it sets `EnableMSTestRunner`). `Microsoft.NET.Sdk`
with `<EnableMSTestRunner>true</EnableMSTestRunner>` is the other accepted
shape. Without that runner, MSTest turns Microsoft.Testing.Platform off and
the testhost entry point is not generated.

Set the SDK version either on the `Sdk` attribute or in `global.json`
(`msbuild-sdks`).

```xml
<Project Sdk="MSTest.Sdk/4.5.3">
  <PropertyGroup>
    <HostName>Revit</HostName>
    <HostVersion>2025</HostVersion>
    <ForceLaunch>false</ForceLaunch>
    <PerTestTimeout>60</PerTestTimeout>
    <LaunchTimeout>180</LaunchTimeout>
    <TestingFramework>mstest</TestingFramework>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="RevitDevTool.TestAdapter" Version="0.5.0" />
    <PackageReference Include="Revit_All_Main_Versions_API_x64" Version="2025.0.*"
      IncludeAssets="build; compile" PrivateAssets="All" />
  </ItemGroup>
</Project>
```

Selecting one test also runs its `[DependsOn]` prerequisites (method and
class, transitive). `[DependsOn]` only orders tests that are already in the
run; the adapter and the in-host session both add those prerequisites before
the run.

The host must start the run within `PerTestTimeout` seconds; otherwise the run fails
with a sentence that names a dialog open in the host as the likely cause. After the
start, `PerTestTimeout` is the longest wait between two host events. Cancel closes
the runner's pipe, which stops the run in the host; a test already running finishes.
This package needs an add-in with `testing.runtime` 2.

### Targeting net48 (Revit / AutoCAD 2024 and older)

Do not add `<RuntimeIdentifier>` on net8 / net10. The package flattens
testhost output (`AppendRuntimeIdentifierToOutputPath=false`). Restore
cannot read a RID from this package (`NETSDK1047` if the props set one).
On net8 / net10 a project-level RID also nests testhost output under
`win-x64`, which Test Explorer can bind instead of the current build.
On net48, set `win-x64` only when the SDK requires it for an x64 executable.

### Central `Polyfill`

NUnit and MSTest do not need `Polyfill`. net48 TUnit gets
`[ModuleInitializer]` from this package.

If the repo uses central package management with a `GlobalPackageReference`
named `Polyfill` (typical in Revit add-in trees), **remove it on a net48
TUnit project** or TUnit restore can duplicate the package (`NU1504`) and a
second declaration can collide (`CS0436`):

```xml
<GlobalPackageReference Remove="Polyfill" />
```

Leave `NetFxModuleInitializer` unset. The package compiles
`ModuleInitializerAttribute` into net4x TUnit projects and already skips when
`Polyfill` or a compile item named `ModuleInitializerAttribute.cs` is present.

Set it to `false` when that skip cannot see your type (otherwise `CS0436`): the
attribute lives in a differently named file, you use PolySharp / a polyfill
package not named `Polyfill`, or you restore `Polyfill` yourself and set
`EnableTUnitPolyfills=true`.

```xml
<NetFxModuleInitializer>false</NetFxModuleInitializer>
```

NUnit, MSTest, and `net8.0-windows` / `net10.0-windows` ignore
`NetFxModuleInitializer`.

An MSTest project that uses `Sdk="MSTest.Sdk"` without a version on the
attribute pins the SDK in `global.json`:

```json
{
  "sdk": { "version": "10.0.0", "rollForward": "latestMinor" },
  "msbuild-sdks": { "MSTest.Sdk": "4.5.3" }
}
```

```powershell
dotnet run --project path/to/Host.Tests/Host.Tests.csproj -c Debug -- --filter MethodName
```

`--filter` is a test method name or substring. No `global.json` key is needed. A
consumer may still use `dotnet test` by adding `"test": { "runner": "Microsoft.Testing.Platform" }`
to `global.json`. Host test projects run one after another, because a second runner meets
a busy host.

Under `dotnet run` the package passes `--output Detailed` and `--show-stdout All`, so
`Console.WriteLine` from a passing test is on that test's standard output.
`Normal` output expands failures only.

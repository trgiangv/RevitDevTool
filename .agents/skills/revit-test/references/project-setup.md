# Project setup

Consumer `csproj` for
[RevitDevTool.TestAdapter](https://www.nuget.org/packages/RevitDevTool.TestAdapter).
Run commands are in [SKILL.md](../SKILL.md).

## Required csproj

```xml
<PropertyGroup>
  <HostName>Revit</HostName>
  <HostVersion>2025</HostVersion>
  <ForceLaunch>false</ForceLaunch>
  <PerTestTimeout>60</PerTestTimeout>
  <LaunchTimeout>360</LaunchTimeout>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="RevitDevTool.TestAdapter" Version="0.4.0" />
  <PackageReference Include="NUnit" Version="5.0.0" />
  <PackageReference Include="Revit_All_Main_Versions_API_x64" Version="2025.0.*"
    IncludeAssets="build; compile" PrivateAssets="All" />
</ItemGroup>
```

The adapter does not pull NUnit, TUnit, or MSTest. Reference the framework you test with,
in the version the adapter was built against or newer. An older one
stops the build. A newer one that breaks what the runtime uses
stops the run with one sentence
([Framework versions](../../../../docs/product/host-testing.md#framework-versions)).
`Microsoft.Testing.Platform.MSBuild` comes transitively from the adapter, so leave
`Microsoft.Testing.Platform` out of the compile packages and keep the adapter's
MTP.MSBuild version.

### Host properties

| Property | Role |
|----------|------|
| `HostName` | `Revit`, `AutoCad`, `Civil3D`, `Plant3D`, `AcadArch`, `AcadMech`, `AcadElec`, `AcadMep`, `AcadMap3D` |
| `HostVersion` | Year, e.g. `2025` |
| `ForceLaunch` | `false` reuses a matching host (the oldest process) and starts one if none. `true` always starts a new one |
| `HostPid` | Optional. Runs in that running host process only; never launches. Usually passed per run as `--pid` ([SKILL.md](../SKILL.md#run)) |
| `PerTestTimeout` | Per-test budget in seconds. The pipe wait is about this times the tests in the run |
| `LaunchTimeout` | Seconds to wait for a launched host's pipe |
| `TestingFramework` | Default `nunit`. Set `tunit` or `mstest` |
| `NetFxModuleInitializer` | net48 TUnit only. Default on. Set `false` if another polyfill already defines `[ModuleInitializer]` |

### Host API package (compile-only)

Reference a compile-only host API package matching `HostVersion` so discovery can
resolve Autodesk types. The host supplies the real DLLs at run time, so keep them
out of the test output.

| Host | Example package |
|------|-----------------|
| Revit | `Revit_All_Main_Versions_API_x64`, `Nice3point.Revit.Toolkit` |
| AutoCAD / Civil3D | Product-specific NuGet or internal refs with `IncludeAssets="build; compile"` |

### testconfig.json

The build writes the csproj properties into the test assembly as `devtools.*`
assembly metadata; no `testconfig.json` is generated. Author a sibling
`testconfig.json` for `platformOptions`. A `devtools` key in it overrides that one
csproj value; other keys still come from the csproj. `.runsettings` is not read.

### Target frameworks

Leave `<RuntimeIdentifier>` unset on net8 and net10 test projects: nested
`win-x64` output confuses Test Explorer. The package flattens RID output when a
RID is present anyway. On net48 a project may set `win-x64` when the SDK requires
it for x64 (`NETSDK1047`).

## Command

Run tests with `dotnet run --project <proj> [-c <Config>] [-- <MTP options>]`, or the
built exe. No `global.json` key is needed. `dotnet test` works only when `global.json`
has `"test": { "runner": "Microsoft.Testing.Platform" }`. Host test projects run one
after another: a second runner that meets a busy host fails.

Use a .NET 10 SDK. Match `-c` to configurations that set `HostVersion` and
`TargetFramework` for your host year.

## Polyfill on net48 TUnit

If the repo has `<GlobalPackageReference Include="Polyfill" />`, remove it on a
net48 TUnit project (`<GlobalPackageReference Remove="Polyfill" />`); the adapter
package supplies `[ModuleInitializer]`. NUnit and MSTest do not need this.

## Runner

`DevTools.TestRunner.exe` ships inside the package at `tools/runner/`. The build
writes that path into the test assembly as `devtools.runnerPath`, and the adapter
runs only that copy; no environment variable or `testconfig.json` key overrides it.
A missing file fails with one sentence naming the path and asking for a restore.

The runner is framework-dependent: the machine running the tests needs the
.NET 10 runtime or later, else `"RevitDevTool.TestAdapter needs the .NET 10 runtime or later."`.

The host add-in comes from [RevitDevTool releases](https://github.com/trgiangv/RevitDevTool).

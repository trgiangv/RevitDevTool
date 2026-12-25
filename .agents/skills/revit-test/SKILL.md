---
name: revit-test
description: >
  Configure, write, and run NUnit, TUnit, or MSTest tests inside Revit, AutoCAD,
  Civil 3D, or a family document with RevitDevTool.TestAdapter (Microsoft Testing
  Platform). Use in a repo that references that package: project setup
  (HostName, HostVersion, ForceLaunch, --pid), dotnet run filters and [Explicit] tests,
  or MTP exit code 8 and zero tests discovered.
---

# Host tests (RevitDevTool.TestAdapter)

For any repo that references
[RevitDevTool.TestAdapter](https://www.nuget.org/packages/RevitDevTool.TestAdapter).
To use it elsewhere, copy this folder to `.agents/skills/revit-test/` in that repo
or to your agent's user-level skills folder.

Prerequisites: [RevitDevTool](https://github.com/trgiangv/RevitDevTool) installed
on the machine (it provides the host add-in), and the .NET 10 runtime or later
(the package's `DevTools.TestRunner` is framework-dependent).

```text
dotnet run → MTP testhost (discover locally, no host)
           → DevTools.TestRunner → host pipe → NUnit | TUnit | MSTest in host
```

Test bodies run in the host, never in the MTP process.

## Detect

The consumer project has:

- a `PackageReference` to `RevitDevTool.TestAdapter`;

It is the only test adapter in the project; `NUnit3TestAdapter`,
`ricaun.RevitTest.TestAdapter`, and `Microsoft.Testing.Extensions.VSTestBridge`
conflict with it.

## Quick start

NUnit is the default. TUnit: `TestingFramework=tunit` plus the `TUnit` package.
MSTest: `Sdk="MSTest.Sdk"` plus `TestingFramework=mstest`. Use the framework
version in the [adapter README](https://www.nuget.org/packages/RevitDevTool.TestAdapter)
or a newer one; an older one stops the build. If a newer one changed a member the
runtime uses, the run stops with one sentence naming the version found.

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
  <!-- compile-only host API — pick a package that matches HostVersion -->
  <PackageReference Include="Revit_All_Main_Versions_API_x64" Version="2025.0.*"
    IncludeAssets="build; compile" PrivateAssets="All" />
</ItemGroup>
```

All properties, conflicts, and the runner: [project-setup.md](references/project-setup.md).

## Run

Run `dotnet run --project`. The adapter starts or reuses the host; you do not
start `Revit.exe` or `acad.exe`. Host test projects run one after another: a second
runner that meets a busy host fails. A consumer may still use `dotnet test` by adding
`"test": { "runner": "Microsoft.Testing.Platform" }` to `global.json`.

```powershell
dotnet run --project path/to/Host.Tests.csproj -c <Config> -- --filter MethodName
dotnet run --project Host.Tests.csproj -c <Config> -- --list-tests
dotnet run --project Host.Tests.csproj -c <Config> -- --pid 12345 --filter MethodName
```

| Behavior | Detail |
|----------|--------|
| Discovery | `--list-tests` and Test Explorer refresh start no host |
| Run | Starts or reuses a host (`ForceLaunch=false` still launches if none match). With several matching hosts open it reuses the oldest process |
| `--pid <n>` | Runs in that host process only and never launches. Fails with one sentence when `<n>` is not a running host of `HostName` and `HostVersion`, or when `ForceLaunch=true`. `HostPid` in the csproj or `hostPid` in `testconfig.json` does the same |
| Passed stdout | `dotnet run` shows Console, Trace, and `Assert.Pass` on passes (the package passes `--output Detailed`); a direct exe start needs `--output Detailed` |
| `--filter` | Method-name regex (NUnit `<name re="1">`); VSTest `FullyQualifiedName~` matches nothing |
| `[Explicit]` | Selected only when `--filter` matches the method name |

Filters, `--filter-uid`, and exit 8: [mtp-filter.md](references/mtp-filter.md).

## Write tests

Test bodies run on the Autodesk API context in all three frameworks. The code each
framework keeps off it is listed in [tunit.md](references/tunit.md) and
[mstest.md](references/mstest.md). WPF `Dispatcher.Invoke` is not an API
context. Locate fixtures and outputs with `[CallerFilePath]`: test assemblies are
stream-loaded, and NUnit's `TestContext.WorkDirectory` points at a generation
shadow.

| Topic | Reference |
|-------|-----------|
| Shared (paths, smoke, stdout) | [test-patterns.md](references/test-patterns.md) |
| NUnit (default) | [nunit.md](references/nunit.md) |
| TUnit (`TestingFramework=tunit`) | [tunit.md](references/tunit.md) |
| MSTest (`TestingFramework=mstest`) | [mstest.md](references/mstest.md) |

## Troubleshooting

| Symptom | Fix |
|---------|-----|
| `--filter FullyQualifiedName~…` or `Name=` matches nothing | Use `--filter MethodName` |
| No passed stdout from a direct exe start | Add `--output Detailed`, or use `dotnet run` |
| `[Explicit]` never runs | Select it with `--filter MethodName` |
| A filtered `[Explicit]` test shows `skipped` and "Zero tests ran", exit 0 | It ran and ended `Assert.Inconclusive` (MTP counts that as skipped); read its message. A script must check for `succeeded: 1`, not the exit code |
| Run lands in the wrong of several open hosts | Pass `--pid <host process id>` |
| Exit 8, zero tests | Wrong filter syntax |
| `"did not find the TestRunner at '…'"` | Restore the RevitDevTool.TestAdapter package again |
| `"needs the .NET 10 runtime or later"` | Install the .NET 10 runtime or later on the `dotnet run` machine |
| Timeout | Raise `PerTestTimeout` (60 s is for smoke tests) |
| Stale host state (net48) | Restart the host process |

## Links

- NuGet: [RevitDevTool.TestAdapter](https://www.nuget.org/packages/RevitDevTool.TestAdapter)
- Installer and runner: [RevitDevTool](https://github.com/trgiangv/RevitDevTool)

# TUnit Host Testing

RevitDevTool runs TUnit tests through the same TestRunner and neutral
`testing/run` IPC path used by NUnit. TUnit is a framework-specific provider;
it does not launch or activate hosts. Shared MTP contract (launch, reuse,
cancel, adapter): [host-testing.md](host-testing.md).

Last updated: 2026-11-07

## Supported matrix

TUnit uses the same host year → TFM mapping as the host add-in
(`docs/agents/build-matrix.md`). Year values used in live proof are
verification evidence, not an allow-list.

| Host | TFM |
|------|-----|
| Revit | `net48` / `net8.0-windows` / `net10.0-windows` |
| AutoCAD / Civil 3D | `net48` / `net8.0-windows` / `net10.0-windows` |

NUnit remains the default framework. Use `TestingFramework=tunit` to opt in.

The project must reference the `TUnit` package, because a run needs `TUnit.Engine`.
Which versions are accepted, and the sentences for the others:
[Framework versions](host-testing.md#framework-versions).

## Test project

Same `HostName` / `HostVersion` / host API as NUnit. Opt in with
`TestingFramework=tunit` and the TUnit package:

```xml
<PropertyGroup>
  <TestingFramework>tunit</TestingFramework>
  <HostName>Revit</HostName>
  <HostVersion>2025</HostVersion>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="RevitDevTool.TestAdapter" Version="0.5.0" />
  <PackageReference Include="TUnit" Version="1.95.10" />
  <PackageReference Include="Revit_All_Main_Versions_API_x64" Version="2025.0.*"
    IncludeAssets="build; compile" PrivateAssets="All" />
</ItemGroup>
```

Swap `HostName` for any supported host. Keep a compile-only host API
package so testhost discovery can resolve Autodesk types.

Do not set `<RuntimeIdentifier>` — the package will not nest testhost output
under `win-x64`.

`[ModuleInitializer]` is handled by the package. TUnit's generated infrastructure
applies that attribute, which .NET Framework does not declare, and TUnit's own
`Polyfill` injection lives in its MSBuild targets, which restore never reads — so it
either resolves to nothing (`CS0234`) or duplicates the project's own `Polyfill`
(`NU1504`). The adapter defaults `EnableTUnitPolyfills=false` and the
`NetFxModuleInitializer` target compiles `build/netfx/ModuleInitializerAttribute.cs`
into net4x TUnit projects. Leave the property unset. It already skips when a
`PackageReference` / `GlobalPackageReference` named `Polyfill` or a compile item
named `ModuleInitializerAttribute.cs` is in the project.

Set `<NetFxModuleInitializer>false</NetFxModuleInitializer>` only when that skip
does not see your existing declaration:

| Situation | Action |
|----------|--------|
| net48 TUnit, no Polyfill | Nothing. The package injects the attribute. |
| `Polyfill` package already referenced | Nothing. The target skips. |
| Own `ModuleInitializerAttribute.cs` in `Compile` | Nothing. The target skips. |
| Attribute in a differently named file, PolySharp, or a polyfill package not named `Polyfill` | `NetFxModuleInitializer=false` (otherwise `CS0436`) |
| You restore `Polyfill` yourself and set `EnableTUnitPolyfills=true` | Also `NetFxModuleInitializer=false` so both do not define the type |

NUnit and `net8.0-windows` / `net10.0-windows` ignore the property.

## Runtime behavior

Testhost discovery is host-free. `DevTools.TUnit.MTP` compile-links
`TUnitCatalog` / `TUnitExpansion` / `TUnitTestIdentity` from
`DevTools.TUnit.Runtime` and reads TUnit.Core `Sources.TestEntries` /
`ITestEntrySource.GetFilterData`. It does not start a nested MTP
`TestApplication`. Autodesk API compile refs resolve from
`$(TargetName).discovery-refs.txt` via `TestingPlatformBuilderHook` static
initialization — same pattern as NUnit `ExploreTests`; API DLLs are not
copied next to the exe.

Adapter load: `TestingFramework=tunit` writes the `devtools.frameworkId`
assembly metadata into the test assembly. The testhost hook loads **only** `DevTools.TUnit.MTP.dll`.
`maximum-parallel-tests` is **not** a `testconfig.json` / `TestConfig`
key. Wiring: [`docs/architecture/Testing/README.md`](../architecture/Testing/README.md).

### Discovery expansion

`TUnitExpansion` materializes each `ITestEntrySource` row and builds the
cartesian product **class data × method data × property injection ×
repeat**. Nested loops are the Engine product; they are not a workaround.

| Axis | Source | Index in UID |
|------|--------|--------------|
| Class data | `metadata.ClassDataSources` | 1-based `ClassSourceIndex` / `ClassLoopIndex` |
| Method data | `metadata.DataSources` | 1-based `MethodSourceIndex` / `MethodLoopIndex` |
| Repeat | `[Repeat(n)]` | 0-based `RepeatIndex`; Engine runs `n + 1` times |
| Property injection | `PropertyDataSources` or reflection fallback | **not in UID** (Engine `TestIdentifierService` has no property dimension) |

`TUnitCombinationIndices` carries the UID axes. Catalog display reads
`RepeatIndex`, method args, class or method `[Arguments].DisplayName`
(method wins when both set), and property name/value pairs. Members that
look unused in `TUnitCatalog` are marked
`[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]` — do not drop them.
Empty data sources use Engine `NoDataSource` as index 1.

Property injection still expands for **display names**. Multiple property
combinations can share one UID; that matches Engine, not a host bug.
TUnit 1.65 `TestEntryFactory` omits `PropertyDataSources`; expansion
reflects writable properties with `IDataSourceAttribute` until a TUnit
bump fills metadata.

Rows that cannot `Materialize` host-free become one `Deferred` placeholder
(`TUnitTestIdentity.DeferredSuffix` = `_Deferred`). Testhost
(`TestingDiscoveryOptions.Testhost`, `ForExecution=false`) publishes that
placeholder UID. Host-run (`ForExecution=true`) uses the expanded
`TUnitTestIdentity.From` UID when metadata exists. Engine
`TestFilterService` exact-matches that leaf id. Testhost publishes the
same `TestMethodIdentifierProperty` TUnit.Engine does (ECMA-335 parameter
types, return type, method arity) so CodeLens / method click round-trips
those Engine UIDs. The adapter does not parse Engine UID strings.

### In-host Engine

`TUnitRuntimeSession.RunAsync` is one `TUnit.Engine` library call per
`testing/run`. Engine owns `[Before]/[After]`, Retry, DependsOn,
Skip/Explicit, and timeout. Nested `TestApplication` / `AddTUnit()` is not
used.

`TUnitEngineCommandLine` implements MTP `ICommandLineOptions` and answers
`maximum-parallel-tests` with `["1"]` so tests run one at a time. `TUnitEngineConfiguration` answers
`platformOptions:resultDirectory`, `currentWorkingDirectory`, and
`testHostWorkingDirectory`. Those keys are Engine/MTP, not DevTools
config.

The engine itself runs on the thread pool. `ThreadContext.RunAsync` sends test bodies,
their code after an `await`, and every hook to the host API thread. An unfinished
`await` gives that thread back to the host ([host-testing.md](host-testing.md#run)). So do the test class constructor, property
injection, `IAsyncInitializer` and disposal. The adapter compiles
`ThreadExecutorAttribute` into the test assembly, and TUnit gets the
executor from it. A test's own executor attribute wins. Data sources and shared
fixtures stay on the engine thread, so they must not call the host API.

`TUnit.Core`, `TUnit.Engine`, and `Microsoft.Testing.Platform` come from the
test output. Collectible load contexts apply on modern host TFMs. .NET Framework
years use scoped isolation. The bind rule is in
[assembly-isolation.md](assembly-isolation.md).

TUnit.Core `Sources.TestEntries` is a process-wide dictionary keyed by `Type`, and
its module constructor **adds** sources. A rebuild loads a new test assembly
(net48 cannot unload the old one), so Engine would otherwise run every historical
copy of the same UID. Before each discover/run, Runtime parks the other assemblies'
sources and keeps only the current generation live; parked maps are restored,
because reverting an edit reuses the previous generation and does not re-run the
module constructor. Parked maps live on parent-bound Abstractions
(`TestingProcessHold`), not Runtime statics — net48 `LoadFile`s a distinct Runtime
copy per generation shadow folder while TUnit.Core stays identity-bound.

### Testhost MTP sibling

MSBuild adds `DevTools.TUnit.MTP.dll` as a copy-local testhost reference from
`build/runtime`. TUnit.MTP compile-links catalog files from `TUnit.Runtime`.
`DevTools.TUnit.Runtime` ships in the same package, so changing it needs an adapter
pack and a rebuild of the test project. On net48, if the host already loaded a
matching assembly identity, restart the host or use net8+ ALC.

### Test output

TUnit.Engine captures `Console` into MTP `StandardOutputProperty`. It does
not capture `Trace` / `Debug`. `TestingRunTraceScope` buffers those per
case, merges them into `CaseResult.Output` (Test Explorer), and
write-throughs Console to process `Trace` (host pane). Same split as NUnit
([0017](../decisions/0017-nunit-host-test-output-routing.md)). Do not add a
TUnit `TraceListener` or dump `CaseResult.Output` through `ILogger`.

TestRunner locates, reuses, or starts the selected host and sends
`testing/run` with the discovered UIDs. `MarshaledTestRequestHandler`
enters `IHostContextExecutor`. The in-host `tunit` provider loads the
generation isolation context and calls Engine.

Samples:

- `samples/DevTools.TUnit.SampleTests` — Revit coverage (data sources,
  lifecycle, geometry, deferred discovery gaps).
- `samples/DevTools.TUnit.Civil3D.SampleTests` — Civil 3D host smoke.

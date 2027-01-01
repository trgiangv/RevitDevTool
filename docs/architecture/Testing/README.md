# Host Testing Architecture

In-host tests use Microsoft.Testing.Platform. Testhost discovery is local;
execution goes through `DevTools.TestRunner` into the host `testing/*`
handler. NUnit is the default provider. TUnit and MSTest are opt-in
providers on Revit and AutoCAD-family hosts.

Product: [`host-testing.md`](../../product/host-testing.md),
[`tunit-host-testing.md`](../../product/tunit-host-testing.md).
Agent digest: [`host-testing.md`](../../agents/host-testing.md).
MSTest pin: [0038](../../decisions/0038-mstest-host-provider.md).

Last updated: 2026-10-01

---

## Source Map

| Area | Path |
|------|------|
| Neutral contracts, `TestConfig`, `TestRunTraceScope` | `source/DevTools.Testing.Abstractions/` |
| Shared discovery-refs / isolated testhost load | `source/DevTools.Testing.Abstractions/Loading/` |
| `testing/*` JSON + Runner process client | `source/DevTools.Testing.Transport/` |
| In-host `testing/*` handler + generation store + first-party NUnit/TUnit/MSTest providers | `source/DevTools.Testing.Host/` (`MarshaledTestRequestHandler` → `TestingRequestHandler`) |
| Runtime folder resolve + generation file classify | `source/DevTools.Testing.Host/Loading/` |
| NUnit closure / filter / generation policy | `source/DevTools.Testing.Host/NUnit/` |
| Provider registration for the three engines, TUnit and MSTest included | `source/DevTools.Testing.Host/TestingHostingExtensions.cs`, `FrameworkProvider.cs` |
| Published MTP adapter, sibling builder hooks | `source/DevTools.TestAdapter/` |
| Local NUnit `ExploreTests` + `NUnitTestRunMapper` | `source/DevTools.NUnit.MTP/` |
| In-host NUnit engine | `source/DevTools.NUnit.Runtime/` |
| NUnit display-name walk (`ITest.FullName`; last-dot, quote-aware suffix/whitespace, canonicalize) | `source/DevTools.NUnit.Runtime/NUnitNameSyntax.cs` |
| NUnit FullName split / IDE uid / group key | `source/DevTools.NUnit.Runtime/NUnitTestNameParser.cs` |
| Local TUnit catalog (`Sources.TestEntries`) | `source/DevTools.TUnit.MTP/` |
| In-host TUnit.Engine library call | `source/DevTools.TUnit.Runtime/` |
| Local MSTest `--list-tests` discoverer | `source/DevTools.MSTest.MTP/` |
| In-host MSTest `TestApplication` session | `source/DevTools.MSTest.Runtime/` |
| Runner CLI + composition | `source/DevTools.TestRunner/` |
| Runner IDE attach (Visual Studio EnvDTE only) | `source/DevTools.TestRunner/Debugging/` |
| Spawned-host cancel (user cancel before pipe ready) | `HostLaunchWaiter.TerminateIfIncomplete` |

`DevTools.Testing.Abstractions` must not reference `DevTools.NUnit.*`,
`DevTools.TUnit.*`, or `DevTools.MSTest.*`. `DevTools.Testing.Host` contains
the first-party in-host providers. Testhost MTP assemblies stay siblings. See
[0021](../../decisions/0021-testing-kernel-and-provider-owned-framework-runtime.md)
and [0022](../../decisions/0022-nunit-mtp-only-testing-stack.md).

---

## Two release artifacts

Installer `build/Modules/*` does **not** pack or publish the test adapter.

| Artifact | Ships | Command / workflow |
|----------|--------|--------------------|
| NuGet `RevitDevTool.TestAdapter` | Adapter + private `build/runtime` closure + `DevTools.{NUnit,TUnit,MSTest}.MTP.dll` + framework runtimes `DevTools.{NUnit,TUnit,MSTest}.Runtime.dll` with their manifests + `tools/runner/DevTools.TestRunner.exe` | `dotnet run --project build -- pack nettest` · `release.yml` product `nettest` |
| Host installer / bundle | Add-in, `Testing.Host` (NUnit + TUnit + MSTest providers). No runner, no framework, and no framework runtime | `dotnet run --project build -- pack addin` · `build/Modules/*` · `release.yml` product `addin` |

- `<Version>` in `DevTools.TestAdapter.csproj` is the `nettest` product version ([0059](../../decisions/0059-independent-product-releases-and-one-gate-ci.md), [release.md](../../agents/release.md)); `PackTestAdapterModule` passes it as `-p:Version` so every assembly in the package, the TestRunner included, carries it. Local and CI packs use `0.0.0-local.*` / `0.0.0-ci.*`. Compatibility with the product is the testing protocol range, not the package number ([0055](../../decisions/0055-product-version-wire-contracts-and-satellite-compatibility.md)).
- `TestingProtocol` owns the range (`CurrentVersion`, `MinVersion`). `TestRunExecute` and `testing/hello` (both ways) carry `sender { version, protocol }`; the runner checks the adapter, the host checks the runner, the runner checks the host. A mismatch is one sentence that names the update. Bump the range by 0055 §3.
- Only TestAdapter is packable. MTP, Runtime, Host, Abstractions, and Transport are `IsPackable=false`.
- Changing Host needs an installer deploy. Changing the Runner, a framework runtime, testhost discovery, or launch options needs a TestAdapter pack and a restore + rebuild of the test project.

---

## Adapter pack

`source/DevTools.TestAdapter/DevTools.TestAdapter.csproj` is the pack entry.
Consumer copy/layout lives in `build/RevitDevTool.TestAdapter.targets`.

### Nupkg layout

- `lib/{tfm}/DevTools.TestAdapter.dll` — MTP compile surface (Ipc + Transport merged in; net48 also merges STJ BCL).
- `build/runtime/{tfm}/` — `DevTools.NUnit.MTP.dll`, `DevTools.TUnit.MTP.dll`, `DevTools.MSTest.MTP.dll`, `DevTools.Testing.Abstractions.dll` (shared `TestingDiscovery`), and each `DevTools.{NUnit,TUnit,MSTest}.Runtime` as `.dll`, `.json`, `.pdb`. Same files on net48, net8, and net10. The targets copy the selected runtime to the output with `Copy`, not `Reference`, so it stays out of the testhost's compile and `deps.json`.
- `tools/runner/DevTools.TestRunner.exe` — the runner, published once per pack (`PackTools`, outer build) as a framework-dependent single-file `win-x64` exe with `RollForward=Major`. Its target framework major lives in `props/TestingRuntime.props`; Transport generates `TestRunnerRuntime.Major` from it.
- `tools/binding/DevTools.BindingFixer.exe` — published the same way. On net8 the consumer target `FixInitSetters` runs it on the test output, so init setter calls bind when a package such as MTP 3 has no net8 build ([0084](../../decisions/0084-net8-binds-init-setters-with-cecil.md)).
- Testhost 3rd-party BCL comes from `Microsoft.Testing.Platform.MSBuild` 2.5.3 plus net48 binding redirects, not from this nupkg. The adapter csproj references it with `PrivateAssets=none` (NuGet's default `PrivateAssets` would drop build assets from the nuspec) and with **all** assets (`include="All"` in the nuspec) so pack writes a dependency that restores both testhost generation and `Microsoft.Testing.Platform.dll` — an NUnit-only consumer has no other source of the MTP runtime. `RepackBinariesExcludes` keeps those testhost DLLs out of the merged adapter. `DevTools.TestAdapter.Tests` uses `ProjectReference` `PrivateAssets=all` plus a direct Abstractions reference so that graph does not flow into xunit. Other PackageReference / ProjectReference stay `PrivateAssets=all`. Testhost BCL is not packed as files.

### Pack order (`PackTestAdapterModule`)

```text
1. restore TestAdapter (Abstractions, Transport, Ipc)
2. restore NUnit.MTP + TUnit.MTP + MSTest.MTP for all TFMs (never pass TargetFramework)
3. build NUnit.MTP + TUnit.MTP + MSTest.MTP -c Release (net48 + net8 + net10)
4. pack TestAdapter --no-restore
     lib/{tfm}            ILRepacked adapter
     build/runtime/{tfm}  MTP siblings + Abstractions (existing DLLs, per TFM)
     build/*.props|targets consumer build files
     tools/runner         restore + publish DevTools.TestRunner once (BeforePack)
     tools/binding        restore + publish DevTools.BindingFixer once (BeforePack)
```

Not in this graph: `Testing.Host` as a testhost project, `NUnit.Runtime` /
`TUnit.Runtime` / `MSTest.Runtime` as packed nupkg contents.
TUnit runtime sources are Compile-linked into `TUnit.MTP`. `MtpNodeResults` (MTP node to result core) and `ThreadContext`, both owned by `MSTest.Runtime`, are linked into `TUnit.Runtime`. MSTest discovery
stays in `MSTest.MTP` and does not compile-link the in-host session.

### Consumer build order (`build/RevitDevTool.TestAdapter.targets`)

```text
0. TestingFramework -> sibling name / hook type   (must stay in targets)
1. build/runtime/{tfm}: net48, else .NET 10+, else .NET 8+
   Reference Private=true ExternallyResolved=true   selected MTP + Abstractions
2. CheckTestProject      BeforeTargets=ResolveAssemblyReferences
                         runtime folder, TestingFramework, MSTest runner, HostName, HostVersion
3. AssemblyMetadata      devtools.<key> items -> [assembly: AssemblyMetadata] in the testhost
4. WriteDiscoveryRefs    AfterTargets=Build       $(TargetName).discovery-refs.txt
5. CheckFrameworkPackage framework >= manifest version; TUnit needs the TUnit package
6. CopyFrameworkRuntime  selected framework runtime + manifest + pdb to the output
```

net48 binding redirects come from the SDK defaults (`AutoGenerateBindingRedirects`,
`GenerateBindingRedirectsOutputType` for the Exe the props force); the package adds no
target for them.

### Package independence

The two packed files must stay free of consumer build settings: no
`$(Configuration)` sniffing, no repo-relative paths, no
`<RuntimeIdentifier>`, no `ProjectReference`. The package does set
`AppendRuntimeIdentifierToOutputPath=false` so a leftover consumer RID
does not nest testhost output under `win-x64`.
`Packed_build_ignores_consumer_configuration`
(TestAdapter.Tests) enforces that, and `AssertPackageClosure` asserts the nupkg
ships `build/RevitDevTool.TestAdapter.props|targets`, the net4x source shim
`build/netfx/ModuleInitializerAttribute.cs`, and `build/hooks/*MtpBuilderHook.cs`.

In-repo samples are NuGet consumers, not a second MSBuild path. They
`PackageReference` `RevitDevTool.TestAdapter`. Repo `NuGet.config` maps that id
to `output/nettest`. `dotnet run --project build -- pack nettest` writes a new
`0.0.0-local.<stamp>` nupkg there each time; `samples/Directory.Packages.props`
floats on `0.0.0-local.*` with `RestoreForce=true`, so the next restore takes it. There is no
`Local.targets` / sibling-`bin` HintPath
loop: discovery and run must go through the packed `build/runtime` layout.

One setting used to stay with the consumer. It is no longer required on
net8 / net10. This repo's samples set `RuntimeIdentifier=win-x64` only when
`TargetFramework` is net4x (`PlatformTarget=x64` otherwise makes the SDK set
that RID at build, and restore must see it). The package cannot set
`<RuntimeIdentifier>` (`NETSDK1047`). It does set
`AppendRuntimeIdentifierToOutputPath=false`.

TUnit on `net48` needs `[ModuleInitializer]`, which .NET Framework does not
declare. TUnit injects `Polyfill` from its own targets, and restore never reads
package targets, so that reference resolves to nothing (`CS0234`) or duplicates a
`Polyfill` the project already has (`NU1504`). The package therefore defaults
`EnableTUnitPolyfills=false` in `build/*.props` and the
`NetFxModuleInitializer` target compiles
`build/netfx/ModuleInitializerAttribute.cs` into net4x TUnit projects. It backs
off when a `PackageReference`/`GlobalPackageReference` named `Polyfill` or another
`ModuleInitializerAttribute.cs` is already in the compilation; set
`NetFxModuleInitializer=false` to opt out entirely. Consumer cases:
[tunit-host-testing.md](../../product/tunit-host-testing.md).

In-repo samples `PackageReference` the local nupkg. NUnit/TUnit samples do not
add `Microsoft.Testing.Platform` themselves; they get testhost generation from
`RevitDevTool.TestAdapter` → `Microsoft.Testing.Platform.MSBuild`. Pack then
restore: `dotnet run --project build -- pack nettest` then `dotnet restore` / `dotnet run`
on `samples/DevTools.*.SampleTests`. `scripts/test-adapter-matrix.ps1` packs
first, then restore+build+`--list-tests` on net48 / net8 / net10.
`PackageConsumerTests` still packs into an isolated feed. Both paths cover
central package management, a repo-wide `EnableDynamicLoading=true` (the package
forces `false` for the testhost), `AppendTargetFrameworkToOutputPath=false` under
`Debug|Release.Autodesk.YYYY`, and `-windows10.0.19041.0` platform variants.

### Constraints

- Do not add `TestAdapter` → `NUnit.MTP` `ProjectReference`. MTP is a testhost
  sibling so net48 ILRepack cannot merge it and testhost binds the consumer
  NUnit copy. In-repo test projects may reference MTP with
  `ReferenceOutputAssembly=false` for build order only.
- Do not `ProjectReference` TestAdapter from MTP. Testhost must share
  `TestingDiscovery` from Abstractions; a merged adapter copy is CS0234 /
  CS0433 on net48.
- Restore TestAdapter alone does not write `NUnit.MTP/obj/project.assets.json`
  (`NETSDK1004`).
- Repo `NuGet.config` maps `RevitDevTool.TestAdapter` to `output/nettest` and `*`
  to nuget.org so CPM restore is not NU1507 on machines that also have a
  second feed, and samples cannot silently pick nuget.org for this id.
- Pack runs per TestAdapter TFM in parallel. An inner MTP Restore inherits
  `TargetFramework` and rewrites `project.assets.json` for one TFM
  (`NETSDK1005`, typically missing `net48`). Inner Restore must
  `RemoveProperties=TargetFramework`. `PackTestAdapterModule` builds all MTP
  TFMs before `dotnet pack`.
- Keep `AppendTargetFrameworkToOutputPath=true` on packable multi-TFM testing
  projects.
- The selected sibling is a normal `<Reference Private="true" ExternallyResolved="true">` from
  nupkg `build/runtime`. That puts
  it in the testhost copy-local graph and `deps.json`. Do not byte-load or
  `AssemblyResolve` the sibling. Isolated discovery of compile-only Autodesk
  refs stays in `DiscoveryAssemblyLoad`. `discovery-refs.txt` must not list
  framework targeting packs — including NuGet-cached `*.app.ref` /
  `*.sdk.net.ref` (not only `dotnet\packs`). Loading those metadata-only
  assemblies into the discovery ALC makes NUnit report zero fixtures.

---

## Runtime split

```mermaid
flowchart LR
  Testhost["MTP testhost\nTestAdapter + NUnit.MTP, TUnit.MTP, or MSTest.MTP"]
  Runner["DevTools.TestRunner.exe\npackage tools/runner"]
  Host["Host add-in\nTesting.Host + framework runtime from the user's output"]

  Testhost -->|"run JSON stdin"| Runner
  Runner -->|"named pipe testing/*"| Host
```

The adapter launches `DevTools.TestRunner run` and writes one
`TestRunExecute` JSON document to stdin (`sender` + host
options + `TestRunRequest`). Nested `RunId` is the same id the host
receives on `testing/run`. TestRunner is an adapter/IDE process, not a
human CLI.

Runner lookup: the `devtools.runnerPath` assembly metadata only, which the package
targets always write as the exe under the restored package's `tools/runner`. No
environment variable, `testconfig.json` key, or install-folder lookup overrides it. A path
that does not exist fails with one sentence naming it and asking for a package restore. When the machine lacks the
runner's .NET major, the apphost exits with `0x80008096` (framework missing) or
`0x80008083` (no .NET found) before runner code runs; `ProcessTestRunnerClient`
turns both into "RevitDevTool.TestAdapter needs the .NET <major> runtime or later."

`TestSelection` is a closed union: `All`, `TestIds`, `FrameworkFilter`,
`Names`. Empty `TestIds` means run nothing, not run the assembly.
The testhost run mapper resolves the selection before `testing/run`, so the
in-host runtime only sees what it can run. NUnit's `NUnitTestRunMapper` turns
`Names` and `TestIds` into `FrameworkFilter` (`filter-xml`; empty means the
run-nothing filter) and the NUnit runtime rejects any other selection with an
`ArgumentException`. TUnit and MSTest register no mapper: `TestingDiscovery.Register`
falls back to the default one, because their MTP uid is also the in-host id, so the
selection is just the ids the discoverer returned (`Names` are already resolved by
`Discover`). Their runtimes reject `FrameworkFilter` and `Names` with
`testing/invalid_request` (does not throw, so the session is kept). MSTest
runs `TestIds` as `--filter-uid` (the MTP node uid from `--list-tests`).
`[DependsOn]` only orders tests already in the run; both the testhost and
`MSTestRuntimeSession` add those prerequisites before `--filter-uid`
([Framework internals](#framework-internals-reflection)). TUnit's engine pulls
its own. All three runtimes share `CancellableRuntimeSession`
(`Testing.Abstractions/Runtime`), which runs one request at a time and stops
on the request token only. NUnit registers `StopRun()` on the token; the host
always runs NUnit on the calling thread (the main-thread dispatcher), so the
stop is armed before the run starts. MSTest passes the token on
`TestApplicationOptions` into `CreateBuilderAsync`; TUnit passes it to its
engine. A test body already on the host thread is not interrupted.

TUnit and MSTest schedule their work on the thread pool. `ThreadContext`
(owned by `MSTest.Runtime`, linked into `TUnit.Runtime`) turns the calling host thread into a
work queue. MSTest sends code there through the method and
constructor invokers of `ReflectionMetadataHook`; TUnit through `TUnitHostExecutor`,
which the attribute in `TUnitMtpBuilderHook.cs` installs from `TestingProcessHold`.
Both seams are public framework API.

Host turns ([0094](../../decisions/0094-an-await-gives-the-host-thread-back.md)):
`ITestingRuntimeSession.RunAsync` starts on the host thread and returns when the run ends or
when a test waits in an `await`. `ThreadContext` ends the turn after each step that leaves a
test waiting, and asks `IHostTurns.NextAsync` for a later turn when test code is ready. The
host adapter (`RevitHostContextExecutor`, `AcadHostContextExecutor`) never runs that turn
inside the current one: in Revit it is a new external event (`RevitContextExecutor.RaiseNextAsync`).
`IHostTurns.Refusal` is not null while a transaction is open; the thread is then kept and the
test fails. No timer takes part. A session disposed between two turns abandons its run.

Testing start: with `REVITDEVTOOL_TESTING_ONLY=1` in the environment of the Revit process the
add-in starts `TestingHost` (test pipe and test providers) in place of `Host`. There is no
ribbon, page, theme, script engine, or MCP pipe, and `DevTools.UI` is not loaded or shared, so
the test output brings the only copy. The runner passes its own environment on to a host that
it starts.

Timeout: the host must start the run within `PerTestTimeout`. The host sends a
`started` event once the run begins on its main thread; if it never comes, the
runner fails with one sentence that names a dialog open in the host as the
likely cause. After the start, `PerTestTimeout` is the longest gap between
host events, not a budget scaled by test count. Runner stdout is NDJSON
(`TestRunnerStreamMessage` event lines in pipe order, then the
`TestRunResponse`); the adapter waits at most launch + per-test + slack
between two stdout lines.

Cancel has one path. The adapter maps `context.CancellationToken` to the run's
cancel event (`Local\DevTools.TestRunner.Cancel.{runId:N}`), then kills the
runner if it is still running. The runner closes the pipe; the host's pipe
disconnect cancels the request token that reaches the runtime session. There
is no `testing/cancel` method. `ProcessTestRunnerClient` publishes
`_activeProcess` only after `Start()`, and `Cancel` must not throw if the
process was never started or is already disposed.
Results that arrived are published; the adapter then throws
`OperationCanceledException` with the platform's token and adds no error node, so
MTP reports the session as aborted. When the TUnit or MSTest engine returns after
a cancel, a test still in progress maps to cancelled; when TUnit's engine throws
the cancel instead, the host run has no response.

Busy: the request handler reserves the host before `testing/run` is queued on
the host thread. A second `testing/run` meanwhile gets `testing/busy` ("Host
testing session is busy.") at once. The reservation ends when the run
completes, fails, or is cancelled by a disconnect. After `testing/hello`,
TestRunner fails the execute if host/year/framework mismatch or `IsBusy`.
A provider `ArgumentException` (including a rejected NUnit `FrameworkFilter`
format) is `testing/invalid_request` and keeps the session. Any other exception
from a runtime session (not `TestingRuntimeIncompatibleException`, not a cancel
after disconnect) makes `TestingRuntimeSessionManager` retire that session, so the
next run builds a new one; the handler reports `testing/provider_failed`. An unconstrained run failure (All /
FrameworkFilter / Names, so `ResultsForUnreported` is empty) publishes a
`devtools.testadapter.run` error node instead of a silent empty explorer.

Streamed `testing/progress` events reach the adapter. Folded host results
remain authoritative for Test Explorer; live Case updates publish only when
the `TestId` is in the testhost-discovered set. A test the caller named by id
that gets no host result is an error. An unfiltered run publishes no node for
a test the engine leaves out (TUnit `[Explicit]`): it was not run.

Testhost never loads Autodesk APIs. Host execution stays in the add-in.

`testing/run` is marshaled onto the host idle thread. `ExecuteAsync` must not
take the pipe-disconnect token (same as pytest `tests/run`); the token goes
only into the run itself (`MarshaledTestRequestHandler.QueueOnHost`). Cancelling that
dispatcher Task while a test is frozen at a breakpoint leaves idle work
running and parks later `testing/run` because `ExternalEvent` is still
pending. Disconnect still cancels the request CTS, but the pipe server does
not dispose it until in-flight `OnMessageReceived` finishes. A response over
`BridgePipeConnection.MaxFrameBytes` (16 MB) is replaced by an error response for
the same request id ("The response is larger than the pipe limit of 16 MB."), so
the runner fails at once instead of waiting out its budget.

### Adapter bootstrap

MSBuild selects exactly one packed sibling and adds it as a compile/copy-local
reference. A small hook source file is compiled into the testhost so the sibling
DLL does not reference Microsoft.Testing.Platform. The generated entry point
then calls both builder hooks:

```text
DevTools.TestAdapter.TestingPlatformBuilderHook.AddExtensions   // TestFramework
DevTools.NUnit.MTP.NUnitMtpBuilderHook.AddExtensions               // compiled into testhost
        └── TestingDiscovery.Register(NUnitTestDiscoverer, NUnitTestRunMapper)
DevTools.MSTest.MTP.MSTestMtpBuilderHook.AddExtensions             // when TestingFramework=mstest
```

| Property / item | Role |
|-----------------|------|
| `TestingFramework` | Written as assembly metadata `devtools.frameworkId`. Props default `nunit`. Parsed to `TestFrameworkId` via `Enum.Parse` (ignoreCase). Map in **targets** (`nunit` → `DevTools.NUnit.MTP` / `NUnitMtpBuilderHook`; `tunit` → `DevTools.TUnit.MTP` / `TUnitMtpBuilderHook`; `mstest` → `DevTools.MSTest.MTP` / `MSTestMtpBuilderHook`). |
| `<Reference Private="true" ExternallyResolved="true">` | Selected sibling + `DevTools.Testing.Abstractions`. Copy-local without net48 RAR walking sibling AssemblyRefs. Not a NuGet `PackageReference`, so NUnit/TUnit do not enter the consumer graph. |
| `TestingPlatformBuilderHook` (`b7e4c1a9-…`) | Compile-time call into the selected sibling. GUID is a stable MSBuild identity. |
| Adapter hook (`51ad4b4c-…`) | Registers `TestFramework`. Stays framework-neutral. |

The `TestingFramework` → sibling map must stay in the **targets**. NuGet
imports `build/*.props` from `Microsoft.Common.props`, before the consumer
`PropertyGroup`, so mapping in the props pinned every packaged consumer to
NUnit even with `<TestingFramework>tunit</TestingFramework>`.

There is no C# `switch` on `nunit` / `tunit` / `mstest` in Abstractions. The closed
set is `TestFrameworkId` (`NUnit`, `TUnit`, `MSTest`). User config (`testconfig.json`
`frameworkId`, MSBuild `TestingFramework`, CLI `--framework`) is parsed once
with `Enum.Parse` (ignoreCase). Unknown `TestingFramework` is a build
`<Error>`. Empty `frameworkId` on run publishes
a `devtools.testadapter.run` error node (no `nunit` default).

Host options reach `TestRunSettingsLoader` per key in this order: environment
variable, MTP `IConfiguration` `devtools:<key>` (a user-authored `testconfig.json`),
then the entry assembly's `AssemblyMetadataAttribute` `devtools.<key>`. A user
`devtools` key wins over the csproj value; there is no merge step and no build
error for a partial section. `mtpAssembly` / `mtpEntry` are not part of the
contract. See [0024](../../decisions/0024-testing-core-open-closed-providers.md).

The sibling builder hook registers testhost discovery and run-mapping.
NUnit uses two types (`NUnitTestDiscoverer`, `NUnitTestRunMapper`).
TUnit and MSTest each use one type for both interfaces. MSTest discovery
is `TestApplication` with `--list-tests` and must not run test bodies.
Missing registration fails; the adapter does not fall back to pass-through
mapping. `TestingDiscovery.Clear()` is internal (test assemblies only).
The static type is `TestingDiscovery`, not `TestDiscovery`: TUnit’s
`HookType.TestDiscovery` is in scope when the TUnit hook compiles into the
consumer testhost.
There is no framework catalog type and no “try TUnit then NUnit”
probe.

`tests/DevTools.TestAdapter.Tests` forces `ILRepackable=false` on the adapter
`ProjectReference`. Packed adapter merges Transport into `TestAdapter.dll`;
the test project also references Transport directly. Dual-loading
`ITestRunnerTransport` is CS0433. In-repo tests therefore compile the adapter
unmerged. Do not add a TestAdapter → MTP sibling `ProjectReference` on the
adapter csproj; the test project may reference `DevTools.NUnit.MTP` for
reflection-only architecture asserts.

The adapter publishes MTP `TestNode` / `TestMethodIdentifierProperty` from
`TestDiscoveredTest` fields (`MethodArity`, `ParameterTypeFullNames`,
`ReturnTypeFullName`). NUnit identity (display names, source-bindable `TypeName`,
collapsed host filter XML, result fold) lives on `ITestDiscoverer` /
`ITestRunMapper` in `DevTools.NUnit.MTP`. TUnit identity expansion lives
in `DevTools.TUnit.Runtime` (`TUnitCatalog` / `TUnitExpansion` /
`TUnitTestIdentity` / `TUnitMetadataNames`); testhost compile-links those files into `TUnit.MTP`.
The adapter must not parse NUnit `FullName`, TUnit Engine UIDs, or MSTest
result types. MSTest test ids are the MTP `TestNode` uid.

NUnit ExploreTests is host-free and must not read `testconfig.json` **host**
options (`hostName`, `forceLaunch`, …). `frameworkId` parses to
`TestFrameworkId` and discriminates `testing/run`.

### Host generation

`OutputGeneration` is the generation policy of every framework, one instance per
`TestFrameworkId`. It runs `RuntimeCompatChecker.Check` on the user's output, then
plans a copy of that output, so a stop publishes nothing. `ScanOutputDirectory`
reads each assembly's metadata once and hands the managed identities to the plan
([0082 §3](../../decisions/0082-test-engine-core-contract-and-dotnet-run.md)).

`TestingGenerationStore.Build` keeps a stamp (relative path, length, last write
time per file) with the last manifest of each test assembly. An equal stamp with
the shadow folder still present returns that manifest without reading file
content. Otherwise `TestingGenerationPublisher.CopyAndHash` copies each file once
into a staging folder while the same bytes feed the generation id; the sources'
length and write time are checked again, and a change retries the build (three
attempts, then the build sentence). The id names an existing shadow folder, or the
staging folder is published there. Publish prefers `Directory.Move`; on net48 that
rename often fails with `Access to the path is denied` while the tree is still
scanned, so it retries, then copies. A file rewritten with the same length and
write time is not seen as changed.

Generations live in `%TEMP%\DevTools.<Framework>\<pid>-<process start ticks>\<id>`.
The store removes its own folder when it is disposed (with its `FrameworkProvider`)
and, at start, the folders of processes that no longer run (pid gone or start time
different). It never removes a live process's folder. Files a process still holds
(net48 loaded generations) stay until a later start.

Revit gives each process its own `%TEMP%\<guid>` and leaves it behind when the process is killed. When the
store starts inside such a session folder, `ProcessFolders` also removes each sibling session folder whose
`DevTools.*\<pid>-<start ticks>` owners have all ended, host files included. A session folder without an owner
folder is kept. Links inside are removed, not followed. The last killed session stays until the next host starts.

Generation documents live under `Loading/Generation`. Records are
`TestingGenerationPlan` and `TestingGenerationManifest`.
`ITestingGenerationPolicy` is its own contract.
Build failures are `TestingGenerationBuildException`.
`TestingGenerationFiles` is the path and membership surface
(`IsManagedIdentity`, `ScanOutputDirectory`,
`RequireManagedAssembly`, `GetRelativePath`, `IsVolatileGenerationOutput`).
`RequireManagedAssembly` checks that the file exists and is a managed assembly.
`IsManagedIdentity` is that check minus satellite resource assemblies. The plan
still copies every other file into the shadow directory.
`TestingGenerationPlan.ToManifest` resolves that plan into a published
`TestingGenerationManifest`.
Each framework registers one `FrameworkProvider` on `ITestFrameworkProvider`
with an `OutputSessionFactory`. Each provider owns its
`TestingGenerationStore`. Do not register those kernel types as unkeyed
singletons from a provider extension.

### Framework runtimes

Decision: [0060](../../decisions/0060-framework-runtime-shims-ship-with-nettest.md),
amended by [0082](../../decisions/0082-test-engine-core-contract-and-dotnet-run.md)
(a newer framework is accepted, an older one stops the build). User rules and sentences: [host-testing.md](../../product/host-testing.md#framework-versions).

`DevTools.{NUnit,TUnit,MSTest}.Runtime.dll` ship in the adapter nupkg and reach
the host through the user's output and the generation copy. The add-in keeps only
the kernel and `DevTools.Testing.Abstractions`. `AssertHostLayout` in
`props/ILRepack.targets` fails the host build when a framework or NUnit runtime lands beside the add-in.

The manifest `DevTools.<Framework>.Runtime.json` sits beside each runtime and is
read by `RuntimeManifest` in `DevTools.Testing.Transport`, because the runner
reads it too. `props/TestingRuntime.targets` writes it at build:

- `framework`, `assembly`: display name and framework assembly.
- `entry`: the session type to activate.
- `contract`: the `testing.runtime` range, from `props/TestingRuntime.props`, which
  also generates `TestingRuntimeContract`.
- `version`: the package version the runtime was built against, from the
  `NuGetPackageVersion` of the framework reference (assembly version when that is
  empty). It is the "built against" text of the bind failure sentence and
  the lowest framework version the build accepts: the siblings and runtimes carry
  that assembly version in their references, and .NET does not bind to a lower one. The host reads the product
  version of the user's framework assembly (assembly version when empty) for that sentence.

Check order, each stop in one sentence:

1. Build: `CheckFrameworkPackage` in the adapter targets checks for a framework older than the manifest `version` and a missing `TUnit` package.
2. `testing/hello`: the runner compares the host's range with the manifest. A host
   without the field reads as too old.
3. Generation: `RuntimeCompatChecker.Check` runs manifest present, ranges overlap,
   framework assembly present.
4. Activation and run: `OutputSessionFactory` activates `manifest.Entry` on the
   user's closure with `bindsAnyVersion` and repeats the check. `RuntimeBindFailure`
   turns a `MissingMemberException`, `TypeLoadException`, `FileNotFoundException`,
   or `FileLoadException` that names a framework or platform assembly into the bind
   sentence, and logs the original exception to the host log. The TUnit engine
   publishes such a failure as a test node; `TUnitEngineBindFailure` reads the node's
   `ErrorTestNodeStateProperty`, unwraps `TUnitFailedException.WrappedException`, and
   the engine host rethrows the original exception with its stack.

A stop is `TestingRuntimeIncompatibleException`, returned as `ProtocolIncompatible`,
not `ProviderFailed`, and it does not retire the session. Rejected bind candidates
log `managed-candidate-rejected` at Warning.

NUnit static state is per process, so `OutputSessionFactory` takes a function that
returns the shared framework. `NUnitFrameworkHostShare` loads one copy per process
and stops on another file version; the plan uses `Share`. TUnit and MSTest stay
isolated per generation.

A runtime needs nothing outside the user's closure. On .NET the dependencies are in
the box. On net48, the NUnit runtime ILRepacks and internalizes
`System.Reflection.Metadata` and its dependencies, and keeps `nunit.framework` and
`nunit.framework.legacy` out of the merge. TUnit, whose types cross to the
framework, compiles against the lowest working `Microsoft.Bcl.AsyncInterfaces`.

`DevTools.Testing.Abstractions` is the add-in/adapter ABI: add-only, checked on every build against `PublicAPI.Shipped.txt` (last stable `addin` surface) and `PublicAPI.Unshipped.txt` ([0060 §8](../../decisions/0060-framework-runtime-shims-ship-with-nettest.md)).

### AutoCAD-family launch

Family hosts share `acad.exe`. The vertical is selected by argv
(`AcadArgumentBuilder` `/product` + Civil `/ld` `/p`), not a different
executable. Discovery reads `HKLM\SOFTWARE\Autodesk\AutoCAD\*\InstalledProducts`:
default value is the install dir, subkeys are product codes (`C3D`, `PLNT3D`,
`ACAD`, …). Year comes from the folder name (`AutoCAD 2026`), floored at
`HostVersions.AutodeskMinimal`. `HostName` must be that vertical so the runner waits for
`DevTools_{Plant3D|Civil3D}_*`.

NUnit/TUnit Host consume the solution `Polyfill` global package
on every TFM (`PolyUseEmbeddedAttribute` in `Directory.Build.props` so net48
does not CS0121 against `DevTools.Testing.Host`). TUnit's own polyfills stay off
(`EnableTUnitPolyfills=false`).

### Test output

`TestRunTraceScope` buffers `Trace` / `Debug` per case. The bucket key is the
test that is executing at the moment of the write (NUnit `ITest.FullName`,
TUnit `TestDetails.TestId` = the node `Uid`, MSTest display name). The terminal
node reads that bucket. One shared buffer drained when the node arrives mixes
fast data rows. Output no case claims (fixture setup, engine threads) is not
attached to any result; the pane already has it from the live `Trace`. NUnit,
TUnit, and MSTest merge that buffer with Console into `CaseResult.Output`
(IDE) and write Console through to process `Trace` (pane). See
[0017](../../decisions/0017-nunit-host-test-output-routing.md).
NUnit and TUnit read Console from the engine. MSTest sets
`mstest:output:captureTrace` to false in the run's testconfig, so the runtime
buffers `Console.Out` and `Console.Error` and restores the original writers
afterward. Each write is stored under `TestContext.Current.TestDisplayName`
while the body runs. The terminal node reads that bucket. A single buffer
drained when the node message arrives mixes data rows, because the next row
can write before the previous message is consumed. `mstest:parallelism:enabled`
is false.

### Framework internals (reflection)

Every reach into a non-public framework member goes through
`InternalMembers` (`DevTools.Testing.Abstractions/Runtime`): lookups are cached
per process, and a miss throws one `MissingMemberException` naming the member and
the assembly version. The seams that use it:

| Seam | Reaches | When |
|------|---------|------|
| `TUnitEngineBindings` | TUnit.Engine framework/extension ctors, MTP `ServiceProvider.AddService`, session-context ctors | resolved once per generation; a run only invokes cached ctors |
| `MtpDiscoveryInternals` (MSTest.MTP) | `TestApplication._host`, the `--list-tests` node buffer, MTP's stdout writer | per discovery, cached lookups |
| `NUnitAssemblyBuilder` | `TestContext.DefaultWorkDirectory` | per session load |

Reflection over the user's test assembly (`MSTestExpansion`,
`TUnitExpansion`, `NUnitLocationProvider`) is not framework-internal and
stays where it is. A bump of NUnit, TUnit, MSTest or MTP is proven by
`TUnitEngineHostTests` (bindings resolve) and the MSTest harness checks.

MSTest `[DependsOn]` does not add a prerequisite to a filtered run. Both the
testhost (`MSTestTestDiscoverer`) and the in-host session
(`MSTestRuntimeSession`, before `--filter-uid`) close the selected ids over
those edges, so running one test also runs the tests it depends on. The
session lists through the same `MSTestCatalog` the discoverer uses, which is
why a testhost that sends only the clicked uid still executes the chain.
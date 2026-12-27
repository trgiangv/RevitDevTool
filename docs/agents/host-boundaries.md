# Host Boundaries

The platform is host-agnostic by design. Every feature should be sharable across hosts by default. Only features that inherently require a specific host API (e.g. Revit DirectContext3D geometry) belong in host projects. Revit and AutoCAD are current hosts; future hosts can be added through adapters.

## Shared Layer

Keep these host-neutral — this is the default for all new functionality:

- `source/DevTools.Hosting/` — `HostApp`, `IHostAppInfo`, generic launch engine (`AddHostLaunchCore`, `HostLaunchWaiter`). No Revit/Acad product strings, dialog catalogs, or assembly-load policy. Stays `net48;net8.0-windows;net10.0-windows` because add-ins and `Testing.Host` load identity types in-process.
- `source/DevTools.FileMetadata.Core/` — `IFileReader` / `FileInfoResult` (MCP `read_file_info`). Takes `HostApp` as a result field only. `net10.0-windows` only (Daemon / Catalog / Runner).
- `source/DevTools.Execution/` — execution engine, script providers, MCP in-host runtime
- `source/DevTools.Execution.Abstractions/` — host-neutral contracts (`IHostContextExecutor`, `ICommandDiscovery`, `ICommandRunner`, enums)
- `source/DevTools.Ipc/` — IPC transport (BridgeMessage, pipe connection, wire protocol)
- `source/DevTools.Mcp.Catalog/` — host MCP catalog, pipe server, and SDK `McpServer` transport. No reference to `DevTools.Execution`.
- `source/DevTools.Mcp.Engine/` — MCP engine: four fixed tools, `HostSessions`, `CatalogId`, `code_mode`. No tray, tunnel, auth, or control pipe.
- `source/DevTools.Logging/`
- `source/DevTools.Presentation/`
- `source/DevTools.Settings/`
- `source/DevTools.Telemetry/`
- `source/DevTools.UI/`
- `source/DevTools.Utilities/` — helpers only. Leaf: no Hosting, no Execution.Abstractions, and no assembly-loading ownership.
- `source/DevTools.Testing.*` / `DevTools.NUnit.*` / `DevTools.TUnit.*` / `DevTools.TestAdapter` / `DevTools.TestRunner*` — host-API-free testing stack. Testhost (adapter + MTP) vs in-host (`Testing.Host` includes first-party NUnit/TUnit/MSTest providers; framework runtimes ship in the adapter and load from the user's output) vs Runner exe are separate release artifacts; see [`docs/architecture/Testing/README.md`](../architecture/Testing/README.md). `Testing.Abstractions` must not reference `NUnit.*` / `TUnit.*`.

## Host Layer

Host API references belong in host projects:

- Revit host: `source/RevitDevTool/`
- Revit-only core: `source/RevitDevTool.Core/` (RevitContext, RevitTransactionService, dockable pane loader, image exporter — not shared with other hosts — not select/search)
- Revit select / search API, Element Finder, and CommandBrowser WPF: `source/RevitDevTool.Tools/` (Revit-only, host-referenced; `UseWpf` — Revit already hosts WPF)
- AutoCAD host: `source/AcadDevTool/`
- AutoCAD-only core: `source/AcadDevTool.Core/` (`AcadContextExecutor`, command line history, undo history, open drawings, `Plant3D/` for Plant 3D projects, and `Civil3D/` for data shortcut projects). `AcadDevTool` and `DevTools.Mcp.Acad` share it. A vertical is a compile-only package reference: Civil 3D and Plant 3D from 2024. The add-in also loads in plain AutoCAD, so check the host before calling a vertical class, and keep vertical types out of public signatures and fields.
- Launch specs (path / argv / dialog catalog): `source/DevTools.Hosting.Revit/`, `source/DevTools.Hosting.Acad/`. `net10.0-windows` only. Daemon and TestRunner call `AddRevitLaunch` / `AddAutocadFamilyLaunch`. Add-ins do not.
- Offline file parse: `source/DevTools.FileMetadata.Revit/` (OpenMcdf) and `FileMetadata.Acad` (ACadSharp). `net10.0-windows` only. Parsers stay HostApp-free. Daemon wires `RevitFileMetadataReader.TryReadRevitVersion` into `AddRevitLaunch`; Runner passes `null`. Do not ProjectReference FileMetadata from `Hosting.Revit`.
- Add-in composition: `source/RevitDevTool/Composition/`, `source/AcadDevTool/Composition/` (`RevitServiceRegistration` / `AcadServiceRegistration`). Not `DevTools.Hosting`.
- In-process host APIs are concrete parent bindings supplied by each command isolation plan. Host adapters subclass `HostAssemblies` and only override `LoadedByType` / `LoadedByName` (`typeof` anchors plus already-loaded simple names via `AssemblyHelper.FindMany`). Composition registers `HostAssemblies`; the command runner and compiled-script bridge consume it. Do not add ambient name lists to the kernel, and do not `LoadFrom` Autodesk APIs from a command folder.
- In-host MCP tools (host-bound): `source/DevTools.Mcp.Revit/`, `source/DevTools.Mcp.Acad/` (`IBuiltInMcpTool` / `IBuiltInMcpResource`). Registered from add-in `Composition/`. The `Mcp.*` prefix is not a neutrality claim.
- Visualization: `source/RevitDevTool/Visualization/` (DirectContext3D — entirely Revit-host, not in shared code)
- Future hosts: add new host projects rather than extending shared code with platform-specific branches.

## Assembly load (three jobs)

Product behavior and invariants are authoritative in
[`docs/product/assembly-isolation.md`](../product/assembly-isolation.md). This
section only maps those rules to repository owners.

`DevTools.AssemblyIsolation` owns the shared assembly-load kernel. Do not add a
fourth path. Feature adapters compose its plans: `CommandIsolationPlan`,
`ScriptIsolationPlan`, `McpAssemblyIsolationPlan`, `NUnitIsolationPlan`, and the
host command-discovery metadata sessions. `Share(assembly)` reuses that loaded
instance and forgives version for it only. `Pin(assembly)` requires full
identity. Neither is an ambient name list. PyRevit uses
its application-lifetime `AssemblyLoader.ForDefaultContext()` for selected
extension candidates, so IronPython `clr.AddReference` binds the same copy.
Stub dumping (`AssemblyGenerator`) resolves ILPack
manifest references with the kernel's `LoadedAssemblyResolveScope` (loaded
instances, full identity only). MSTest testhost discovery opens the test
assembly with `DiscoveryAssemblyLoad`, like NUnit and TUnit.

| Job | Entry |
|-----|--------|
| Add-in deploy folder, once | `AssemblyIsolation/Loading/AssemblyLoader` (`LoadPath` + `Register`) |
| Dynamic / command ALC | `AssemblyIsolation` session composed by the command feature's isolation plan |
| NUnit generation | `AssemblyIsolation` session composed by NUnit's generation plan; net48 stays in the host default AppDomain (`Isolated`) |

Compile-only Autodesk refs used by testhost discovery are resolved through
`DiscoveryAssemblyLoad` (`discovery-refs.txt`). The selected MTP sibling is a
normal testhost assembly reference, not a private bootstrap loader.

`libs/pythonnet-stub-generator` is an independent submodule with no
`DevTools.AssemblyIsolation` reference. Its own `StubBuilder` resolver and
shared-framework probing are outside the kernel; the repository loading scan
skips that submodule and asserts it stays decoupled.

Native dialog and process-start P/Invoke for launch stays inside `DevTools.Hosting` (`DialogNative`, `HostProcessLauncher`). The launched host inherits no handle of the launching process. Do not create `Hosting → Utilities` for Interop. WPF owner/title-bar stays `DevTools.UI/Win32Utils`.

## Standalone Daemon

- `source/DevTools.Daemon/` runs outside hosts as `DevTools.Daemon.exe` (Avalonia tray with the HandyControl Avalonia fork, Native AOT). Everything of it that is not a window sits in `source/DevTools.Daemon.Core/` (Native AOT-clean, no UI); a new service goes there, a view or view model goes in the exe.
- `HostSessions` discovers SDK MCP pipes (`DevToolsMcp_{Host}_{Version}_{PID}`) and owns one catalog per process.
- Pytest/control uses `DevTools_{Host}_{Version}_{PID}` (`DevToolsPipeServer`).
- Daemon external tools: infrastructure (`list_hosts`, `launch_host`, `read_file_info`) plus `code_mode`. `list_machines` is a gateway tool.
- Agent skills are engine-owned: `source/DevTools.Mcp.Engine/Skills/`.
- In-host built-in tools (shared runtime): listed in [MCP/tools.md](../architecture/MCP/tools.md#in-host-tools).
- Startup dialog catalogs are per host spec (`RevitStartupDialogSpec` / `AcadStartupDialogSpec`), not a merged Autodesk bag. Generic Hosting polls EnumWindows + BM_CLICK with no product keywords and no self-timeout. MCP and NUnit share `HostLaunchWaiter.UntilAsync` (one wait loop, caller ready-probe). Timeout is the safety valve (`launch_host` 10 min, adapter `LaunchTimeout`). See [0018](../decisions/0018-host-identity-and-out-of-process-infrastructure.md).
- Remaining gaps for AutoCAD: no shipped MCP toolset.

## Rules for platform edits

- Wire contracts: change both sides in one change (`BridgeMessage`, `PytestContracts` with `models.py`, MCP pipe names).
- pytest bridge: discover and run are separate flows. Fix each in its own path.
- Packaging: decide which product ships the code (`daemon`, `addin`, `nettest`, `pytest`) before you move it. Each
  product declares its roots, version file, and tag in `build/Products/Product.cs` ([0059](../decisions/0059-independent-product-releases-and-one-gate-ci.md)).
- `DevTools.TestAdapter` has no `ProjectReference` to an MTP project ([Testing](../architecture/Testing/README.md)).
- net48: use `ArgumentNullException.ThrowIfNull` and other new BCL calls; Polyfill supplies them. Add a polyfill only when a compile fails.

## Boundary Checklist

- Default: new features go into shared `DevTools.*` libraries unless they require host-specific APIs.
- Shared services should depend on interfaces, not Revit/AutoCAD/Tekla/Bentley APIs.
- Host projects should implement adapters for command discovery, host context execution, script bridges (`IPythonBridge`, `IIronPythonBridge`), and visualization.
- UI/view models in shared presentation code should expose host-neutral behavior.
- Host-specific rendering, transactions, threading, and document context must stay in host projects.
- When adding a feature to one host, evaluate whether the design can be shared or extracted into a shared abstraction for future hosts.

# Code Execution: Scripts & Assemblies

## Orchestrator Flow

```mermaid
flowchart LR
    subgraph Load["Load Phase"]
        UI["UI/ViewModel"] --> Orch["ExecutionOrchestrator"]
        Orch --> Provider["IExecutionProvider"]
        Provider --> Tree["ExecutionNodeRoot"]
    end

    subgraph Execute["Execute Phase"]
        Tree --> Strategy["IExecutionStrategy\n(Python/IronPy/FSharp/CSharp/Assembly)"]
        Strategy --> Host["Host Adapter\n(IHostContextExecutor)"]
        Host --> Result["ExecutionResult"]
    end

    subgraph Watch["File Watch"]
        Watcher["FileWatcherService"] -.->|file changed| Orch
    end
```

**Load**: UI requests a path → orchestrator asks providers to discover nodes → builds execution tree.

**Execute**: User selects a node → strategy compiles/interprets → dispatches through `IHostContextExecutor` → returns result. AutoCAD dispatch is [autocad-context.md](autocad-context.md).

**Watch**: File watcher monitors roots → triggers reload on changes → `TreeStateManager` preserves UI state.

Rules that keep the tree right while files and callers change at the same time:

- Discovery is awaited first. One synchronous step on the UI thread then finds the root again by path and changes the tree.
- A DLL that disappears, or is renamed to another extension, keeps its root for 10 seconds, because a build deletes the
  DLL before it writes the new one. Only then is the root dropped.
- An event for a root reloads that root, not a parent folder that also contains it.
- When the watcher loses events, the whole root counts as changed.

---

## ContainerMode

| Mode | Provider | Notes |
|------|----------|-------|
| `Script` | `ScriptExecutionProvider` | Folder scan for `*script.py`, `*script.fsx`, `*script.csx`. |
| `Assembly` | `AssemblyExecutionProvider` | `.dll` reflection. Host-specific `ICommandDiscovery`. |

Command discovery reads metadata through `MetadataScan` (`DevTools.AssemblyIsolation.Metadata`). A type or method whose references do not resolve is skipped and logged as one warning; the other commands in the DLL are still listed. A type can have a base type that does not resolve, such as one from an assembly that another add-in loads from bytes. AutoCAD then reads the methods the type declares itself. Revit warns only if the type has `[Transaction]`, which every Revit command carries; any other type is not a command. AutoCAD checks `[CommandMethod]` before the method signature and reads the name from its `globalName` argument. Both hosts build resolution paths with `MetadataResolutionPaths.Collect`: the DLL folder, the runtime, the folders of host API and WPF anchor types, and every assembly the host has loaded, so Civil 3D types resolve inside Civil 3D.

`ScriptExecutionProvider` skips folders: `docs`, `resources`, `bin`, `obj`, `packages`, `node_modules`, `output`, caches, virtualenvs, and agent/tool folders.

---

## ExecutionMode (Script Runtimes)

### Python

Init, backends, host-attach, and native constraints: [python-runtime.md](python-runtime.md).

- Host owns CPython → attach pythonnet, then **uv**. Pixi is not tried.
- No host interpreter → **Pixi**. uv is not tried.
- Pip only if that chosen manager’s setup/`VerifyRunnableAsync` fails.
- Overlay, `python3.dll` forwarder, and init order: [python-runtime.md](python-runtime.md).

### IronPython

`IronPythonExecutionStrategy` executes `*_ipy_script.py`. Policy: [0033](../../decisions/0033-ironpython-pydevd-debugger.md).

**Stacks.** pyRevit loaded → `IIronPythonBridge.TryGetHostEngine` (ScriptExecutor) and static `IronPythonDebugger` on that loader engine (`clean: false`, `full_frame: false`, reuse). No pyRevit → embedded engine: `IronPythonInitializer` creates the session engine in its `InitializeAsync` sync prefix; `IronPythonExecutor` runs scripts on that engine. Same static debugger. Do not `CreateEngine` or `Runtime.Shutdown` on the loader engine.

**Bridges.** Host bridges configure builtins and CLR assemblies only. AutoCAD `AcadIronPythonBridge` loads AcCoreMgd / AcDbMgd / AcMgd (parity with CPython `SetupAcad.py`). Revit injects `__revit__` and RevitAPI / RevitAPIUI. `DlrScriptHost` is the DLR façade (typed 3.4 or `ReflectionBound` on a foreign loader engine). pyRevit `ScriptExecutor` / `PyRevitLoader` bindings stay in the Revit host.

**Search paths.** The embedded engine uses `IronPythonSearchPaths.ForNativeHost` only. On the pyRevit engine, `SetSearchPaths` replaces the list for that command. Final order:

1. pydevd extract root
2. script directory
3. hierarchy `lib` / `bin`
4. TFM-selected extension DLL directories
5. loaded folder
6. search paths a loaded pyRevit `ScriptCommand` already carries
7. `pyrevitlib`, then `site-packages`

`pyrevitlib` / `site-packages` come from walking `PyRevitLoader` up to `pyRevitfile`. The `ScriptCommand` string is written by pyRevit 5, 6, and the pyRevit 7 Python loader from `extensionmgr` (`*.lib` root only). The pyRevit 7 C# loader writes it from `LibraryExtensionSearchPaths.Collect` (`*.lib` root plus nested `lib/` when present). When no command assembly is loaded yet, the pyRevit 7 builder methods are the fallback. `PyRevitAssemblyLoader` picks one managed DLL per simple name from `lib/**` and `bin/*/` by `TargetFrameworkAttribute` vs the host runtime. One load per `*.extension`.

**Each run.** The same engine stays up so the pydevd listener survives. `IronPythonDebugger.DropUnknownModules` drops `sys.modules` entries whose `__file__` is a real file outside two known roots: the pyRevit install (directory that contains `pyRevitfile`, so `pyrevitlib` and `site-packages`) and the pydevd extract. A package without `__init__.py` has no `__file__` and is judged by its `__path__`. Other modules with no `__file__`, and embedded stdlib whose `__file__` is `<resource>`, stay. On the embedded engine each run also gets a fresh `sys.path` with the script folder first, and the streams, overwritten builtins and the current folder are put back afterwards (`Output.py`, shared with CPython).

**Debugger.** The embedded engine uses Frames without `Tracing`. The pyRevit loader engine must not set `full_frame`: that enables `Tracing`, and IronPython 3.4 then cannot `import pydevd`. `from pyrevit import HOST_APP` runs on the loader engine before pydevd `enable_tracing` (warmup and each Run) so `_perf.mark()` cannot import `coreutils` while `HOST_APP` is still unset. Listen sets `PYDEVD_DISABLE_FILE_VALIDATION` before importing pydevd under `cli`, then forces `IS_WINDOWS=True`. pyRevit's embedded stdlib records `co_filename` as `ntpath.py`; without the flag, pydevd prints that file-validation warning to stderr at startup.

In-process debugger is PyDev.Debugger **2.8.0** under `%APPDATA%\RevitDevTool\pydevd\PyDev.Debugger-pydev_debugger_2_8_0`. The host listens with `HTTP_JSON_PROTOCOL` + `pydevd._enable_attach` on **4567** (no `_wait_for_attach`). VS Code/Cursor attaches with `"type": "debugpy"` connect `localhost:4567` (same client as CPython on **5678**; two sockets). Handshake and expand-getattr quieting live in `IpyDebugger.py`. In both runtimes (`LostClient.py`), a client that closes the socket without a DAP `disconnect` counts as disconnected: breakpoints go and a stopped script runs on, so the host does not hang. Execution UI chips read `DebugEndpoints` (`Port`, `Attached` per runtime). pydevd loads on its own thread, so host start does not wait for it; a run that comes earlier awaits `IronPythonInitializer.DebuggerReady`, because pydevd patches `sys.platform` and `os.path` while it loads.

**Limit: deep recursion.** Each IronPython call uses a lot of native stack. On a 1 MB thread, the size `Revit.exe` reserves, an
exception raised about 150 calls deep overflowed the stack in a .NET 10 probe and ended the process. Nothing can catch that, so recurse deeply in
CPython instead.

### FSharp

- `FSharpExecutionStrategy` compiles `.fsx` through `FSharpCompilationCache`.
- `FSharpDependencyResolver` handles `#r "nuget: ..."` directives.
- `NugetManager` restores packages under `%APPDATA%\RevitDevTool\nuget`.
- When nuget or file `#r` must be rewritten, the graph is copied under `%TEMP%\DevTools\fsx_cache` (commented `#r`, remapped `#load`, `--reference:`). Each temp file starts with `#line 1 "<original>"` so FSI `--debug+` sequence points map back to the source the user edits. Eval of an unchanged graph still uses the original path.
- Compilation has a hard timeout.
- Host year `#if` symbols (`REVIT` / `AUTOCAD`, `{HOST}{year}`, `{HOST}{year}_OR_GREATER`) come from `CompileScriptSymbols` via `IHostAppInfo.VersionNumber`, matching `props/Revit.targets` and `props/AutoCad.targets`. FSI gets them as `--define:`.

### CSharp

- `CSharpExecutionStrategy` compiles `.csx` through `CSharpCompilationCache`.
- `CSharpDirectiveParser` handles references and package directives. `#r` / `#load` are commented in place (line numbers stay aligned with the file on disk).
- AppDomain assemblies are still imported as Roslyn metadata refs (`#r` / NuGet first). Duplicate simple names (e.g. Revit 2027 `Autodesk.Http.*` under `AddIns\IssuesManagement`) are skipped so CS1704 does not fail the compile.
- Emit is Debug + portable PDB, loaded with the collectible/net48 isolation session so an attached host debugger can bind the original `.csx`. `#r nuget` still resolves through `NugetManager`; it is not left as compiler syntax.
- Compiled script outputs use the feature-owned `ScriptIsolationPlan` with the
  shared assembly-isolation session. Identity and lifecycle behavior follows
  the [assembly-isolation product contract](../../product/assembly-isolation.md).
- Compilation has a hard timeout.
- Roslyn parse options take the same `CompileScriptSymbols` list, so `.csx` can use
  `#if REVIT2025_OR_GREATER` (and AutoCAD-family equivalents) like host add-in code.

### Assembly (Dotnet)

- `AssemblyExecutionStrategy` loads IL from `.dll`, invokes method.
- Also used as MCP source kind for .NET assembly tools.

---

## Package Service

`PackageService` is the UI facade. It branches on **marketplace** only:

| Marketplace | Store |
|-------------|--------|
| NuGet | `NugetPackageStore` |
| CondaForge / PyPI | `IPythonPackageStore` for the **current** `PythonBackend` |

Python backends are equal implementations of `IPythonPackageStore` (`PixiPackageStore`, `UvPackageStore`, `PipPackageStore`). `PackageService` picks the store whose `Backend` matches `PythonInitializer.Provider`. No `switch` on backend inside `PackageService`.

- **uv**: host-owned-interpreter sidecar (PyPI, version-matched).
- **Pixi**: owns in-process CPython when the host has no interpreter (conda-forge + PyPI).
- **pip**: last chain step — pyRevit `cengines` when the chosen Pixi or uv manager cannot run.

Operations: list, remove, remove all, update latest, and repair.

# 0084 net8 Uses Current Packages, With Init Setter Calls Repaired by Mono.Cecil

Date: 2026-12-25

## Status

Accepted. Settles the question [0082](0082-test-engine-core-contract-and-dotnet-run.md)
left open: MTP 3, which has no net8 build, against net8 test projects.

## Context

- Revit and AutoCAD 2025 and 2026 add-ins are built for net8. Autodesk moved
  Revit 2025.5 and 2026.5 to the .NET 10 runtime, but earlier updates stay on .NET 8.
- `Microsoft.Extensions.*` and `System.*` 11, `ModelContextProtocol` 2.5, MTP 3, and
  MSTest 5 have no net8 build.
- With everything on 11.0.1 and 2.5.0, the Revit 2026 add-in built with 0 errors.
  In Revit 2026.4 every `testing/run` lost its connection, and 6 MCP catalog tests
  failed, all with `MissingMethodException`.

### Root cause

A package that drops net8 is not refused. NuGet takes its netstandard2.0 build
instead, and that build is not binary compatible with the net8 build:

1. The signature of an `init` setter includes a required modifier,
   `System.Runtime.CompilerServices.IsExternalInit`.
2. .NET 5 and later have that type, so a net8 build names the one in .NET.
   netstandard2.0 does not, so each netstandard2.0 build carries a private copy
   and names that.
3. For the runtime these are two different methods. A library compiled against
   one build does not find the setter in the other.

`System.Text.Json` 11 itself runs on .NET 8. What fails is a library compiled
against a net8 build of it, in a process that loads the netstandard2.0 build:

| Caller | Compiled against | Loads |
|--------|------------------|-------|
| `DevTools.Ipc` (net8) | `System.Text.Json` 8 of the .NET 8 SDK | 11, netstandard2.0 |
| `Microsoft.Extensions.AI.Abstractions` 11.1 (net8) | `System.Text.Json` 10 | 11, netstandard2.0 |
| `DevTools.TestAdapter` (net8) | MTP 2.5, net8 | MTP 3, netstandard2.0 |

The source-generated JSON contexts call init setters, so every library that uses
them is exposed. The same add-in fails on the .NET 10 runtime too: the build
decides this, not the runtime.

## Decision

1. **All target frameworks use the same package versions**: `Microsoft.Extensions.*` and
   `System.*` 11, `ModelContextProtocol` 2.5.
2. **`DevTools.BindingFixer` repairs the calls with Mono.Cecil.** For each init setter call it
   compares the modifier in the call with the one in the DLL that ships, and points the
   call at that one. It changes only calls that cannot bind; a DLL without one keeps its
   bytes, and a changed DLL keeps its symbols.
3. **Order for a net8 add-in: build, ILRepack, repair, scan, publish.** The repair runs on
   what ships: the merged DLL and the loose DLLs beside it (`props/BindingFixer.targets`).
4. **`RevitDevTool.TestAdapter` ships the tool** and runs it on the output of a net8 test
   project. Microsoft.Testing.Platform is a DLL of that project, so only its build knows
   whether MTP 2 or 3 loads. `FixInitSetters=false` turns it off. The adapter uses normal
   object initializers again; no code works around the setters.
5. **`compile addin` still scans the published DLLs** (`InitSetterBinding`) and refuses a call
   that does not bind. The scan shares no code with the repair, so it also checks the tool.

## Alternatives Considered

1. **Keep net8 on the last versions with a net8 build** (10.0.x, MCP 2.4). Works, and needs
   no repair. Rejected: two versions of each package, and the shared code can use only what
   the older one has. It is the way back if a later package breaks net8 in another way: set
   `MsVersion` and `McpVersion` by target framework.
2. **Repair before ILRepack.** Also passes. Rejected: more DLLs to rewrite, and what is
   checked is not yet what ships.
3. **Set the members by reflection.** Rejected. It covers our own calls one by one and
   cannot cover the calls inside `AI.Abstractions` or the MCP SDK.
4. **Treat the "doesn't support net8.0-windows" build warning as an error.** Rejected. A
   package can keep its net8 build and still depend on one that dropped it.

## Consequences

Positive:

- One set of package versions. net8 test projects can bring a package that dropped net8
  if it still has a netstandard2.0 build. `MSTest.TestAdapter` 5 has none, so MSTest 5
  cannot run on net8; the adapter package stops that build with one sentence.

- A user's net8 MCP toolset on SDK 2.5 needs no repair. The host builds the tools with its own repaired SDK, and the
  toolset only gives attributes and methods. Checked on 2026-12-27 with an unrepaired toolset in Revit 2026. Only
  toolset code that calls `McpServerTool.Create` or `AIFunctionFactory.Create` itself fails.

Tradeoffs:

- Microsoft does not support or test version 11 on net8. `SuppressTfmSupportBuildWarnings`
  hides that warning for net8 projects.
- A repaired third-party DLL loses its Authenticode signature and its valid strong name.
  .NET does not check either when it loads a DLL.
- Only calls to init setters are repaired and scanned. An override of an init property from
  another DLL, or a member that a package removed, still fails at run time.

## Follow-Up

- Remove the tool when no net8 host is supported.

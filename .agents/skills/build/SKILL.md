---
name: build
description: >
  Compile, test, deploy, and pack RevitDevTool with the right MSBuild
  configuration and flags. Use after editing source/, tests/, or build/, when you
  need proof the change builds, or when a host, Daemon, or package must be redeployed.
---

# Build and Verify

Run proof in this order and stop at the last step your change reaches:

```text
1. Compile   the projects you touched
2. Test      focused in-repo tests (contracts, dispatch, parser, MSBuild surface)
3. Deploy    only when host or Daemon runtime code changed
4. Pack      only when the installer or the TestAdapter NuGet surface changed
```

When the task's edits are finished, run `pwsh -File scripts/format-lint.ps1` once; it formats the
changed `.cs` and `.xaml` files ([formatting-linting.md](../../../docs/agents/formatting-linting.md)).

## 1. Compile

| You edited | Build command |
|------------|---------------|
| Shared `DevTools.*` or tests (multi-TFM) | `dotnet build <csproj> -c Debug` |
| `RevitDevTool` / `DevTools.Mcp.Revit` | `dotnet build source/RevitDevTool/RevitDevTool.csproj -c Debug.Autodesk.2025` + compile-only props |
| `AcadDevTool` / `AcadDevTool.Core` / `DevTools.Mcp.Acad` | `dotnet build source/AcadDevTool/ACadDevTool.csproj -c Debug.Autodesk.2025` + compile-only props |
| `build/` packaging | `-c Release` on the affected project |
| Code sensitive to the host year | Repeat with `-c Debug.Autodesk.2022` (net48) and `.2027` (net10) |

Compile-only props, for host projects:

```text
-p:DeployAddin=false -p:ILRepackable=false
```

They apply to projects with `UseRevit=true` or `UseAutoCad=true`. Without them the build deploys to `%AppData%` and repacks.
Shared `DevTools.*` projects do not need them. `DevTools.TestAdapter` needs only `-p:ILRepackable=false`.

## 2. Test

Everything in-repo runs on Microsoft Testing Platform (MTP) through `dotnet run`.
Filter with MTP syntax (`--filter ClassName`); VSTest expressions
such as `FullyQualifiedName~` match nothing.

| Surface | Command |
|---------|---------|
| In-repo `tests/*.Tests.csproj` | `dotnet run --project tests/<proj>/<proj>.csproj`, optionally `-- --filter ClassName`. Coverage: [test-matrix.md](../../../docs/agents/test-matrix.md#line-coverage) |
| Product samples (`samples/DevTools.*.SampleTests`) | `dotnet run --project samples/…/<proj>.csproj [-c <Config>] [-- --filter MethodName]`. Host test projects run one after another |
| Execution tests | `tests/DevTools.Execution.<Scope>.Tests` with scope CSharp, FSharp, Python, IronPython, Pytest, Mcp, or Services |
| MCP tests | `tests/DevTools.Mcp.<Module>.Tests` with module Core, Catalog, Adapter (host pipe), Client (host sessions), Server, or Engine. Build the sample toolsets first, or parser tests Skip |
| Python parser (this repo) | `scripts/test-pyserver.ps1` |
| TestAdapter consumer surface (net48, net8, net10) | `scripts/test-adapter-matrix.ps1` after `pack nettest` |
| Frontend sample `samples/PythonDemo/revit_dashboard_ui/` | `pnpm check` |

```powershell
dotnet run --project tests/DevTools.Mcp.Core.Tests/DevTools.Mcp.Core.Tests.csproj
dotnet run --project tests/DevTools.TestAdapter.Tests/DevTools.TestAdapter.Tests.csproj
```

Keep the default progress output (no `--progress off`).

Run one testhost per test project. A second `dotnet run` on a project whose
testhost is live fails with `MSB3027` on `tests/*/bin`; wait for it or skip that project.

## 3. Deploy and live host

| Goal | Command |
|------|---------|
| Reload the Revit add-in | `scripts/build-host.ps1 -HostApp Revit -Year 2025` |
| Several hosts or years | `scripts/build-host.ps1 -HostApp Revit,AutoCAD -Year 2025,2026` ([build-matrix.md](../../../docs/agents/build-matrix.md#host-build-script)) |
| Reload the Daemon | `dotnet publish source/DevTools.Daemon -c Release -p:DeployDaemon=true` (Native AOT; stops it and deploys the exe and its native libraries to the bundle) |

`scripts/build-host.ps1` stops only the `-HostApp` and `-Year` it builds. Never
stop every Revit process: other running versions may hold someone's work.

## 4. Pack

| Artifact | Command |
|----------|---------|
| Add-in payloads, `update-manifest.json`, bundle zip in `output/addin` | `dotnet run --project build -- compile addin`, then `pack addin` |
| Velopack `RevitDevTool-Setup.exe`, nupkg, `releases.*.json` in `output/daemon` | `dotnet run --project build -- pack daemon` |
| TestAdapter NuGet in `output/nettest` | `dotnet run --project build -- pack nettest` |
| Compile and host-free tests of one product, as CI runs them | `dotnet run --project build -- ci <daemon\|addin\|nettest\|pytest>` |
| A release, without publishing | `dotnet run --project build -- release <product> --dry-run` ([release.md](../../../docs/agents/release.md)) |

`dotnet run --project build` with no target prints the targets and products (ADR 0059 §10).
Every pack is `0.0.0-local.<UTC stamp>`, so it never collides with a published or
earlier local package. The repo `NuGet.config` maps `RevitDevTool.TestAdapter` to
`output/nettest` and the samples float on `0.0.0-local.*`, so the next sample build
restores the newest pack. Consumer-side proof (restore from that nupkg and
`--list-tests` on net48, net8, net10) is in `docs/agents/host-testing.md`.

## When proof is enough

- Compile green on touched projects: enough for shared and platform refactors.
- Add a focused test when contracts, dispatch, parsers, or the MSBuild surface changed.
- Add the `live-host` skill when the Daemon or host wire or tool surface changed.

A headless Skip listed in `docs/agents/test-matrix.md` is not a regression. When
a live host is unavailable, name the step you skipped.

## Symptom to fix

| Symptom | Likely cause | Fix |
|---------|--------------|-----|
| CS errors after editing `DevTools.*` | Shared multi-TFM break | Compile the project you touched |
| CS errors only on `net48` | Polyfill or API surface | Same csproj with `-c Debug.Autodesk.2022` |
| MSB3027, file locked | The target host year is running, or a second testhost holds `tests/*/bin` | Host: `scripts/build-host.ps1 -HostApp Revit -Year 2025`. Testhost: wait for the running one |
| `build/` fails with `'Solutions' does not contain a definition for 'RevitDevTool'` | A second checkout nested under the repo root (a git worktree or a copied repo) gives Sourcy two of every solution and project | Keep worktrees outside the repo folder; `git worktree list`, then `git worktree remove` the nested one |
| MCP client lists 0 tools | Bad Daemon `outputSchema` or stale bundle | Republish the Daemon and reload MCP (`live-host` skill) |
| Host starts but add-in missing, no pipe | Startup threw before FileLogProcessor | `diagnose-host` skill |
| Parser or MCP test fails on a missing DLL | Sample toolset not built | `dotnet build samples/McpToolsetDemo -c Debug.Autodesk.2025` |
| Parser test cannot find the pixi env | `%APPDATA%\RevitDevTool\pixi-env` absent | `scripts/test-pyserver.ps1` or `pixi install` at repo root |
| Unit test fails with a UI or thread hint | Host code assumed a dispatcher | The headless path runs inline (`HostUiHelper.RunOnMainThread`); see `test-matrix.md` |

All host years and TFMs: `docs/agents/build-matrix.md`.

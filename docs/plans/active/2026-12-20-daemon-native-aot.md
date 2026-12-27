# Execution Plan: Daemon and MCP Stdio as Native AOT (0083)

Date: 2026-12-20

## Status

Active

## Outcome

`DevTools.Daemon` (tray, Avalonia UI, tunnel, auth, update) and `DevTools.Mcp`
(stdio) publish as Native AOT on net10 with zero trim and AOT warnings. Local MCP
clients run `DevTools.Mcp.exe` with no arguments; remote calls go through the
Daemon. Both use `DevTools.Mcp.Engine`. code_mode runs JavaScript on Jint.

## Context

- Decision: [0083](../../decisions/0083-daemon-and-mcp-stdio-native-aot.md), supersedes 0032.
- Today: [`docs/architecture/MCP/daemon.md`](../../architecture/MCP/daemon.md),
  [`transport.md`](../../architecture/MCP/transport.md), [`tools.md`](../../architecture/MCP/tools.md).
- Packages: Microsoft 10.0.16, MCP SDK 2.4.1 (`Directory.Packages.props`).

## Scope

In scope:

- New projects `DevTools.Mcp.Engine`, `DevTools.Mcp` (exe); the Daemon moved to
  Native AOT and Avalonia.
- Shape checks for the new and moved code; AOT warnings as build errors.
- Packaging, CI, docs, and the live MCP checklist.

Out of scope:

- Host add-ins (stay WPF, keep their TFMs).
- Module marketplace (later; manifests only).
- Gateway service changes.

## Approach

Each phase is one worker brief with an expectation, the tests it adds, and the
docs it updates. The leader verifies a phase before the next starts. No phase
keeps a compatibility path.

0. **Re-spike on net10 + MCP 2.4.1.** Jint code_mode, `McpClientPassthrough`
   with `[DynamicDependency]`, ACadSharp DWG, Velopack apply with the named
   event, Avalonia 12 + HandyControl fork. Each publishes AOT with 0 IL
   warnings. Report size and start time. Scratch only, no repo edits.
1. **Shape checks.** Generic scans in `tests/Shared/Architecture` (type lines,
   method lines, complexity, constructor dependencies, folder size, namespace =
   folder, unique type names, static classes, comments) with known lists.
   `docs/agents/code-rules.md` names one check per rule. New AOT projects set
   `IsAotCompatible` and fail on IL2xxx/IL3xxx. An AOT publish smoke target in
   `build/`.
2. **Extract `DevTools.Mcp.Engine`** from the Daemon, still JIT: host
   discovery, routing, tools/list, tools/call, resources. Behavior unchanged;
   Daemon tests stay green; engine tests move with the code.
3. **code_mode on Jint.** `search`, `describe`, `invoke`, `read`; limits for
   time, statements, memory, recursion. Roslyn leaves the Daemon. Tests are JS
   scripts. Tool description and docs updated.
4. **`DevTools.Mcp` stdio exe, Native AOT.** No arguments; finds host pipes;
   exits 0 on the Daemon's named event. Client registration points at it; the
   Daemon `--stdio` mode is removed. End-to-end test against a fake host pipe on
   the published AOT binary: initialize, tools/list, tools/call.
5. **Daemon core on Native AOT.** Tunnel, auth, control pipe, update; catalog
   discovery, Roslyn, and DXF metadata out of the graph; named event before
   Velopack apply.
6. **Daemon UI on Avalonia.** Tray, lazy main window, sessions, hosts, settings,
   update. WPF and the `DevTools.UI` reference removed. AutomationIds on
   interactive controls; view tests.
7. **Packaging and proof.** Velopack pack, CI jobs, live MCP checklist on
   Revit 2026, architecture docs.

## Risks And Recovery

- A library in the AOT graph gains a trim warning: the build fails on the new
  projects; fix at the source or move the code out of the graph.
- Jint behavior differs from C# code_mode: scripts are new; document the
  globals and limits in the tool description.
- Avalonia native libraries beside the exe: Velopack packs the folder; the
  smoke test checks they load.
- Recovery: each phase is its own reviewed change; revert the phase.

## Progress

- [x] ADR 0083 and this plan.
- [x] Phase 0 re-spike: all pass under PublishAot on net10 / MCP 2.4.1. Jint 11.1 MB, ~27 ms start; MCP stdio e2e 82 ms, passthrough members unchanged; ACadSharp DWG AOT = JIT; Velopack + named event OK; Avalonia 12.2.2 app 23.5 MB + libSkiaSharp, libHarfBuzzSharp, av_libglesv2. Open: upstream IL warnings (Jint 5, ACadSharp 1, DataGrid 2), fork `new Binding(string)` (38), fork port to Avalonia 12 (~15 files), AOT link needs the VS Installer folder on PATH (vswhere).
- [x] Phase 1 shape checks (known lists: shape 16, structure 34, text 44; shrink only).
- [x] Phase 2 engine extraction: `source/DevTools.Mcp.Engine` and `tests/DevTools.Mcp.Engine.Tests` hold the moved code and tests; Daemon keeps `StdioHostedService`; known-list lines only changed path.
- [x] Phase 3 Jint code_mode: `ScriptRunner` and `CatalogApi` run `search`, `describe`, `invoke`, `read` on Jint with limits in `CodeModeLimits`; Roslyn and the C# compiler are gone from the engine, and engine tests are JS scripts.
- [x] Phase 4 stdio AOT exe: `source/DevTools.Mcp` publishes Native AOT at about 25 MB (Size preference) and answers `initialize` in 31-36 ms warm (68 ms first run); only the Jint and ACadSharp warnings of `aot.known.txt` remain, the Daemon `--stdio` mode is gone.
- [x] Phase 5 Daemon core AOT: `source/DevTools.Daemon.Core` holds auth, tunnel, control pipe, settings, logging, update wiring, and host composition with 0 AOT warnings of our own (the probe exe publishes with only the Jint and ACadSharp lines of `aot.known.txt`), `DaemonUpdater` stops `DevTools.Mcp` through the named event before every apply, and `Dwg_reads_like_jit` runs on a DWG that the test writes.
- [x] Phase 6 Avalonia UI: the Daemon exe is Avalonia 12 with the HandyControl fork (submodule commit 149fbf62, CPM in the repo tree) and publishes Native AOT at 39.2 MB plus libSkiaSharp, libHarfBuzzSharp, and av_libglesv2 with only the Jint and ACadSharp lines of `aot.known.txt`; an AOT probe of the real views reaches main window ready in 451 to 897 ms cold (3 runs), and the single-instance second start exits in 145 to 430 ms.
- [ ] Phase 7 packaging and live proof. Packaging, CI smoke, changelog and docs done; the live checklist is open (runs after Phase 8 and 9).
- [x] Phase 8 UI pass (Daemon.Tests 52/52; the Updates tab loads in `Task.Run` behind `hc:LoadingLine`): tabs Account (with Device), Connections, Updates, Settings with icons; state words as labels; Updates loads off the UI thread with a loading indicator.
- [x] Phase 9 clean-up for RAM and speed (advisor review): tray holds no window objects; Daemon host sessions only with the tunnel; allocation-free pipe scan; GC settings kept only if measured; code_mode passes host JSON through; one `McpEngine.Serve`; engine drops the host catalog reference; update notices without the relay; host vocabulary and `list_hosts`.

## Decisions

- 2026-12-20: two exes, not three; the core and the UI always run together.
- 2026-12-20: net10, not net11; Microsoft stays 10.0.x for the net8 add-in.
- 2026-12-20 (advisor review, measured): both exes use
  `OptimizationPreference=Speed` (about -35 % RAM, first Jint run 52 -> 12 ms;
  exes grow 24 -> 32 MB and 39 -> 53 MB) and run one compacting GC when idle.
  GC config knobs stay off (no measured effect, or env-only). The Daemon keeps
  host sessions only while the tunnel is online; Connections lists hosts from a
  pipe scan. The wire word `primitiveType` stays. First fix: enum values in
  ZLogger messages throw under AOT (`UpdateScheduler`, `UpdateTray`).
- 2026-12-20: the agent tool `list_processes` becomes `list_hosts` (clean cut,
  wire change), together with the host vocabulary pass. In the same pass
  `CatalogApi` becomes `CodeModeGlobals` (it is the four script globals),
  `CatalogRuntime` folds into it, and `MatchedPrimitive` folds into `Match`.
  `McpStop` becomes `McpShutdown`, and its named event `McpShutdownEvent`
  (constant, env override and docs follow).
- 2026-12-20: the Daemon stays a plain Avalonia app from start (no lazy UI
  start, no native tray interop); one process per user through the
  single-instance guard. RAM work goes into clean code, not a second UI path.
- 2026-12-20: the Daemon renders in software (`Win32RenderingMode.Software`);
  GPU rendering loaded the graphics driver at start. Measured on the installed
  AOT build: tray only 42 MB private (GPU: 83 MB; old JIT Daemon: 231 MB),
  window open 45 MB; `DevTools.Mcp.exe` idle 21 MB.
- 2026-12-20: HandyControl fork ported to Avalonia 12.2.2 on submodule branch
  `devtools/avalonia12` (4 commits, not pushed; fork code 0 AOT warnings,
  DataGrid upstream 2). The owner merges it after reviewing the new Daemon.
  Phase 6 makes it build in the repo tree: Avalonia versions move to
  `Directory.Packages.props` and the fork drops its `Version=` attributes.
  Visual check at review: ListBox content alignment, Window title bar.

## Validation

- Focused proof: unit tests per phase; shape checks; AOT publish with 0 warnings.
- Integration or end-to-end proof: stdio e2e on the AOT binary; live MCP checklist
  (`.agents/skills/mcp-live-test/SKILL.md`) on Revit 2026.
- Repository-required checks: build skill, `scripts/format-lint.ps1` once per phase.

## Result

Complete after implementation.

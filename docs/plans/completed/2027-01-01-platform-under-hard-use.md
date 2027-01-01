# Execution Plan: Platform Holds Under Hard Use

Date: 2027-01-01

## Status

Completed

## Outcome

The command tree, the UI thread, and the deploy script stay correct when many things happen at once: rebuilds while
the tree reloads, log lines from any thread, a host that closes early, several agents that deploy.

## Context

- Evidence: fixes on `develop` since 2026-10-01 and the faults that came back in past live sessions.
- [0057](../../decisions/0057-command-execution-shared-by-panel-and-mcp.md) gives the command tree one owner.
- [0096](../../decisions/0096-platform-code-limits-only-tighten.md): touched code may not get worse.

## Scope

In scope:

- **A, command tree.** Discovery reads, then one synchronous step on the UI thread changes the tree. No step that
  awaits leaves the tree half changed, and a result is never thrown away for an older one.
- **B, thread crossing.** A log line or a catalog change from any thread never touches the UI or the host API, never
  blocks, and never throws into its caller. A closed host keeps the log of its last session.
- **D, Python and .NET.** A Python run never sees what another run left behind, a package change is never lost, and a
  failure says what went wrong and where, on the host side and in the pytest client.
- **C, deploy.** `build-host.ps1` needs the host by name, and the local TestAdapter package matches the add-in it deploys.

Out of scope:

- New product features, changes of a wire contract, other branches.

## Approach

A: `ExecutionOrchestrator` finds the root again by path after it waits; `FileWatcherService` keeps its timers under one
lock, watches the root and not its parent, and reports a lost-events error as a change of the root.
B: one helper posts work for the idle UI thread; both hosts use it. C: a mandatory parameter and a freshness check.

## Risks And Recovery

- A watch that is too narrow misses a change. Tests cover create, delete, rename and overflow for a DLL and a folder.
- Each part is one commit, so it can be reverted alone.

## Progress

- [x] A, command tree
- [x] B, thread crossing
- [x] C, deploy
- [x] D, Python and .NET
- [x] Stress run in live hosts

## Decisions

- 2027-01-01: A deleted root is checked again when its event is handled, not only when it is raised.
- 2027-01-01: Python rules live in `ruff.toml` and `ty.toml`; an exception is a per-file entry there, never an inline comment.

## Validation

- Focused proof: a test that fails without the fix, for each fault.
- Integration or end-to-end proof: one host with parallel rebuilds, reloads, runs and log lines from worker threads.
- Repository-required checks: `PlatformRulesTests`, `scripts/format-lint.ps1`.

## Result

Run on Revit 2024, Revit 2027 and AutoCAD 2027:

- Revit 2027: 125 runs of a DLL, two Python folders, IronPython and inline code while the DLL was rebuilt 12 times. No failure,
  no locked file, and all 100,000 lines from 8 threads are in the log.
- Revit 2024 and AutoCAD 2027: 120 alternating CPython and IronPython runs each, no failure.
- pytest: 17 tests, three sessions in one Revit, while MCP calls ran.
- AutoCAD stayed in memory when a script left a thread running. With `Stop.py` it exits in 8 s.

Open: an IronPython exception raised very deep in a recursion can overflow the host's stack (see `code-execution.md`).

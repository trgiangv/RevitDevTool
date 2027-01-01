# Active Execution Plans

Use one evolving plan per coherent workstream when work needs durable memory.
Use `docs/templates/exec-plan.md`, keep progress and validation current, avoid
parallel duplicate plans for the same workstream, and move a plan to
`../completed/` only after the result is verified.


## Platform under hard use (closed)

Command tree, threads, deploy, and Python stay correct under parallel work:
[completed](../completed/2027-01-01-platform-under-hard-use.md).

## MCP skills (active)

The MCP server publishes `revit-automation` and `autocad-automation` as agent skills
([0085](../../decisions/0085-mcp-server-ships-agent-skills.md)):
[2026-12-26-mcp-skills](2026-12-26-mcp-skills.md).

## Product releases and CI (active)

Four products (`daemon`, `addin`, `nettest`, `pytest`), signed `channels.json`, one
`release.yml`, `ci.yml` with one `result` check, PyTest in this repo
([0059](../../decisions/0059-independent-product-releases-and-one-gate-ci.md)):
[2026-11-06-product-releases-0059](2026-11-06-product-releases-0059.md). It also owns the
release proof of the auto-update work.

## Auto-update engine (active, narrowed)

Velopack Daemon package plus custom per-year folders
([0046](../../decisions/0046-per-year-release-payloads-and-update-manifest.md)–[0053](../../decisions/0053-velopack-for-daemon-distribution.md)):
[2026-10-25-auto-update](2026-10-25-auto-update.md). Only the engine features left in
Phase 2 remain; release and discovery moved to the 0059 plan.

## Daemon and MCP stdio as Native AOT (active)

`DevTools.Daemon` (Avalonia) and `DevTools.Mcp` publish as Native AOT on one engine
([0083](../../decisions/0083-daemon-and-mcp-stdio-native-aot.md), supersedes 0032):
[2026-12-20-daemon-native-aot](2026-12-20-daemon-native-aot.md). The live checklist is open.

## Test engine finish (closed)

Framework contract, one-pass generations, cancel and session fixes
([0082](../../decisions/0082-test-engine-core-contract-and-dotnet-run.md)):
[completed](../completed/2026-12-19-test-engine-finish-0082.md).

## Test flow cleanup (closed)

Stable, fast local tests, a test data folder outside `%AppData%`, and format-lint once
per task: [completed](../completed/2026-11-08-test-flow-cleanup.md). CI wiring is separate.

## Test gaps (closed)

Headless-automatable gaps closed:
[2026-09-04-known-test-gaps](../completed/2026-09-04-known-test-gaps.md).
Remaining live-host / year-matrix / pixi-opt-in stay in `test-matrix.md`.

## UI theme (closed)

HandyControl compiles into loose `DevTools.UI`. Hosts do not ILRepack WPF:
[completed](../completed/2026-09-26-handycontrol-replaces-mahapps.md)
([0037](../../decisions/0037-handycontrol-replaces-mahapps.md)).

## MCP tests (closed)

Split god project `DevTools.Mcp.Tests` into module-scoped projects:
[completed](../completed/2026-09-04-mcp-test-project-split.md).

## RevitDevTool.Tools (closed under 0036)

Select/search + Element Finder + Command Browser extract landed under
[0036](../../decisions/0036-revit-monitor-link-element-tokens.md). GeoViz /
Inspect pick-to-overlay abandoned (no plan).

## Revit monitor link-element tokens (closed)

Click-to-select for elements in RVT links (pair token, `SetReferences`,
host-space zoom) + later Tools / Element Finder ownership:
[completed](../completed/2026-09-17-revit-link-element-monitor-tokens.md)
([0036](../../decisions/0036-revit-monitor-link-element-tokens.md)).

## Execution / MSTest.Sdk tests (closed)

- Execution god project split: [completed](../completed/2026-09-13-execution-test-project-split.md)
  ([0034](../../decisions/0034-execution-mstest-sdk-scoped-tests.md)).
- Remaining testhosts: [completed](../completed/2026-09-13-mstest-sdk-repo-migration.md)
  ([0035](../../decisions/0035-mstest-sdk-repo-tests.md)).

## MCP `code_mode` saved results (closed)

Text over 40_000 characters is saved and the return includes its path:
[completed](../completed/2026-10-08-code-mode-result-artifact.md)
([0041](../../decisions/0041-code-mode-result-artifact.md)).

## MCP `code_mode` (closed)

[0040](../../decisions/0040-bm25f-search-and-hit-annotations.md) is Accepted.
Plan: [completed](../completed/2026-10-07-run-csharp-bm25f.md). Waves 0–3
passed on Revit 2025 process 20936, including the image block and the
`readOnly: true` rejection.

## MCP (closed)

- Product: [0027](../../decisions/0027-mcp-product-surface.md). Host pipe:
  [0012](../../decisions/0012-host-mcp-spec-engine.md).
- Host-wire 2.2: [2026-08-31](../completed/2026-08-31-mcp-sdk-2-2-host-wire.md).
- Spec engine: [2026-08-02](../completed/2026-08-02-host-mcp-spec-engine.md).
- Layer identity S5: [2026-09-03](../completed/2026-09-03-mcp-layer-identity-s5.md)
  — landed. S1 vs S2 packaging is not a blocker for the flow plan. The JSON
  bridge stays ([0039](../../decisions/0039-mcp-flow-audit-sdk-reuse-and-vocabulary.md) A4).
- Flow simplification: [completed](../completed/2026-10-03-mcp-flow-simplification.md)
  ([0039](../../decisions/0039-mcp-flow-audit-sdk-reuse-and-vocabulary.md)).
  B2, passthrough removal, and a durable task store stay open.
- MRTR: [2026-08-02](../completed/2026-08-02-mrtr-implementation.md) — G1
  landed; elicitation/progress not product (0027).

## MTP Testing

| Track | Decision | Plan | Status |
|-------|----------|------|--------|
| P1 testing core | [0020](../../decisions/0020-framework-neutral-mtp-host-testing.md) | [completed](../completed/2026-08-17-p1-framework-neutral-testing-core.md) | Landed |
| Kernel extract | [0021](../../decisions/0021-testing-kernel-and-provider-owned-framework-runtime.md) | [completed](../completed/2026-08-17-p2-testing-kernel-extraction.md) | Landed — PolySharp not in plan |
| Open-closed providers | [0024](../../decisions/0024-testing-core-open-closed-providers.md) | [completed](../completed/2026-08-22-testing-core-open-closed.md) | Landed |
| Contract narrow | — | [completed](../completed/2026-09-10-testing-contracts-narrow.md) | Landed 2026-09-10 — `machine-run` rename deferred |
| TUnit spike | — | [completed](../completed/2026-08-21-tunit-revit-testhost.md) | Closed 2026-09-04 — not a production track |
| MSTest provider | [0038](../../decisions/0038-mstest-host-provider.md) | [completed](../completed/2026-09-28-mstest-host-provider.md) | Closed 2026-10-20 — live Revit check has no host log |
| MTP 2.5 pin | [0042](../../decisions/0042-mtp-2-5-removable-test-workarounds.md) | [completed](../completed/2026-10-10-mtp-2-5-pin.md) | Landed |

NUnit MTP-only ([0022](../../decisions/0022-nunit-mtp-only-testing-stack.md)) is
[completed](../completed/2026-08-18-nunit-mtp-only.md).

## Test stack bump and versioning (closed)

MSTest 4.5.2 / MTP 2.5.2 / TUnit 1.78.0, then the
[0055](../../decisions/0055-product-version-wire-contracts-and-satellite-compatibility.md)
steps: [completed](../completed/2026-10-31-test-stack-bump-and-versioning-0055.md).
Live check on Revit 2025, shipped peers included.

## IPC pipes (closed)

Test pipe, MCP pipe, and daemon control pipe stay separate.
[0043](../../decisions/0043-ipc-shared-infrastructure-separate-protocols.md).
Plan: [completed](../completed/2026-10-13-ipc-shared-pipes.md).

# Execution Plans

Execution plans are Git-native working memory for complex tasks. They preserve
enough context for another agent or human to resume work without reconstructing
intent from chat history or a partial diff.

## When To Create A Plan

Use an ephemeral plan for bounded, single-session work.

Create one durable plan when work spans sessions, coordinates contributors, has
meaningful dependencies or ordering, requires recovery steps, or would be unsafe
to resume from the diff alone.

Use `docs/templates/exec-plan.md` and place the file under `active/`.

## Lifecycle

```text
docs/plans/active/<slug>.md
  -> update progress and decisions during implementation
  -> record final validation and result
  -> move to docs/plans/completed/<slug>.md
```

The plan is the primary task artifact. Promote a lasting product or architecture
decision into `docs/decisions/`; keep task-local choices in the plan.

Do not merge completed plans that record different migrations. Cross-link them.
Rename an active plan when its ADR number or workstream id changed.

## Active Plans

| Plan | Decision |
|------|----------|
| [2026-12-26-mcp-skills.md](active/2026-12-26-mcp-skills.md) | [0085](../decisions/0085-mcp-server-ships-agent-skills.md) the MCP server ships agent skills |
| [2026-12-20-daemon-native-aot.md](active/2026-12-20-daemon-native-aot.md) | [0083](../decisions/0083-daemon-and-mcp-stdio-native-aot.md) Daemon and MCP stdio as Native AOT; the live checklist is open |
| [2026-11-06-product-releases-0059.md](active/2026-11-06-product-releases-0059.md) | [0059](../decisions/0059-independent-product-releases-and-one-gate-ci.md) four products, `channels.json`, one-gate CI, PyTest in this repo |
| [2026-10-25-auto-update.md](active/2026-10-25-auto-update.md) | [0046](../decisions/0046-per-year-release-payloads-and-update-manifest.md)–[0053](../decisions/0053-velopack-for-daemon-distribution.md) engine features left in Phase 2 (release work moved to 0059) |

## Recently Completed

| Plan | Completed |
|------|-----------|
| [2026-12-19-test-engine-finish-0082.md](completed/2026-12-19-test-engine-finish-0082.md) | 2026-12-20 (core framework contract, one-pass generations, one cancel path; in `nettest` 0.4.0 and `addin` 4.0.0-beta.10; no record of the P8 live run; [0082](../decisions/0082-test-engine-core-contract-and-dotnet-run.md)) |
| [2026-11-06-framework-shims-nettest-0060.md](completed/2026-11-06-framework-shims-nettest-0060.md) | 2026-11-07 (framework runtimes run from the user's output, floor and major check; live on Revit 2024, 2025, 2027 and Civil 3D 2026; [0060](../decisions/0060-framework-runtime-shims-ship-with-nettest.md)) |
| [2026-09-28-mstest-host-provider.md](completed/2026-09-28-mstest-host-provider.md) | 2026-10-20 (provider in tree; live Revit two-generation check closed without a host log; [0038](../decisions/0038-mstest-host-provider.md)) |
| [2026-09-04-mcp-test-project-split.md](completed/2026-09-04-mcp-test-project-split.md) | 2026-10-20 (god project gone; module-scoped MCP tests) |
| [2026-10-10-mtp-2-5-pin.md](completed/2026-10-10-mtp-2-5-pin.md) | 2026-10-10 (MSTest 4.5.1, MTP 2.5.1, TUnit 1.73.19, public MSTest cancel; [0042](../decisions/0042-mtp-2-5-removable-test-workarounds.md)) |
| [2026-10-08-code-mode-result-artifact.md](completed/2026-10-08-code-mode-result-artifact.md) | 2026-10-08 (large `code_mode` text saved with its path; [0041](../decisions/0041-code-mode-result-artifact.md)) |
| [2026-10-07-run-csharp-bm25f.md](completed/2026-10-07-run-csharp-bm25f.md) | 2026-10-08 (`code_mode` + BM25F; [0040](../decisions/0040-bm25f-search-and-hit-annotations.md)) |
| [2026-10-03-mcp-flow-simplification.md](completed/2026-10-03-mcp-flow-simplification.md) | 2026-10-03 (host SDK pipe, dci2, tasks; [0039](../decisions/0039-mcp-flow-audit-sdk-reuse-and-vocabulary.md)) |
| [2026-09-13-mstest-sdk-repo-migration.md](completed/2026-09-13-mstest-sdk-repo-migration.md) | 2026-09-13 (all in-repo testhosts MSTest.Sdk; [0035](../decisions/0035-mstest-sdk-repo-tests.md) Accepted) |
| [2026-09-13-execution-test-project-split.md](completed/2026-09-13-execution-test-project-split.md) | 2026-09-13 (god project gone; [0034](../decisions/0034-execution-mstest-sdk-scoped-tests.md) Accepted) |
| [2026-09-11-ironpython-pydevd.md](completed/2026-09-11-ironpython-pydevd.md) | 2026-09-11 (live attach; [0033](../decisions/0033-ironpython-pydevd-debugger.md) Accepted) |
| [2026-08-21-tunit-revit-testhost.md](completed/2026-08-21-tunit-revit-testhost.md) | 2026-09-04 (spike closed; not a production track) |
| [2026-09-03-stj-facade-0028.md](completed/2026-09-03-stj-facade-0028.md) | 2026-09-04 (P0 landed; `object?` is 0031 AOT follow-up) |
| [2026-09-03-mcp-layer-identity-s5.md](completed/2026-09-03-mcp-layer-identity-s5.md) | 2026-09-03 (S5 landed; S1/S2 + SDK-free contracts are follow-on) |
| [2026-09-03-daemon-aot-spike.md](completed/2026-09-03-daemon-aot-spike.md) | 2026-09-03 (rolled back — [0032](../decisions/0032-daemon-mewui-and-aot.md)) |
| [2026-08-31-mcp-sdk-2-2-host-wire.md](completed/2026-08-31-mcp-sdk-2-2-host-wire.md) | 2026-08-31 |
| [2026-08-22-testing-core-open-closed.md](completed/2026-08-22-testing-core-open-closed.md) | 2026-08-22 ([0024](../decisions/0024-testing-core-open-closed-providers.md)) |
| [2026-08-17-p2-testing-kernel-extraction.md](completed/2026-08-17-p2-testing-kernel-extraction.md) | 2026-08-17 ([0021](../decisions/0021-testing-kernel-and-provider-owned-framework-runtime.md)) |
| [2026-08-17-p1-framework-neutral-testing-core.md](completed/2026-08-17-p1-framework-neutral-testing-core.md) | 2026-08-17 |
| [2026-08-02-mrtr-implementation.md](completed/2026-08-02-mrtr-implementation.md) | 2026-08-31 (G1 done; elicitation/progress not product — [0027](../decisions/0027-mcp-product-surface.md)) |
| [2026-08-02-host-mcp-spec-engine.md](completed/2026-08-02-host-mcp-spec-engine.md) | 2026-08-02 (0012; 0027 later withdrew SDK-strip) |
| [2026-08-15-nunit-visual-studio-debug.md](completed/2026-08-15-nunit-visual-studio-debug.md) | 2026-08-27 |
| [2026-08-12-nunit-native-runtime-mtp.md](completed/2026-08-12-nunit-native-runtime-mtp.md) | 2026-08-27 (superseded leftover gates withdrawn) |
| [2026-08-10-nunit-host-testing.md](completed/2026-08-10-nunit-host-testing.md) | 2026-08-12 (superseded; archived 2026-08-27) |
| [2026-08-18-nunit-boundary-cleanup.md](completed/2026-08-18-nunit-boundary-cleanup.md) | 2026-08-18 |
| [2026-08-18-assembly-isolation-kernel.md](completed/2026-08-18-assembly-isolation-kernel.md) | 2026-08-18 |
| [2026-08-18-nunit-mtp-only.md](completed/2026-08-18-nunit-mtp-only.md) | 2026-08-18 |
| [2026-08-15-host-identity-ui-free-infrastructure.md](completed/2026-08-15-host-identity-ui-free-infrastructure.md) | 2026-08-17 |
| [2026-08-06-pixi-skip-if-listed.md](completed/2026-08-06-pixi-skip-if-listed.md) | 2026-08-06 |
| [2026-07-25-mcp-call-observability.md](completed/2026-07-25-mcp-call-observability.md) | 2026-07-25 |

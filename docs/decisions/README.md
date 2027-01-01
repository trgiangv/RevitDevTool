# Decisions

Lasting product, architecture, host-boundary, and validation choices that future
work must inherit. Task-local choices stay in `docs/plans/active/`.

Use `docs/templates/decision.md` for new entries. Index every accepted decision
here.

## How agents should read this index

- **Accepted** = inherit this policy. **Superseded** = stub; follow the pointer,
  do not reconstruct the old rule. **Proposed** = not shipped; do not treat as
  current behavior.
- Living maps live in `docs/architecture/` and `docs/product/`. Decisions hold
  the *choice*, not the module inventory.
- The index below gives each status. When two decisions meet, the newer one says what it replaces.

## Index

| ID | Title | Status |
|----|-------|--------|
| [0001](0001-repo-owned-ai-harness.md) | Repo-owned AI harness | Accepted |
| [0002](0002-host-agnostic-platform.md) | Host-agnostic platform direction | Accepted |
| [0003](0003-architecture-docs-authority.md) | Layered documentation authority | Accepted |
| [0004](0004-hook-first-compile-harness.md) | Hook-first compile verify | Superseded; compile with the `build` skill |
| [0005](0005-gitnexus-indexing-limitation.md) | GitNexus indexing limitation | Accepted |
| [0006](0006-mcp-multi-host-readiness.md) | MCP multi-host readiness | Accepted |
| [0007](0007-revit-core-and-visualization-boundaries.md) | Revit.Core and visualization boundaries | Accepted |
| [0008](0008-document-bridge-startup-dialogs.md) | Document bridge and startup dialogs | Accepted |
| [0009](0009-multi-host-pytest-client.md) | Multi-host pytest client | Accepted |
| [0010](0010-daemon-sole-mcp-host.md) | Daemon is sole MCP host | Accepted |
| [0011](0011-hybrid-repository-harness-layout.md) | Agent files and docs layout | Accepted — amended 2026-12-26 |
| [0012](0012-host-mcp-spec-engine.md) | Host MCP spec engine (no SDK session on host pipe) | Partially superseded by 0027 |
| [0014](0014-pep723-skip-if-listed-search-first.md) | Skip-if-listed + search-first (Pixi/Pip) | Accepted |
| [0015](0015-nunit-host-testing-standard-integration.md) | NUnit host testing through standard .NET test integrations | Partially superseded by 0016 |
| [0016](0016-nunit-native-runtime-and-mtp-first-integration.md) | Native NUnit runtime with MTP-first integration | Accepted |
| [0017](0017-nunit-host-test-output-routing.md) | In-host test output routing (pane vs IDE) | Accepted |
| [0018](0018-host-identity-and-out-of-process-infrastructure.md) | Host identity and out-of-process infrastructure | Accepted |
| [0019](0019-ilrepack-and-polyfill-isolated-alc.md) | ILRepack and Polyfill on isolated load contexts | Accepted |
| [0020](0020-framework-neutral-mtp-host-testing.md) | Framework-neutral MTP host testing | Proposed |
| [0021](0021-testing-kernel-and-provider-owned-framework-runtime.md) | Testing kernel and provider-owned framework runtime | Accepted; runtime in the add-in replaced by 0060 |
| [0022](0022-nunit-mtp-only-testing-stack.md) | NUnit MTP-only testing stack | Accepted |
| [0023](0023-shared-assembly-isolation-kernel.md) | Shared assembly isolation kernel | Accepted |
| [0024](0024-testing-core-open-closed-providers.md) | Testing core open-closed for providers | Accepted |
| [0025](0025-runner-owned-visual-studio-host-attach.md) | Runner-owned Visual Studio host attach | Accepted |
| [0026](0026-ironpython-unittest-script-execution.md) | One IronPython unittest flow, dialect 2.7 and 3.4 | Accepted |
| [0027](0027-mcp-product-surface.md) | MCP product surface — Daemon envelope, not full protocol | Accepted |
| [0030](0030-host-owned-cpython-and-package-managers.md) | Host-owned CPython — uv sidecar vs Pixi-owned interpreter | Accepted — Python runtime |
| [0031](0031-daemon-json-source-gen.md) | Daemon JSON is source-generated | Accepted |
| [0032](0032-daemon-mewui-and-aot.md) | Daemon desktop is HandyControl WPF; Native AOT is dropped | Superseded by 0083 |
| [0033](0033-ironpython-pydevd-debugger.md) | IronPython debug via vendored PyDev.Debugger 2.8.0 | Accepted |
| [0034](0034-execution-mstest-sdk-scoped-tests.md) | Execution tests: scoped MSTest.Sdk + first-party coverage | Accepted |
| [0035](0035-mstest-sdk-repo-tests.md) | In-repo tests: MSTest.Sdk 4.4.1 + first-party coverage | Accepted |
| [0036](0036-revit-monitor-link-element-tokens.md) | Revit link tokens, Element Finder, `RevitDevTool.Tools` | Accepted |
| [0037](0037-handycontrol-replaces-mahapps.md) | HandyControl compiles into loose `DevTools.UI`; WPF stays out of ILRepack | Accepted |
| [0038](0038-mstest-host-provider.md) | MSTest in-host provider on the existing testing kernel | Accepted; pin replaced by 0060 |
| [0039](0039-mcp-flow-audit-sdk-reuse-and-vocabulary.md) | MCP flow audit — SDK reuse, search contract v2, vocabulary | Accepted |
| [0040](0040-bm25f-search-and-hit-annotations.md) | `code_mode` search: schema-aware BM25F and relevance policy | Accepted — amended 2026-10-22 |
| [0041](0041-code-mode-result-artifact.md) | Large `code_mode` text is saved and the return includes its path | Accepted |
| [0042](0042-mtp-2-5-removable-test-workarounds.md) | MTP 2.5 test workarounds; public MSTest cancel | Accepted; pins replaced by 0060 |
| [0043](0043-ipc-shared-infrastructure-separate-protocols.md) | Shared `DevTools.Ipc`; test pipe, MCP pipe, daemon control pipe | Accepted — landed 2026-10-13 |
| [0044](0044-hybrid-tool-retrieval.md) | Evaluate hybrid retrieval only if lexical baseline misses labeled tasks | Proposed |
| [0045](0045-sentry-telemetry-operations-and-internal-errors.md) | Sentry telemetry: operations, sessions, internal errors only | Accepted — landed 2026-10-24 |
| [0046](0046-per-year-release-payloads-and-update-manifest.md) | Per-year release payloads and update manifest | Proposed; payload unit replaced by 0061 |
| [0047](0047-velopack-setup-and-host-picker.md) | Velopack Setup plus a first-run host picker replaces Inno Setup | Proposed |
| [0048](0048-daemon-hosted-update-engine.md) | Update engine in `DevTools.Update`, hosted by the Daemon | Proposed |
| [0049](0049-lock-aware-per-year-apply.md) | Lock-aware per-year apply, mixed versions, rollback | Proposed |
| [0050](0050-update-policy-and-toast-notifications.md) | Update modes and Windows toast notifications | Proposed |
| [0051](0051-update-integrity-and-trust.md) | Update integrity and trust | Proposed |
| [0052](0052-updater-self-update.md) | Updater self-update through Velopack, plus crash-on-start rollback | Proposed |
| [0053](0053-velopack-for-daemon-distribution.md) | Velopack owns Daemon install and self-update; year folders stay custom | Proposed |
| [0054](0054-release-automation-channels-and-4-0-cutover.md) | Release automation, channels, and the 4.0.0 cutover | Superseded by 0059 |
| [0055](0055-product-version-wire-contracts-and-satellite-compatibility.md) | Product version, wire contract ranges, and satellite (NuGet, pytest, gateway) compatibility | Accepted; §5–§7 replaced by 0059 |
| [0056](0056-mcp-run-command.md) | MCP `run_command` runs a built entry point by exact path and name | Accepted — landed 2026-11-03; partly superseded by 0057 |
| [0057](0057-command-execution-shared-by-panel-and-mcp.md) | Command Execution has one owner, shared by the panel and `run_command` | Accepted |
| [0058](0058-mcp-toolsets-shared-by-panel-and-add-tools.md) | MCP toolsets have one owner, shared by the registry panel and `add_tools` | Accepted |
| [0059](0059-independent-product-releases-and-one-gate-ci.md) | Four independently released products (daemon, addin, nettest, pytest), signed channel index, version grammar, prerelease flow, one-gate CI | Accepted |
| [0060](0060-framework-runtime-shims-ship-with-nettest.md) | Framework runtimes ship with nettest; the user's framework needs the same major and no lower than the baseline; add-in and adapter meet only through the `testing.runtime` range | Accepted; framework version rule removed by 0082 |
| [0061](0061-one-bundle-per-host.md) | One bundle per host; the payload is one platform at one host version | Accepted |
| [0082](0082-test-engine-core-contract-and-dotnet-run.md) | Test engine: the only framework contract is what our runtime uses (no older than the runtime was built against; any newer version); `dotnet run` is the one command; one-pass generations; cancel and session fixes | Accepted |
| [0083](0083-daemon-and-mcp-stdio-native-aot.md) | Daemon and MCP stdio ship as two Native AOT executables on net10; code_mode on Jint; Avalonia UI | Accepted |
| [0084](0084-net8-binds-init-setters-with-cecil.md) | net8 uses current packages; Mono.Cecil repairs init setter calls after ILRepack; `compile addin` refuses calls that do not bind | Accepted |
| [0085](0085-mcp-server-ships-agent-skills.md) | The MCP server ships agent skills (`io.modelcontextprotocol/skills`), embedded in the engine; amends 0027 | Proposed |
| [0094](0094-an-await-gives-the-host-thread-back.md) | Every unfinished `await` in a TUnit or MSTest test gives the host its thread back; a start with the test pipe only | Proposed |
| [0096](0096-platform-code-limits-only-tighten.md) | Every project in `source/` is checked for shape and silent catches; known violations only shrink | Accepted |

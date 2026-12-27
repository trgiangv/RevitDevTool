# 0011 Hybrid Repository-Harness Docs Layout

Date: 2026-07-23

## Status

Accepted, amended 2026-12-26 (below replaces the process files of the original decision)

## Context

`repository-harness` core expects a small `AGENTS.md`, `docs/WORKFLOW.md`,
`docs/product/`, `docs/plans/`, and `docs/decisions/`. RevitDevTool already had
deep module docs and agent digests that must remain continuously updated.

## Decision

Adopt a hybrid layout:

- Harness process surfaces: `AGENTS.md` (HARNESS block), `WORKFLOW.md`,
  `product/`, `plans/`, `decisions/`, `templates/`.
- Module architecture moves under `docs/architecture/<Module>/`.
- `docs/agents/` remains the domain task router and digests.
- `docs/ARCHITECTURE.md` and `docs/README.md` are thin maps, not encyclopedias.
- Completion updates only the matching documentation layer.

## Consequences

Positive: compatible with harness updates while preserving domain memory.

Tradeoffs: path churn for existing links; authors must learn the layer map.

## Amendment (2026-12-26)

Context: the process files repeated each other. `AGENTS.md`, `docs/WORKFLOW.md`, and
`docs/agents/index.md` all routed tasks; build commands stood in several files; no file said
what an agent may do without asking; and stale paths went unnoticed. Current guidance for
agent files is a short entry file with traps and authority, procedures in skills that load on
demand, and completion criteria instead of prescribed steps.

Decision:

- `AGENTS.md` holds what an agent cannot read from the code: purpose, traps, authority, the
  completion standard, and one routing table.
- Procedures live in `.agents/skills/`. `docs/agents/` keeps only facts to look up.
- A command or rule stands in one file. Build, test, deploy, and pack commands stand in the
  `build` skill.
- `docs/WORKFLOW.md`, `docs/agents/index.md`, the `platform-change` skill, and the
  `.harness-core/` template copy are removed. The live MCP checklist is the `mcp-live-test` skill.
- `DocPathTests` in `tests/Build.Tests` fails when these files name a path that does not exist.

The rest of the layout (`product/`, `architecture/`, `plans/`, `decisions/`, `templates/`) stays.

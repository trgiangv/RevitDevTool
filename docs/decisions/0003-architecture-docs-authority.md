# 0003 Layered Documentation Authority

Date: 2026-05-29

## Status

Accepted (updated 2026-07-23 for hybrid harness layout)

## Context

Agents and humans need durable architecture truth without duplicating every
detail in `AGENTS.md`.

## Decision

- `docs/product/` holds current behavior contracts.
- `docs/architecture/<Module>/` holds durable module design.
- `docs/agents/` holds facts agents look up; procedures are skills (0011, amended 2026-12-26).
- `docs/decisions/` holds lasting choices independent of a plan.
- Skills hold procedures under `.agents/skills/`; the `build` skill owns compile and test proof.
- Update only the matching layer when truth changes; link instead of copying.

## Consequences

Positive: progressive disclosure and continuous docs without rewriting AGENTS.

Tradeoffs: authors must choose the correct layer.

# Execution Plan: MCP Server Ships Agent Skills (0085)

Date: 2026-12-26

## Status

Active

## Outcome

A client that supports MCP Skills lists `revit-automation`, `autocad-automation`, and `addin-development` from
`DevTools.Mcp` and from the gateway, loads them, and their files pass its digest check. Clients
without skill support see the same tools as before. The prompts, cheat sheets, and `revit://version` are gone.

## Context

- Decision: [0085](../../decisions/0085-mcp-server-ships-agent-skills.md), amends
  [0027](../../decisions/0027-mcp-product-surface.md).
- Specification: [Skills extension](https://github.com/modelcontextprotocol/ext-skills/blob/main/specification/beta/skills.mdx).
- Code: `McpServicesExtensions.AddMcp`, `McpEngine.Options()`; AOT rules in
  [code-rules.md](../../agents/code-rules.md#native-aot).

## Scope

In scope:

- The package, the loader, three skills, tests, docs, changelog.
- Removing the prompts, the cheat sheets, and `revit://version`.
- Repository skills: `live-host` replaces `mcp-live-test` and `revit-developer`, and points at the shipped
  skills; `diagnose-host` replaces `docs/agents/verification.md`.

Out of scope:

- MCP Apps, skills from host toolsets, `resources/directory/read`.
- Gateway changes.

## Approach

1. **Package and loader.** Add `ModelContextProtocol.Extensions.Skills` at `$(McpVersion)`.
   Embed `Skills/**` with logical names `skills/<name>/<path>`. `McpServicesExtensions`
   builds the `McpServerSkillPackage` list from the embedded files and passes it to
   `WithSkillPackages`. Suppress `MCPEXP005` only in `DevTools.Mcp.Engine`.
2. **`revit-automation`.** Workflow: `list_hosts` or `launch_host`; read
   `revit://model/context`; `search` and `describe`; `invoke`; check with `view_screenshot` and
   `revit://model/warnings`; undo with `navigate_history`. Include the error tags and the
   `processId` rule for several hosts.
3. **`autocad-automation`.** The same shape with the AutoCAD resources. AutoCAD has no model
   context or warnings resource, so do not mention one.
4. **Docs.** `docs/product/mcp.md` (behavior), `docs/architecture/MCP/tools.md` (a Skills table),
   the status note in 0027, `docs/docs/mcp/MCP-Protocol.md` (user page),
   and the changelog. In `sdk-gap-matrix.md` add the Skills and Apps rows.
5. **Live check**, then set 0085 to Accepted.

## Risks And Recovery

- The skills package breaks on an SDK update: remove the one `WithSkillPackages` call and the
  package; tools do not depend on it.
- A skill names a tool or URI that was renamed: the live check follows each skill once per host.
- Line endings differ between checkouts: harmless, because digests are computed from the
  embedded bytes at start.

## Progress

- [x] Spike: list, digest check, and Native AOT with package 2.5.0.
- [x] ADR 0085 and this plan.
- [x] Step 1: package and loader, with tests.
- [x] Step 2: `revit-automation`.
- [x] Step 3: `autocad-automation`, and `addin-development`.
- [x] Step 4: docs, and the repository skills.
- [ ] Step 5: live check, 0085 Accepted.

## Decisions

- 2026-12-27: the prompts and cheat sheets are removed, because logs show almost no use and they had errors
  (0085). The skills hold what was unique in them.

## Validation

- Focused proof: `SkillTests` in `DevTools.Mcp.Tests` lists the skills and reads
  every listed file with `ReadSkillResourceAsync`, which checks size and digest, and checks the links.
- End-to-end proof: `StdioExeTests` lists them on the published AOT exe; `aot.known.txt` gets
  no new line.
- Live: Claude Code loads each skill over stdio and completes one read and one undone edit in
  Revit and AutoCAD. One client reads a skill through the gateway.
- Repository-required checks: build skill, `scripts/format-lint.ps1` once at the end.

## Result

Complete after implementation.

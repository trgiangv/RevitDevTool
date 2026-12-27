# 0085 The MCP Server Ships Agent Skills

Date: 2026-12-26

## Status

Proposed. Amends [0027](0027-mcp-product-surface.md): the fixed external surface gains skills.
[Plan](../plans/active/2026-12-26-mcp-skills.md).

## Context

- An agent needs a workflow to use `code_mode` well: find the host, read the model state,
  search, run, check, undo. Today that workflow is in `.agents/skills/revit-developer`, which
  only people who work in this repository have. A user who installs the product gets tool
  descriptions and two prompts.
- The MCP Skills extension (`io.modelcontextprotocol/skills`, SEP-2640) lets a server publish
  Agent Skills. `skills/list` and `skills/get` return the frontmatter and a file list with
  SHA-256 digests; the files are read with `resources/read`. The client loads a skill only
  when the task needs it.
- The specification is Beta. The C# package `ModelContextProtocol.Extensions.Skills` is
  experimental (`MCPEXP005`).
- Client support on 2026-12-26, from the
  [official matrix](https://modelcontextprotocol.io/extensions/client-matrix): Claude web,
  Claude Code, and VS Code yes; ChatGPT partial; Cursor and Claude Desktop not listed.
- Spike on 2026-12-26 with package 2.5.0 on net10: options built the way
  `McpEngine.Options()` builds them advertise the extension, list a skill from embedded files,
  and pass the client's digest check. The Native AOT build gives the same output with no
  trim or AOT warning.

## Decision

1. **The engine publishes a fixed set of skills**, the same over stdio and the gateway:
   `revit-automation` and `autocad-automation`. `AddMcp` registers them.
2. **Skill files live in `source/DevTools.Mcp.Engine/Skills/<name>/` and are embedded** in the
   assembly. `DevTools.Mcp` stays one file, and a skill always matches the tools of its build.
3. **A skill holds the workflow and points at live sources for the rest.** Entry patterns stay
   in the tool descriptions and API samples in the host cheat sheets, which the skill reads
   through `code_mode`. Nothing is copied.
4. **A skill needs only this server.** It does not depend on another MCP server and does not
   name one AI client.
5. **Tool descriptions and prompts stay complete without the skills**, because several clients
   do not load them. `revit_code` and `acad_code` stay until Cursor and Claude Desktop
   support skills.
6. **Host toolsets do not publish skills.** Skills from `add_tools` would change with the
   running hosts, and the external surface is fixed.

## Alternatives Considered

1. **Tell users to copy a skill folder.** Rejected: a manual step for each client, and the copy
   does not follow Daemon updates.
2. **Server `instructions`.** Rejected: clients load them in every session, needed or not.
3. **Serve skills from a folder beside the exe.** Rejected: `DevTools.Mcp` is one file, and an
   edited folder can disagree with the tools.
4. **MCP Apps (`io.modelcontextprotocol/ui`) in the same change.** Not now. A client binds a UI
   to a tool in `tools/list`, and host tools are not there, so each UI needs its own engine
   tool. Claude Code does not show them. Open a separate decision when one screen is worth
   it. `WithMcpApps()` registers through `IPostConfigureOptions`, which `McpEngine` does not
   run, so that work must also change `McpEngine.Options()`.

## Consequences

Positive:

- A supported client gets the workflow with the install, at the version of the server.
- No gateway change: the gateway already forwards methods it does not know to a live machine.

Tradeoffs:

- The package is experimental, so an SDK update may break its API. The use stays inside `AddMcp`
  and one loader type.
- The skill files also appear in `resources/list`.
- With several machines on different Daemon versions, the gateway can answer the list from one
  and a file read from another. The digest check then fails and the client must list again.
- Clients may ask the user to approve a skill, and ask again after an update changes it.

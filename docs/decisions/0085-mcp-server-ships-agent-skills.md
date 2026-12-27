# 0085 The MCP Server Ships Agent Skills

Date: 2026-12-26

## Status

Proposed. Amends [0027](0027-mcp-product-surface.md): the fixed external surface gains skills and loses prompts.
[Plan](../plans/active/2026-12-26-mcp-skills.md).

## Context

- An agent needs a workflow to use `code_mode` well: find the host, read the model state,
  search, run, check, undo. Until now that workflow was in a repository skill, which
  only people who work in this repository have. A user who installed the product got tool
  descriptions, two prompts, and cheat sheet resources.
- The prompts and cheat sheets did not work as guidance. In the logs of the development machine the
  prompts were used 0 times, and cheat sheets were named in 57 of 2,749 code calls, almost all in one month.
  They also had errors: `revit://version` recommended unit types that Revit 2022 removed, the
  AutoCAD Python sheet used an undefined name, and the prompts asked for code only, against the run loop.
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
   `revit-automation`, `autocad-automation` (with Civil 3D and Plant 3D), and `addin-development`
   (the user's own add-ins, scripts, toolsets, tests, logs, and crashes). One skill per job. `AddMcp`
   registers them.
2. **Skill files live in `source/DevTools.Mcp.Engine/Skills/<name>/` and are embedded** in the
   assembly. `DevTools.Mcp` stays one file, and a skill always matches the tools of its build.
3. **A skill holds the workflow and points at live sources for the rest.** Entry patterns stay
   in the tool descriptions and model state in `revit://model/context`. `SKILL.md` has the loop, the tools, and the errors;
   details are one level down in `references/`.
4. **A skill needs only this server.** It does not depend on another MCP server and does not
   name one AI client.
5. **Tool descriptions stay complete without the skills**, because several clients do not load them.
   The prompts `revit_code` and `acad_code`, the four cheat sheets, and `revit://version` are removed. What
   was unique in them is in the skills, and the host version is in `revit://model/context`.
6. **Host toolsets do not publish skills.** Skills from `add_tools` would change with the
   running hosts, and the external surface is fixed.

## Alternatives Considered

1. **Tell users to copy a skill folder.** Rejected: a manual step for each client, and the copy
   does not follow Daemon updates.
2. **Server `instructions`.** Rejected: clients load them in every session, needed or not.
3. **Serve skills from a folder beside the exe.** Rejected: `DevTools.Mcp` is one file, and an
   edited folder can disagree with the tools.
4. **Keep the prompts for clients without skills.** Rejected: nobody used them, and they repeated the tool
   descriptions.
5. **MCP Apps (`io.modelcontextprotocol/ui`) in the same change.** Not now. A client binds a UI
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
  and one loader method.
- The skill files also appear in `resources/list`.
- With several machines on different Daemon versions, the gateway can answer the list from one
  and a file read from another. The digest check then fails and the client must list again.
- Clients may ask the user to approve a skill, and ask again after an update changes it.

---
name: live-host
description: Drive a live Revit, AutoCAD, Civil 3D, or Plant 3D through the RevitDevTool MCP server, to run host API code, try out a change, or prove the MCP stack end to end. Use when a task needs a running host, when an MCP tool, the host pipe, or toolset loading changed, or to look up Revit API members.
---

# Live host

How to work in a host (run code, open documents, undo, screenshots, `run_command`, `add_tools`) is in
the skills that the product ships. Read the one for the host, and keep it correct: it is what users get.

| Task | Read |
|------|------|
| Revit | `source/DevTools.Mcp.Engine/Skills/revit-automation/SKILL.md` |
| AutoCAD, Civil 3D, Plant 3D | `source/DevTools.Mcp.Engine/Skills/autocad-automation/SKILL.md` |
| Add-in commands, toolsets | `source/DevTools.Mcp.Engine/Skills/addin-development/SKILL.md` |
| Revit API members and version changes | [references/api-docs.md](references/api-docs.md) |
| Prove a change to the MCP stack | [Test the MCP stack](#test-the-mcp-stack) |
| The host crashed, hangs, or does not connect | `diagnose-host` skill |

This page adds only what is special to this repository.

## Rules here

- Start hosts with `launch_host`. A host started directly waits on the add-in security dialog.
- Before you deploy or close, check with `list_hosts` for a host that you did not start. It may be the
  user's, or another session's.
- Use the installed sample models: [references/sample-files.md](references/sample-files.md). Undo your edits, and
  close without saving.
- A running host has the add-in that was deployed when it started. After a code change, deploy and start it again.

## Deploy the code under test

| Changed | Command |
|---------|---------|
| Host code, in-host tools | `scripts/build-host.ps1 -HostApp Revit -Year 2026` |
| `DevTools.Mcp`, `DevTools.Mcp.Engine`, `DevTools.Ipc` | `dotnet publish source/DevTools.Mcp -c Release -r win-x64 -p:DeployMcp=true` |
| `DevTools.Daemon*`, or the engine as the gateway uses it | `dotnet publish source/DevTools.Daemon -c Release -p:DeployDaemon=true` |

A deploy of `DevTools.Mcp` ends the stdio connection. The user reconnects the server in the client.
To test the engine without that, run the published exe from its output folder with a second client.

## Test the MCP stack

The contract is `docs/product/mcp.md`. Run the scenarios your change can reach, and all of them before a release of
`daemon` or `addin`. Steps and expected results: [references/scenarios.md](references/scenarios.md).

| You changed | Scenarios |
|-------------|-----------|
| `code_mode`, catalog search, results | 1, 4 |
| `launch_host`, `list_hosts`, sessions, pipe | 1, 7 |
| C# or Python execution, packages | 1, 5, 8 |
| Undo or screenshots | 2, 3 |
| .NET or Python toolset loading | 6, 9, 10, 12 |
| `run_command`, Command Execution tree | 11 |
| Skills | 13 |

Toolset registration for 6, 9, and 10: [references/toolsets.md](references/toolsets.md). Latency targets:
[references/measuring.md](references/measuring.md).

A run is done when every chosen scenario shows its expected result, model edits are undone, and the
report names the host, the year, and the scenarios you did not run.

| Symptom | Cause and fix |
|---------|---------------|
| Build fails on locked DLLs | A host of that year runs. `scripts/build-host.ps1 -HostApp <app> -Year <year>` closes it first |
| `list_hosts` is empty after a deploy | The add-in failed at startup: `diagnose-host` skill |
| The client shows other tools than the four engine tools | Its tool list is stale. Reconnect the server |

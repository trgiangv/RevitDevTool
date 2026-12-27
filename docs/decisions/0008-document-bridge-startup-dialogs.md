# 0008 Document Bridge And Startup Dialogs

Date: 2026-05-31

## Status

Accepted. Dialog-catalog half is **superseded by
[0018](0018-host-identity-and-out-of-process-infrastructure.md)** (per-host
specs). The shared `IDocumentBridge` half was replaced on 2026-12-27: each host
owns its `open_document` and `close_document`.

## Context

Opening documents and dismissing startup dialogs needed a shared abstraction
across Revit and AutoCAD.

## Decision

- `open_document` and `close_document` are in-host tools that each host project
  implements (`DevTools.Mcp.Revit`, `DevTools.Mcp.Acad`), like `navigate_history`
  and `view_screenshot`. The names and the reply (`DocumentOperationResult`) are
  the same on every host; the arguments and the description are the host's own.
  The first version shared one tool over an `IDocumentBridge`. Worksets and cloud
  paths exist only in Revit, so the shared contract carried arguments that
  AutoCAD had to refuse.
- `StartupDialogResolver` is a generic poller. Dialog catalogs are per-host
  (`RevitStartupDialogSpec` / `AcadStartupDialogSpec`). The merged
  Autodesk keyword bag in this ADR is **superseded by
  [0018](0018-host-identity-and-out-of-process-infrastructure.md)**.

## Consequences

Positive: `launch_host` calls `open_document` by name on any host, and each host
shows only arguments that it supports.

Tradeoffs: keyword lists must be curated carefully per host dialog churn.

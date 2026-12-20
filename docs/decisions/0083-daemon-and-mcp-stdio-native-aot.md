# 0083 Daemon and MCP Stdio Ship as Two Native AOT Executables on net10

Date: 2026-12-20

## Status

Accepted. Supersedes [0032](0032-daemon-mewui-and-aot.md).
[Plan](../plans/active/2026-12-20-daemon-native-aot.md).

## Context

- `DevTools.Daemon` today is one framework-dependent JIT exe: WPF tray and
  dashboard, gateway tunnel, control pipe, auth, update, and the `--stdio` MCP
  server. Every MCP client spawns a full Daemon process for stdio, and the
  machine needs an installed .NET 10 runtime.
- 0032 dropped Native AOT because of three blockers: ACadSharp, the collectible
  load context of catalog discovery, and MCP SDK reflection. Spikes on
  2026-12-19 cleared each one: ACadSharp reads DWG under AOT, catalog discovery
  stays in the host add-ins, and `McpClientPassthrough` runs with
  `[DynamicDependency]`. Jint runs code_mode scripts under AOT. Re-run on net10
  and MCP SDK 2.4.1 (2026-12-20): all five spikes pass under `PublishAot`; the
  HandyControl fork pins Avalonia 11.3.6 and needs a port (about 15 files) to
  build on Avalonia 12.
- System.Text.Json 11 has no net8 asset and breaks the net8 add-in at load
  (243 `MissingMethodException`, measured 2026-12-20). The repository stays on
  Microsoft 10.0.x and MCP SDK 2.4.1, so the exes target net10 as well.

## Decision

### 1. Two executables

| Exe | Job | Lifetime |
|-----|-----|----------|
| `DevTools.Daemon` | Tray, Avalonia admin UI, gateway tunnel, control pipe, auth, update, module install | One instance per user, always running |
| `DevTools.Mcp` | MCP over stdio for local clients; talks to host pipes directly | One process per client session |

- The Daemon is one process. Core services sit in their own project; the UI
  only calls them. The main window is created when opened and released when
  closed.
- `DevTools.Mcp` takes no arguments. Client registration points at it. The
  Daemon has no `--stdio` mode.
- Both paths share `DevTools.Mcp.Engine`: host discovery, routing, tools/list,
  tools/call, resources, and code_mode.

### 2. True Native AOT on net10

- Both exes publish with `PublishAot=true`: native code from ILCompiler, no IL,
  no JIT, no runtime folder. Self-contained or single-file JIT publish does not
  count.
- Target framework `net10.0-windows`. Libraries they reference keep their
  existing target frameworks and must build with zero trim and AOT warnings
  (IL2xxx, IL3xxx), enforced as errors on the new projects.
- Warnings that come from a third-party assembly at AOT publish (Jint,
  ACadSharp) are listed per assembly and warning code in a
  known list. Each line names a test that shows the AOT binary behaves like JIT
  for that assembly. A new line needs the owner's OK. Our own code stays at zero.
- `DevTools.Daemon` ships its Avalonia native libraries (Skia, HarfBuzz, ANGLE)
  beside the exe. `DevTools.Mcp` is one file.

### 3. code_mode runs JavaScript on Jint

- Scripts call only `search`, `describe`, `invoke`, and `read`. Functions reach
  JS through `ClrFunction`; `AllowClr` stays off. Time, statement, memory, and
  recursion limits apply.
- C# code_mode and Roslyn leave the Daemon. No compatibility path.

### 4. What stays out of the AOT exes

- Catalog discovery and `DevTools.AssemblyIsolation` stay in the host add-ins.
- File metadata reads DWG only; DXF needs rooted assemblies and is not read.

### 5. Update

- Before a Velopack apply, the Daemon sets the named event `DevToolsMcp_Stop` and waits up to 5 s for the `DevTools.Mcp` processes of the install folder to exit with code 0, then applies. MCP clients reconnect themselves. Velopack ends any process that is still left.

### 6. UI

- Avalonia 12 with the HandyControl fork. Minor controls (Pagination, PinBox,
  DashedBorder) follow Avalonia 12 conventions where the visual style matches.
- The Daemon drops WPF and its `DevTools.UI` reference. Host add-ins keep WPF.

## Alternatives Considered

1. **Keep framework-dependent JIT (0032).** Rejected: users need a .NET 10
   runtime and each MCP client pays a full Daemon start.
2. **Three processes (stdio, headless core, separate Desktop).** Rejected: the
   core and the UI always run together, so a control contract between them adds
   code without a runtime benefit.
3. **net11.** Rejected for now: nothing in net11 is needed, net10 is LTS and
   matches `global.json`. The exes are self-contained, so retargeting later is
   one property.
4. **Microsoft 11 with asset swapping for net8.** Rejected: it works only by
   overriding package assets per TFM and is unsupported by Microsoft on net8.

## Consequences

Positive:

- No runtime install; `DevTools.Mcp` starts in tens of milliseconds.
- One MCP engine for local and remote paths.
- The Daemon no longer loads Roslyn or WPF.

Tradeoffs:

- Every library in the AOT graph must stay free of trim and AOT warnings.
- C# code_mode scripts must be rewritten in JavaScript.
- DXF metadata is not read.
- The UI stack differs from the host add-ins (Avalonia versus WPF).

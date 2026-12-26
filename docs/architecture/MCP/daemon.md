# DevTools.Daemon

Standalone tray application on Avalonia 12 with the HandyControl Avalonia fork (`libs/HandyControl/src/Avalonia`), published as Native AOT. It composes the external MCP server, hosts authentication, and manages multi-machine gateway connectivity. The tray icon is an Avalonia `TrayIcon` with a `NativeMenu`. The main window is created when opened and released when closed; Quit exits.

## Capabilities

1. **Auto-starts** with Windows in the background (HKCU Run value `DevToolsDaemon` with `--background`, set by the installer and written again at each start)
2. **Single-instance tray** enforced by mutex `DevToolsDaemon_v1`; a second start without `--background` shows the window of the first process, then exits
3. **Owns authentication** — OIDC/PKCE flow via system browser, tokens stored with DPAPI
4. **Hosts the MCP engine** — Gateway mode (tray process) for remote AI clients. Local clients use [`DevTools.Mcp`](transport.md#stdio-mode), a separate exe that shares the engine
5. **Multi-machine aware** — registers with Gateway including device metadata and host_apps
6. **Exposes a control pipe** (`DevToolsDaemon_Control`) for host add-in communication (tray only)
7. **Main window** — Avalonia `Window` with the native title bar (Avalonia follows the light or dark theme), showing auth state, hosts, gateway status, updates, settings. Close releases it; the tray opens a new one.

## Startup Modes

| Args | Behavior |
|------|----------|
| _(none)_ | The user started the app. Desktop process that runs gateway + control pipe + UI and opens the main window. If the mutex is held, the running process shows its window. |
| `--background` | Windows start (Run value) or a host add-in (`DaemonClient`). Desktop process without a window. |
| `--show-updates` | Velopack starts the Daemon again after an update that the user started (Check for updates, Update, Restart now). Opens the Updates tab. A scheduled update starts it again with `--background`. |

A user start with no host selection opens the Updates tab. A `--background` start (login, host, or a scheduled update) never opens the window.
The tab shows two versions, the Daemon and the add-in, each against the release that the
signed `channels.json` names for the install's channel (stable or prerelease); the two
update separately ([0059](../../decisions/0059-independent-product-releases-and-one-gate-ci.md) §7).

`DevTools.Mcp` (stdio) and the Daemon are independent processes with no IPC between them, except one named event that stops the stdio processes before an update ([transport.md](transport.md#stdio-mode)). Each runs its own `HostSessions` loop: `DevTools.Mcp` always (`HostScanService`), the Daemon only while the tunnel is online (`TunnelSessions`). A signed-out Daemon opens no host session; the Connections tab still lists hosts from the pipe scan and shows Idle for a host without a session.

## Source Map

| Area | Path |
|------|------|
| Process entry, app, and host composition of the UI | `source/DevTools.Daemon/Program.cs`, `App.axaml`, `DesktopHost.cs` |
| Session (single instance, host start and stop), windows, theme | `source/DevTools.Daemon/Desktop/` (`DesktopSession`, `DesktopWindows`, `AppThemes`) |
| Views and tray menu | `source/DevTools.Daemon/Desktop/Views/` |
| View models | `source/DevTools.Daemon/Desktop/ViewModels/`, `Desktop/Updates/` |
| Tray and window icons | `source/DevTools.Daemon/Assets/`, exported from `docs/static/icons/DevTools-32-*.svg` (`*-Update.svg` is the red dot) |
| Host composition without UI, app constants, startup hooks (Velopack, `--select`) | `source/DevTools.Daemon.Core/AppHostBuilder.cs`, `AppConstants.cs`, `Update/DaemonStartup.cs` |
| Logging | `source/DevTools.Daemon.Core/Logging/` |
| Control pipe, single-instance, and Windows auto-start | `source/DevTools.Daemon.Core/Control/` |
| User settings model and persistence | `source/DevTools.Daemon.Core/Settings/` |
| Update notices (engine to tray) | `source/DevTools.Daemon.Core/Update/` |
| Authentication | `source/DevTools.Daemon.Core/Auth/` |
| WebSocket tunnel | `source/DevTools.Daemon.Core/Tunnel/` |
| Update engine, Velopack apply, and the MCP stop | `source/DevTools.Update/` |
| Stdio MCP exe (Native AOT) | `source/DevTools.Mcp/` |
| MCP engine: hosting, process discovery, tools, prompts, search, `code_mode` | `source/DevTools.Mcp.Engine/` |
Duende `OidcClient` owns PKCE, ID-token validation, and refresh. Local code is DPAPI `TokenStore`, `AuthBrowser`, and token revoke (`LogoutAsync` is a browser end-session, not revoke).

## Configuration

Config is the committed `appsettings.json`, embedded in `DevTools.Daemon.Core`. `Auth` and `Gateway` are public client values (issuer, client id, tunnel URL), not secrets.

| Layer | File | Purpose |
|-------|------|---------|
| App | `appsettings.json` (embedded) | Auth, Gateway, `Logging:File` |
| User prefs | `%APPDATA%/RevitDevTool/settings.json` | `User` section — `IOptionsMonitor<UserSettings>` load, `UserSettingsStore` write |
| File logs | `%APPDATA%/RevitDevTool/logs/` | Hourly ZLogger rolling (`Logging:File`); the Daemon and `DevTools.Mcp` share the folder, PID separates processes |

Auth, Gateway, Update, and the file log options bind through the configuration binding source generator (`EnableConfigurationBindingGenerator` in `DevTools.Daemon.Core`), so an options class uses `set`, not `init`; the generator skips `init` properties. User prefs are a separate JSON file with a `User` section so they overlay configuration without colliding with Auth/Gateway. `IConfiguration` is read-only; `UserSettingsStore.Update` writes the file and reloads the configuration root.

## Daemon control pipe

Host add-ins send commands on `DevToolsDaemon_Control` (tray mode only).
The message format is one JSON command line. The pipe has no reply.
Choice: [0043](../../decisions/0043-ipc-shared-infrastructure-separate-protocols.md).

| Method | Effect |
|--------|--------|
| `control/sign_in` | Starts Daemon sign-in. The result stays on the Daemon window. |

## Core and exe boundary

`DevTools.Daemon.Core` (net10.0-windows, trim and AOT analyzers on, no UI) holds everything of the Daemon that is not a window: auth, tunnel, control pipe, single-instance guard, auto-start registration, file logging, user settings, update notices, the Velopack hooks and `--select`, and `AppHostBuilder`. `AppHostBuilder.CreateDaemonBuilder()` returns the `HostApplicationBuilder` with every service; the exe adds its view models, windows, and tray on top (`DesktopHost.Create()`) and builds. Neither project references WPF or `DevTools.UI`.

## Process cost

Both exes publish with `OptimizationPreference=Speed`. The only log provider is the ZLogger rolling file; `FileLogging.Configure` clears the Console, Debug, and EventLog providers that the Generic Host adds. `DevTools.Mcp` builds its host with `Host.CreateEmptyApplicationBuilder`.

`InFlightCalls` counts `tools/call` requests. Ten seconds after the last call ends, it runs one compacting gen-2 collection, so a burst of large `code_mode` results does not stay in the working set. It never collects while a call runs, and the stdio stop waits on the same count.

## UI

The exe (`PublishAot`, `EnableNativeAot`) uses Avalonia 12 and the HandyControl Avalonia fork by `ProjectReference`; package versions come from `Directory.Packages.props`. Rendering is software (`Win32RenderingMode.Software`) so the graphics driver never loads. XAML uses compiled bindings only (`AvaloniaUseCompiledBindingsByDefault`, `x:DataType` on every view). Controls keep the HandyControl stock themes (`ButtonDefault`, `ProgressButtonPrimary`, `BadgeWarning`, `LabelSuccess.Small`, and so on). The publish folder holds `DevTools.Daemon.exe` and the Avalonia native libraries `libSkiaSharp.dll`, `libHarfBuzzSharp.dll`, and `av_libglesv2.dll`; symbols are dropped. `-p:DeployDaemon=true` copies them to the bundle.

| Piece | Avalonia part |
|-------|---------------|
| Tray icon and menu | `TrayMenu`: `TrayIcon` + `NativeMenu` (Sign In, Sign Out, the update action, Check for updates, Quit); click opens the main window. While an update waits or needs an action, the icon has a red dot and the tooltip gives the reason (`Waiting for Revit 2026`, `Waiting for 2 hosts`), from `UpdateTray.Status`; else it is `DevTools Daemon` |
| Main window | `MainWindow`: tabs Account, Connections, Updates, Settings, each with an icon (geometries in `Desktop/Icons.axaml`); the Connections header shows the host count as an HC `Badge`, the Updates header a dot when an update is available; created by `DesktopWindows.ShowMain`, which resolves `ShellViewModel` and the tab view models in a new DI scope; closing the window disposes the scope. The tray (`TrayMenu`: `IAuthService`, `UpdateTray`) holds no window objects, and the avatar loads asynchronously in the window only |
| Update notices | `NoticeWindow`: a top-most, non-activating card in the bottom-right corner for 6 s (Avalonia has no tray balloon). Scheduled checks show the same notice once; a manual check or install shows it again. No card shows while the main window is active, or when a scheduled check installs a patch or a pre-release |
| Sign-in failure, startup error | `MessageWindow`: title, selectable text, OK |
| Theme | `AppThemes` sets `Application.RequestedThemeVariant` from the `AppTheme` setting (`Auto` follows Windows); window and tray icons follow the actual theme |
| Update apply | `UpdateTray.RunAction` runs `ApplyDaemonNow` on a worker thread, so the tray stays responsive during the MCP stop |

State shows as an HC `Label.Small` in a theme colour with one word (`Indicator` + `Tone`, `ToneThemeConverter`): Remote is Off, Connecting, Online, Error; a host row is Connected (a session exists) or Idle (the pipe is there, no session); the Updates status is Up to date, Checking, Available, Updating, Ready, Failed (an error detail is the tooltip). The Updates tab loads its data on a worker thread and shows a `LoadingLine` until the list is ready. Its rows have no selection; the checkbox is the only choice. The Connections rows are read-only and have no selection either. The Account tab shows the machine name that the tunnel sends to the gateway (`DeviceMetadata`).

AutomationIds (`AutomationProperties.AutomationId`) on the interactive controls and the texts that tests read: `MainWindow`, `MainTabs`, `AccountTab`, `ConnectionsTab`, `UpdatesTab`, `SettingsTab`, `SignInButton`, `DisplayNameText`, `EmailText`, `RemoteLabel`, `DeviceNameText`, `HostList`, `UpdateStatusLabel`, `UpdatesLoading`, `TargetList`, `TargetCheck`, `DaemonVersionText`, `AutoUpdateBox`, `PrereleaseBox`, `CheckUpdatesButton`, `InstallButton`, `ThemeBox`, `AutoStartBox`, `VersionText`, `MessageWindow`, `MessageText`, `MessageOkButton`, `NoticeWindow`, `NoticeTitleText`, `NoticeMessageText`. The tray menu is a Win32 menu and has no AutomationIds. View tests run on `Avalonia.Headless` (no screen, no input) and drive controls through automation peers (`tests/DevTools.Daemon.Tests/Desktop/`).

The AOT proof for Core is `tests/DevTools.Daemon.Core.AotProbe`, a tiny exe that composes the Core host headless, runs the control pipe, token store, settings, stop sequence, and startup commands, and prints the results. `CoreAotTests.Publish_warns_only_known` publishes it and fails on any warning outside `tests/DevTools.Mcp.Tests/aot.known.txt`; `CoreAotTests.Core_runs_like_jit` compares its output with the same code run on the JIT.

`DevTools.Mcp.Engine` (net10.0-windows, trim and AOT analyzers on) holds MCP server building, host discovery, sessions, catalogs, search, tools, prompts, and `code_mode`. `code_mode` runs JavaScript on Jint (`ScriptRunner`, `CodeModeGlobals`, limits in `CodeModeLimits`); Roslyn is not in the engine. It has no tray, tunnel, auth, control pipe, update, or settings UI code, so `DevTools.Mcp` and `DevTools.Daemon.Core` reuse it unchanged ([0083](../../decisions/0083-daemon-and-mcp-stdio-native-aot.md)). Engine tests live in `tests/DevTools.Mcp.Engine.Tests`, Core tests in `tests/DevTools.Daemon.Core.Tests`.

## Update stop

Before a Velopack apply, `DaemonUpdater` (`DevTools.Update`) runs `McpShutdown` ([0083](../../decisions/0083-daemon-and-mcp-stdio-native-aot.md) §5):

1. Open the named event `IpcConstants.McpShutdownEvent` (`DevToolsMcp_Shutdown`; `REVITDEVTOOL_MCP_SHUTDOWN_EVENT` overrides the name for tests) and set it. If no `DevTools.Mcp` process holds the event, nothing happens.
2. Each `DevTools.Mcp` process finishes its running tool calls (up to 3 s) and exits with code 0. MCP clients reconnect themselves.
3. Poll every 100 ms, up to 5 s, until no `DevTools.Mcp` process from the install folder runs.
4. Hand the update to Velopack (`WaitExitThenApplyUpdates` or `ApplyUpdatesAndRestart`). Velopack ends any process that is still left in the install root.

The scheduled path (`ApplyOnExit`) and the user path (`ApplyNow`) both run the stop. There is no wait for MCP clients and no "restart your MCP clients" notice.
## Built-in Tools

See [tools.md](tools.md) for the complete tool, resource, and prompt catalog.

## Usage

```bash
# Normal startup (tray icon, auto-connect gateway if authenticated)
DevTools.Daemon.exe

# Stdio MCP server — spawned by AI clients (Cursor, Claude Desktop), no arguments
DevTools.Mcp.exe
```

Policy: [0083](../../decisions/0083-daemon-and-mcp-stdio-native-aot.md). Both exes publish Native AOT. `DaemonAotTests` (`tests/DevTools.Daemon.Tests/Aot/`) publishes the Daemon, fails on any warning outside `tests/DevTools.Mcp.Tests/aot.known.txt`, and checks that the publish folder holds the exe and the three native libraries only.

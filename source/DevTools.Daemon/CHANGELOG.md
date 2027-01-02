# Changelog

## [4.0.0-beta.11]

### Changed

- The `addin-development` skill sets up .NET test projects with `RevitDevTool.TestAdapter` 0.6.0, which the add-in
  `4.0.0-beta.12` needs.
- Jint, which runs `code_mode` scripts, is updated to 4.20.1.

## [4.0.0-beta.10]

### Added

- The MCP server publishes agent skills to clients that support them: `revit-automation`, `autocad-automation`, and
  `addin-development`.
- The tray icon shows a red dot while an update waits or needs your action, and its tooltip says why, such as
  `Waiting for Revit 2026`.

### Changed

- `launch_host` opens Revit and Plant 3D models after the host connects, and returns when the model is open. If the model
  does not open, the call returns an error and the host keeps running.
- `launch_host` also takes a Revit `cloud://` path (with `hostApp` and `versionNumber`) and a Plant 3D `Project.xml` (with
  `hostApp`). Both need the add-in `4.0.0-beta.11` or later.
- A background update check shows each notice only once, and a patch or pre-release that it installs shows no card.
- The Updates tab says `Updating` during an install, and the progress bar has its own row.

### Removed

- The prompts `revit_code` and `acad_code`. The skills replace them.

### Fixed

- A start at login no longer opens the window to choose hosts.
- The notice card no longer shows while the main window is active, and it opens in its corner instead of moving there.
- A selected row no longer covers the progress and status in the Updates and Connections tabs.
- An update tries again when a file is in use for a moment, before it reports a failure.

## [4.0.0-beta.9]

### Added

- `DevTools.Mcp.exe`, a native MCP server for stdio clients, installed beside the Daemon. MCP clients start it with no
  arguments. It needs no .NET runtime.
- The Account tab shows the device name. The Connections tab shows the host count beside its title. The Updates tab
  shows a loading line while it checks for updates. The Settings tab has **Start at login**.

### Changed

- `DevTools.Daemon.exe` is a native (AOT) app with a new Avalonia window and tray, and uses much less memory. Update
  notices appear as a corner card instead of a Windows balloon.
- `code_mode` runs JavaScript instead of C#, with time, statement, memory, and recursion limits.
- `list_processes` is now `list_hosts`. It returns one `hosts` list with `hostApp`, `processId`, `version`, and
  `connected` for each host. `launch_host` no longer returns `bridgeConnected`.
- `launch_host` waits up to 10 minutes for the host to connect, instead of 2.
- The Daemon connects to hosts only while it is signed in and online. The Connections tab still lists every running
  host.
- Before an update is applied, the Daemon stops `DevTools.Mcp.exe` through the `DevToolsMcp_Shutdown` event
  (`REVITDEVTOOL_MCP_SHUTDOWN_EVENT` overrides the name).

### Removed

- `DevTools.Daemon.exe --stdio`.

### Upgrade

- Point your MCP client at `%LOCALAPPDATA%\RevitDevTool\current\DevTools.Mcp.exe` with no arguments.
- Add-in `4.0.0-beta.10` and later need this Daemon; the Updates tab installs it before the add-in.

## [4.0.0-beta.8]

### Changed

- Updates come from a signed `channels.json`. The Daemon and the add-in update separately, each from the channel the
  install is on (`stable` or `prerelease`).
- Daemon updates download a delta when the feed holds the installed version, otherwise the full package.
- The add-in update installs one zip per host and host version, so a busy Revit no longer holds back the AutoCAD
  update. `installation.json` moves to `%APPDATA%\RevitDevTool`.
- Developer diagnostics are no longer logged in the release build.

### Removed

- The GitHub release lookup. The updater reads only the signed channel.

### Upgrade

- RevitDevTool `4.0.0-beta.7` and earlier cannot read the new channel. Install this version once with
  `RevitDevTool-Setup.exe`; later versions arrive through the Updates tab.

## [4.0.0-beta.6]

### Added

- Each `tasks/*` request and its response or error is logged with the request id, task id, status, and error code.

## [4.0.0-beta.5]

### Added

- The Daemon window shows the product version (`DevTools 4.0.0-beta.5`).
- When the gateway rejects the Daemon, it stops reconnecting and shows "Not compatible with the gateway".

### Changed

- An update to a higher major waits while an add-in of that major is waiting for its host to close. Minor updates do
  not wait.

### Upgrade

- The MCP gateway rejects Daemons from before this release. Update the Daemon to reconnect the tunnel.

## [4.0.0-beta.4]

### Fixed

- Asset downloads retry after a network error, and wait when GitHub limits the request rate.

## [4.0.0-beta.3]

### Changed

- Starting the Daemon opens its window; a second start shows the window of the running Daemon. The Run value and the
  host add-ins start it in the background.
- After an update that you started, the Daemon opens on the Updates tab. A scheduled update restarts it in the
  background.

### Fixed

- The scheduled update check now runs.
- The staging folder is deleted after an update to a host selection.

## [4.0.0-beta.2]

### Fixed

- The Updates tab shows install progress on the Update button, detects Civil 3D and Plant 3D for the AutoCAD
  component, and uses the latest release of the chosen channel when none matches the Daemon version.

## [4.0.0-beta.1]

### Added

- `RevitDevTool-Setup.exe` replaces the Inno installer, and the Daemon has an Updates tab that updates the add-in by
  host and host version.
- `code_mode` replaces the MCP search and invoke tools.

### Changed

- The Daemon window moves from MewUI to HandyControl.
- The Daemon no longer lists machines.

### Fixed

- A sign-in already in progress is reused and reopens the browser.
- The tunnel uses a fresh token when it reconnects.
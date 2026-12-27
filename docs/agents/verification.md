# Logs

Where a running or crashed process writes its logs. Build and test commands are in the
`build` skill (`.agents/skills/build/SKILL.md`).

## Diagnostic logs

Reproduce the failure, then read the newest log for the process under test and
cite its path and the relevant lines.

| Process | Default folder | Newest file |
|---------|----------------|-------------|
| Host startup crash (add-in failed to load) | `%APPDATA%\RevitDevTool\{Year}\Logs\` | Highest `LastWriteTime` matching `crash_*` |
| Host session (Revit / AutoCAD) | `%APPDATA%\RevitDevTool\{Year}\Logs\` | Highest `LastWriteTime` matching `log_*` (`.log` or `.json`) |
| Daemon | `%APPDATA%\RevitDevTool\logs\` | Highest `LastWriteTime` matching `log_*.log` |

`{Year}` is the host product year (e.g. `2025`). The host folder differs if the
user changed Settings → Logging; the Daemon always uses `logs\` (`Logging:File`).
Match the PID in the file name when several sessions are open. AutoClean deletes
only `log_*`, so `crash_*` stays until you delete it. `StartupTrace` writes `crash_*`
before the DI container exists and `FileLogProcessor` writes `log_*`; keep the two prefixes apart.

Assembly-isolation bind lines (`Testing assembly isolation`, command and script
isolation diagnostics) and MCP catalog addition counts appear only in Debug host
builds; a Release install logs only rejections. To see them, deploy that year in
Debug: `scripts/build-host.ps1 -HostApp Revit -Year 2025 -Mode Debug`.

```powershell
# Add-in failed during OnStartup / ApplicationInitialized
Get-ChildItem "$env:APPDATA\RevitDevTool\2025\Logs\crash_*" |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1

# Host session logs (adjust year)
Get-ChildItem "$env:APPDATA\RevitDevTool\2025\Logs\log_*" |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1

# Daemon
Get-ChildItem "$env:APPDATA\RevitDevTool\logs\log_*.log" |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1

# Host logs, custom LogFolder, code_mode temp files, and Revit journals
scripts/collect-logs.ps1
```

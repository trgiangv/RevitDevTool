# Changelog

## [4.0.0-beta.12]

### Breaking

- Host testing speaks `testing.runtime` 3 and needs `RevitDevTool.TestAdapter` 0.6.0 or later. An older adapter stops the
  run with one sentence that names the update.

### Added

- `Outline` and the geometry of family instances from `get_Geometry` are drawn when you trace them.

### Changed

- In TUnit and MSTest every unfinished `await` in a test gives the host its thread back, so the host can draw a view, raise
  events, or run an external event before the test goes on.
- The add-in starts without waiting for the Python debugger, and the host closes without the long wait for Python. Revit
  2027 closed in about 4 seconds instead of 24 in our measurement.
- Python runs take turns. Modules, output streams, and the current folder are restored after each run, so two folders can
  each have a `utils.py`.
- `sys.exit()` and `sys.exit(0)` end a CPython script with success. Any other code is a failure.
- When a host closes, AutoClean removes the logs of earlier sessions and keeps the log of the session that just closed.
- The built-in IronPython is updated from 3.4.2 to 3.4.3. Folders without `__init__.py` can be imported. When pyRevit is
  loaded, Revit still uses the engine of pyRevit.
- uv is updated to 0.14.0.

### Fixed

- A debugger that disconnects or loses its connection while a script is stopped at a breakpoint no longer freezes the
  host. The script runs on, in IronPython and in CPython.
- `print()` in an IronPython test reaches the pytest output, also from imports and `setUpClass`, and the tests run in file
  order.
- A failed Python run shows the traceback with file and line, and a failed Python setup names its reason.
- pixi, uv, or the debugger is downloaded again when its files were deleted. Two hosts that start together no longer break
  the download or the Python environment of each other.
- A script thread that never ends no longer keeps a closed host in memory.
- The Command Execution tree keeps a DLL in its place while it is rebuilt, and shows every change when many files change at
  once.
- The DevTools pane exists when Revit 2024 starts by opening a file.
- A log line written from a background thread no longer waits for the UI thread, which could freeze the host.
- A list that contains itself is drawn once, and an empty visualization no longer raises an exception on every redraw.
- The built-in IronPython starts on Revit and AutoCAD 2022 to 2024 when no other add-in loads the `System.Memory` it
  needs. It failed with `Could not load file or assembly 'System.Memory'`.
- An IronPython script that imports a module such as `xml.etree.ElementTree` no longer fails with `NotImplementedError`,
  with the built-in engine or pyRevit's IronPython 3.
- A starting host removes the temporary test copies of hosts that were killed.

### Upgrade

- Use `RevitDevTool.TestAdapter` 0.6.0 or later.

## [4.0.0-beta.11]

### Added

- `open_document` in Revit opens cloud models (`cloud://`) and Revit Server models (`RSN://`), and `worksets` opens only
  the user worksets you name. Local changes that conflict with the cloud model are kept, and the reply says so.
- `find_cloud_model` finds Revit cloud models in Autodesk Docs by project and model name, with the Autodesk account signed
  in to Revit. Each match has the path for `open_document`, the release year, and the last change. With at most 5 matches,
  it also lists the user worksets.
- `open_document` in Plant 3D 2024 and later opens a project from its `Project.xml` and lists its drawings by project part.
  Drawings of a cloud project open read-only, after their latest version is downloaded. A project made by an older
  Plant 3D is refused until the user migrates it in Project Manager.
- `open_document` in the AutoCAD family takes `readOnly`, and the reply names xrefs whose file is missing.
- `open_document` in Civil 3D 2024 and later names the data shortcut project of the drawing, and the data references whose
  source is missing or newer. It does not synchronize them.
- An AutoCAD C# command can return its result: `execute_csharp_code` and `run_command` return the string that
  `public string Execute()` returns.

### Changed

- Each AutoCAD product keeps its own execution and MCP settings, so Civil 3D and Plant 3D no longer share the script
  folders and toolsets of AutoCAD. A product starts from the shared settings the first time. Theme and log settings stay
  shared.
- `close_document` returns the path that opens the document again, and reports an error when the document is still open.
- `revit://model/context` also shows the host version, build, and language, unsaved changes, links, and more categories,
  and names the display unit.

### Removed

- The resources `revit://csharp-cheatsheet`, `revit://python-cheatsheet`, `revit://version`, `acad://csharp-cheatsheet`,
  and `acad://python-cheatsheet`. The skills of the MCP server replace them.

### Fixed

- Revit dialogs with command links, such as unresolved references, file name in use, and close or sync prompts, no longer
  block a tool call. The answer never saves, overwrites, or creates a central model, and the host log names each dialog.
- `execute_csharp_code` and `run_command` in AutoCAD return the text that the command writes with `WriteMessage`. The
  result was always empty. Very long output loses its first lines.
- `close_document` in AutoCAD closes the drawing. It reported success while the drawing stayed open and its file locked.
- `close_document` with `save` refuses an AutoCAD drawing that is read-only or has no file yet.
- An AutoCAD command method that has an overload with the same name runs. It failed with `AmbiguousMatchException`.
- Command discovery no longer logs a skipped member on every scan for a base type it cannot resolve, and AutoCAD lists
  the commands of such a class.
- `run_command` `add` reads a rebuilt DLL again, so its new commands show in the Command Execution tree.
- The Command Execution tree keeps a DLL that cannot be read for a moment, such as during a build. It was removed, with its
  saved path.
- `C:/` and `C:\` forms of one path no longer give two entries in the Command Execution tree.
- `run_command` says when a script is in a folder that is skipped, such as `build` or `docs`.
- A test client that stops reading its pipe no longer stalls the other clients of the host.
- Trace that one test writes while the console of another is forwarded is no longer lost.
- On Revit and AutoCAD 2022 to 2024, a later run no longer fails with `MissingMethodException` when an earlier run left one
  of its dependencies loaded.

### Upgrade

- The skills that replace the cheatsheets come with RevitDevTool (Daemon) `4.0.0-beta.10` or later. Update it in the
  Updates tab.

## [4.0.0-beta.10]

### Breaking

- Host testing speaks `testing.runtime` 2 and needs `RevitDevTool.TestAdapter` 0.4.0 or later. An older adapter stops the run with one sentence that names the update.

### Added

- `close_document` closes the active document from `code_mode`. Unsaved changes are discarded unless `save` is true.

### Changed

- The MCP settings snippet points at `DevTools.Mcp.exe` with no arguments, instead of `DevTools.Daemon.exe --stdio`.
- The Python runtime installs its own packages (`mcp` 2.4.0 or later, `pytest`, `debugpy`, `packaging`) from PyPI. An
  existing runtime moves them from conda the next time it starts.
- A repeat test run on an unchanged output reuses its copy without reading the files, so the host no longer freezes for the copy on every run. Test copies live in a folder per host process and are removed when it closes.
- A test framework version is no longer compared with the version its runtime was built against. If a member the runtime uses changed, the run stops with one sentence that names the version found.
- The host stops a test run when the runner's pipe closes, and a second run while one is in progress is refused at once with `Host testing session is busy.`
- A run that fails in the framework is retired, so the next run starts a fresh session.

### Fixed

- A pipe response over 16 MB returns an error at once instead of a timeout.
- The net48 add-in loads again after the testing assemblies were repacked.
- Tests that load the DevTools.UI theme bind to the host's own copy, so they no longer fail with a `XamlParseException`.
- Two MCP toolset loads at startup no longer run at the same time, which could stop the add-in from starting.
- A toolset reload that hangs, such as a slow Python dependency resolve, no longer blocks MCP tool calls, `add_tools`,
  or the registry pane.
- A second Python start in the same host process no longer takes the add-in's own interpreter for one the host owns.
- A Daemon that stops listening for catalog changes no longer leaves an `OperationCanceledException` warning for
  `subscriptions/listen` in the host log.
- The autocomplete caret is visible in the dark theme, and clicking the color picker header closes an open dropdown.

### Upgrade

- Needs RevitDevTool (Daemon) `4.0.0-beta.9` or later, which ships `DevTools.Mcp.exe`. The Updates tab installs it
  before the add-in.
- Use `RevitDevTool.TestAdapter` 0.4.0 or later.

## [4.0.0-beta.9]

### Fixed

- AutoCAD and Civil 3D list the commands of a DLL that has WPF views. Before, such a DLL showed no commands.
- A type or method whose references cannot be resolved no longer hides the other commands of the DLL. It is skipped,
  and the host log names it.
- An AutoCAD command declared with a group, such as `[CommandMethod("GROUP", "NAME", CommandFlags.Modal)]`, shows its
  command name instead of the group name.

## [4.0.0-beta.8]

### Changed

- One bundle per host: `RevitDevTool.bundle` and `AcadDevTool.bundle`. A Revit-only install no longer carries AutoCAD
  files.
- The add-in updates on its own channel, one zip per host and host version, so a busy Revit no longer holds back the
  AutoCAD update. `installation.json` moves to `%APPDATA%\RevitDevTool`.
- NUnit, TUnit, and MSTest run from the test project's output. The add-in no longer ships a test framework, so a
  newer framework of the same major needs no add-in update. Use `RevitDevTool.TestAdapter` 0.3.0 or later.
- A test run that cannot start (framework too old, framework missing, add-in too old) stops with one sentence that
  names the fix.
- Telerik, Syncfusion, and DevExpress assemblies are shared with the host instead of loaded twice.
- Developer diagnostics are no longer logged in the release build.

### Fixed

- NUnit no longer hangs the host when another add-in leaves its own synchronization context on the main thread.
- NUnit async tests run without another add-in supplying their dependencies, and show their source location.
- An empty test selection runs nothing instead of the whole assembly.
- On .NET Framework hosts (Revit 2024 and earlier), another
  runner's tests no longer get a session's NUnit and run zero tests.

### Upgrade

- Needs RevitDevTool (Daemon) `4.0.0-beta.8` or later. Install it with `RevitDevTool-Setup.exe`; `4.0.0-beta.7` and
  earlier cannot read the new channel.

## [4.0.0-beta.7]

### Added

- `add_tools` registers, reloads, lists, or removes an MCP toolset (a `[McpTool]` .dll or a `*mcp.py` folder) without
  restarting the host. A toolset that fails to load reports why, and names the SDK fix when it lacks
  `ModelContextProtocol`.

### Changed

- .NET MCP toolsets ship their own MCP SDK (do not exclude its runtime assets). A toolset built the old way loaded but
  could not return results.
- The panel and `run_command` share one Command Execution tree.

### Fixed

- A rebuilt toolset no longer keeps running its old code after a reload.
- A task started by an MCP client can be polled again: `tasks/get` was missing on host sessions.
- Command Execution paths are saved as soon as they change, so a host that is killed during a build loop keeps them.
- The last executed mark moves when a run starts, even if the run fails or is cancelled.
- A closing MCP session no longer writes a cancelled-listen entry to the host log.

## [4.0.0-beta.6]

### Added

- `run_command` runs a built entry point from `code_mode`: a Revit `IExternalCommand` class or an AutoCAD
  `CommandMethod`, loaded fresh on each run.

## [4.0.0-beta.5]

### Added

- The Daemon window, the Revit dock pane and floating window, and the AutoCAD palette show the product version
  (`DevTools 4.0.0-beta.5`).
- The test adapter, TestRunner, add-in, pytest plugin, and MCP gateway check each other's protocol range. A mismatch
  ends with one sentence that names both sides and the update to make.

### Changed

- Test projects need MSTest 4.5.2 and TUnit 1.78.0 (Microsoft.Testing.Platform 2.5.2). A project on the old pins fails
  at generation.
- Sentry releases use the full product version, including the prerelease suffix.

### Fixed

- When pytest stops before running tests (for example a missing node id), the result names the exit code and the node
  ids instead of "No result received from host for this test."

### Upgrade

- Update everything together: `RevitDevTool.TestAdapter` 0.2.0 and `revitdevtool_pytest` 0.6.0 need this release or
  later, and older ones stop with a message that names the update.
- A new adapter against `4.0.0-beta.4` or older shows `Testing protocol version 0 is not supported`. Update
  RevitDevTool.
- Restart Revit or AutoCAD after updating, so the host loads the new add-in.

## [4.0.0-beta.4]

### Fixed

- Update downloads retry after a network error, and wait when GitHub limits the request rate.

## [4.0.0-beta.3]

### Fixed

- AutoCAD 2027 no longer loads AcadDevTool twice.
- The scheduled update check now runs.
- The staging folder is deleted after an update to a host selection.

## [4.0.0-beta.2]

### Fixed

- A host's MCP pipe session is freed when its client disconnects, so dead clients no longer fill the session limit.
- The Updates tab shows install progress on the Update button, detects Civil 3D and Plant 3D for the AutoCAD
  component, and uses the latest release of the chosen channel when none matches the installed version.

## [4.0.0-beta.1]

### Added

- `RevitDevTool-Setup.exe` replaces the Inno installer. The Daemon has an Updates tab and updates the add-in by host
  and host version.
- Run Revit and AutoCAD tests with MSTest 4 alongside NUnit and TUnit; TUnit now works on AutoCAD-family hosts. Tests
  run through Microsoft.Testing.Platform.
- `code_mode` replaces the MCP search and invoke tools: an AI assistant writes one program against the host.
  `find_elements` resolves Element Finder tokens, and a large result is saved to a file whose path is returned.
- Run and debug C# scripts (`.csx`), F# scripts (`.fsx`), and pyRevit scripts. IronPython debugs through pydevd, and
  the panel shows the IronPython and CPython debug ports.
- IronPython unit tests (`ipytests/run`), and PEP 723 dependencies for CPython tests.
- Monitor tokens select linked Revit elements.
- A startup crash writes a `crash_*` file in the log folder.

### Changed

- The UI moves from MahApps to HandyControl, in the add-in and the Daemon.
- Assemblies of the add-in, commands, scripts, and test frameworks load in isolation, so another add-in's versions no
  longer clash with RevitDevTool's.
- Python runtimes keep separate package stores, and the host's CPython is used when present.
- Sentry receives operations and internal errors only.
- The Daemon no longer lists machines.

### Fixed

- Command DLLs on .NET Framework hosts (Revit 2024 and earlier) load their own copy instead of a stale one.
- AutoCAD enters the command context before host API work, and starts without ricaun workspace shutdown.
- IronPython pyRevit commands are isolated on the reused engine and include library extension paths.
- Packages in `RequirePackages` sync before the Python interpreter starts.
- The host no longer deadlocks on shutdown, and pipe discovery no longer stalls on one connection.
- A sign-in already in progress is reused and reopens the browser.
- Clipboard menus in editable combo boxes follow the theme.

## [3.0.0]

v3.0 transforms RevitDevTool from a Revit-only developer tool into a **development platform for .NET-based CAD/BIM applications**. The execution engine, logging, dependency management, AI integration, and remote testing are now shared across hosts. Revit remains the primary experience, AutoCAD-family products are fully supported, and the architecture is designed to extend to any .NET-capable host (Tekla, Bentley, Rhino, etc.).

### Platform Architecture (new)

Revit-specific code has been extracted into a host project. All reusable behavior now lives in shared `DevTools.*` libraries that multiple hosts consume:

- **Shared platform**: `DevTools.Execution`, `DevTools.Logging`, `DevTools.McpParser`, `DevTools.McpServer`, `DevTools.Presentation`, `DevTools.Settings`, `DevTools.Telemetry`, `DevTools.UI`, `DevTools.Utilities`
- **Host projects**: `RevitDevTool` (Revit), `AcadDevTool` (AutoCAD / Civil 3D / Plant 3D)
- **Solution**: `RevitDevTool.slnx` replaces `RevitDevTool.sln`
- **Build configurations**: `Debug.Autodesk.2022` through `Debug.Autodesk.2027`, `Release.Autodesk.2022` through `Release.Autodesk.2027` (replaces old `Release R25` naming)

Adding a new host (Tekla, Bentley, etc.) requires only a host-specific adapter project — shared libraries stay untouched.

### Multi-Host Support (new)

#### AutoCAD-Family

Full add-in for AutoCAD, Civil 3D, Plant 3D, and all AutoCAD verticals (Architecture, MEP, Electrical, Mechanical, Map 3D). Shares the same execution engine, logging, MCP, and PyTest bridge as Revit.

#### Revit 2027 / .NET 10

- Added Revit 2027 support targeting `net10.0-windows`
- Build matrix: 2022–2024 → `net48`, 2025–2026 → `net8.0-windows`, 2027 → `net10.0-windows`

### MCP — AI Tool Integration (new)

#### Standalone MCP Server

`MCPServer.exe` runs outside host processes and exposes tools to AI assistants (Cursor, Claude Desktop, VS Code Copilot, any MCP client) via the Model Context Protocol:

- **Multi-host discovery**: scans Named Pipes matching `{Host}_{Version}_{PID}` to find all running instances
- **Built-in tools**: `list_host_instances`, `launch_host`, `open_model`, `read_file_info`
- **Routing**: dispatches tool calls to the correct host instance

#### In-Host MCP Runtime

Each host registers custom toolsets (Python and C#) that the server can dispatch to via Named Pipe:

- **Built-in in-host tools**: `execute_csharp_code`, `open_document`
- **Custom toolsets**: Python/C# MCP tools registered via folder convention (`mcp_tools/`)
- **Document bridge**: `IDocumentBridge` — shared abstraction for opening documents (Revit projects, DWG files)

### PyTest Bridge — Remote Testing (new)

Run pytest tests inside live host processes via Named Pipe. Published as a separate package: [`revitdevtool_pytest`](https://github.com/trgiangv/RevitDevTool.PyTest) on [PyPI](https://pypi.org/project/revitdevtool_pytest/).

- **Multi-host CLI**: `--host revit`, `--host autocad`, `--host civil3d`, `--host-version`, `--host-pipe`, `--host-launch`
- **Auto-discovery**: finds running host instances and connects automatically
- **Auto-launch**: spawns a new host process if none running
- **IDE integration**: VS Code, Cursor, PyCharm test runners
- **Flexible pipe pattern**: version accepts any string (year, semver, dotted)

### Execution — New Script Runtimes

#### C# Scripts (new)

Execute `.csx` files directly — Roslyn-based compilation without a project file.

#### F# Scripts (new)

Execute `.fsx` files for interactive/functional scripting workflows.

#### IronPython (new)

First-class script mode with pyRevit runtime support and IronPython 3.4.2 fallback. Runs `*_ipy_script.py` files.

#### Revit Command Browser (new)

Searchable access to all registered Revit commands from the dockable panel.

### Logging

#### High-Performance Log Monitor

The logging subsystem has been re-architected for performance:

- **ZLogger** replaces Serilog as the structured logging backend — significantly lower allocation and faster throughput
- **Scintilla.NET** replaces WinForms RichTextBox as the log rendering surface — handles large volumes of output without UI freezing
- Syntax highlighting, JSON formatting, and color keywords retain the same user experience on the new backend

### Dependency Management

#### Pixi-First

**Pixi** replaces UV as the primary dependency resolver:

- Resolves from conda-forge + PyPI channels
- Pixi environment managed under `%APPDATA%\RevitDevTool\pixi-env\`
- PEP 723 inline dependencies auto-installed on script execution
- pip/pyRevit CPython available as fallback

### Bug Fixes

- **Python state attribute**: unified to `sys.__devtool__` across all hosts (was `sys.__revitdevtool__` for Revit, `sys.__acaddevtool__` for AutoCAD — caused crashes on AutoCAD)
- **Startup dialog resolver**: expanded keywords to cover AutoCAD, Civil 3D, Plant 3D startup dialogs

## [2.2.0]

### 🚀 Major Features

#### Python Debugging with VSCode

Full IDE debugging support for Python scripts in Revit:

- **VSCode Debugger Integration**
  - Set breakpoints directly in VSCode
  - Step through code execution (F10, F11)
  - Inspect variables and Revit API objects
  - Debug console for expression evaluation
  - Conditional breakpoints support
  - Visual connection status indicator (🔴/🟢)

  ![Python Debugger](https://github.com/trgiangv/RevitDevTool/wiki/images/RevitDevTool_PythonDebugger.gif)

- **Technical Implementation**
  - `debugpy` integration via PEP 723 automatic installation
  - Configurable debug port (default: 5678)
  - In-process debug adapter for seamless integration
  - Connection status monitoring in UI
  - Non-blocking - scripts run normally without debugger attached

- **New Components**
  - `PythonInitializer` - Manages Python runtime and debugpy listener
  - `IsDebuggerConnected` property - Real-time connection status
  - Debug port configuration in General Settings
  - Status indicator in Trace panel

**Documentation:**
- [Python Debugging Guide](https://github.com/trgiangv/RevitDevTool/wiki/CodeExecute-PythonDebugging)
- Demo script: `debugpy_script.py`

### 🎯 New Features

#### PythonNet3 Interface Implementation Demo

- **Interface Implementation Workaround**
  - Added `selectionfilter_script.py` demonstrating `__namespace__` pattern
  - Shows how to implement .NET interfaces (e.g., `ISelectionFilter`) in PythonNet3
  - Documents runtime overhead trade-off for dynamic type checking

### 🔧 Improvements

#### Python Execution

- **Streamlined Script Execution**
  - Refactored `PythonExecutor` for cleaner scope management
  - Improved script content execution flow
  - Better separation of concerns between initialization and execution
  - Enhanced error handling and cleanup

#### Stub Generation

- **Enhanced Method Writing**
  - Improved generic type handling in stub generation
  - Better overload detection and signature writing
  - More accurate property accessor detection
  - Enhanced type mapping for complex .NET types

### 📚 Documentation

#### Comprehensive Documentation Updates

- **README Enhancements**
  - Redesigned for better first impression
  - Visual-first approach with demos and context
  - Clear value proposition and target audience
  - Improved structure and navigation
  - Added comparison tables (vs pyRevit, Python ecosystems)

- **Wiki Updates**
  - New dedicated [Python Debugging](https://github.com/trgiangv/RevitDevTool/wiki/CodeExecute-PythonDebugging) page
  - Updated [Python Execution](https://github.com/trgiangv/RevitDevTool/wiki/CodeExecute-PythonExecution) with debugger info
  - Revised [vs pyRevit](https://github.com/trgiangv/RevitDevTool/wiki/CodeExecute-VsPyRevit) to focus on target audiences
  - Updated [Python Ecosystems](https://github.com/trgiangv/RevitDevTool/wiki/CodeExecute-PythonEcosystems) with objective analysis
  - Simplified [CodeExecute Overview](https://github.com/trgiangv/RevitDevTool/wiki/CodeExecute-Overview) to be true overview
  - Enhanced [Dashboard Example](https://github.com/trgiangv/RevitDevTool/wiki/Examples-Dashboard) with accurate architecture

- **Architecture Documentation**
  - Converted text diagrams to Mermaid charts for better readability
  - Updated PythonDemo architecture with debugging workflow
  - Improved cross-repo link handling (relative paths → URLs)
  - Removed architecture details from Wiki (moved to docs/)

## [2.1.1]

### 🎯 New Features

- **Python UV Installer Improvements**
  - Added robust UV installation and update management flow
  - Improved detection and handling for local UV binaries
  - Enhanced reliability for Python package tooling bootstrap

### 🔧 Improvements

- **CI Workflow Enhancements**
  - Compile workflow now builds per-Revit version via dynamic matrix
  - Matrix versions are derived from `source/Directory.Build.props` to avoid hardcoded values
  - Added workflow concurrency controls with auto-cancel on newer runs
  - Added cross-workflow lock so compile and release do not run in parallel

- **Build Configuration Flexibility**
  - Exposed build configuration patterns as Nuke parameter for targeted CI builds

### 🛠️ Technical Changes

- Updated dependency definitions for Python/UV execution path
- Refined UV resource handling in project configuration

---

**Stats**: 9 files changed, 221 insertions(+), 34 deletions(-)

## [2.1.0]

### 🚀 Major Features

#### Python Ecosystem Integration

A complete Python runtime environment with professional package management and development tools:

- **Python Script Execution**
  - Execute Python scripts directly in Revit with native Python runtime
  - Support for PEP 723 inline script metadata for dependency declarations
  - Built-in `__file__` variable for script file path access
  - Enhanced stdout/stderr redirection for better debugging
  - Support for processing Python iterable objects (lists, tuples, generators) in GeometryListener

- **Python Dependency Management**
  - Integrated `uv` package manager for fast, reliable Python package installation
  - Professional dependency resolution and conflict management
  - UI for installing and managing Python packages
  - Automatic detection of newly-installed packages for immediate use
  - Support for `pyproject.toml` dependency specifications

  ![Python Dependency Management](https://github.com/trgiangv/RevitDevTool/wiki/images/RevitDevTool_PythonDependencyResolve.gif)

- **Python Stub Generator (PythonNetStubGenerator)**
  - Generate Python type stubs (.pyi) from .NET assemblies for IntelliSense support
  - Complete support for methods, properties, events, and nested types
  - XML documentation comments extraction and conversion
  - Enhanced IDE experience with autocomplete and type hints

  ![Python Stubs](https://github.com/trgiangv/RevitDevTool/wiki/images/RevitDevTool_PythonStubs.png)

- **Enhanced Python Type System**
  - Improved type conversion for delegates and indexers
  - Better handling of Python-to-.NET type conversions
  - Support for complex Python data structures

#### Code Execution System (NEW)

Brand new code execution infrastructure built from scratch with modern design patterns:

- **Unified Execution System**
  - Strategy Pattern implementation for DotNet and Python execution
  - Centralized ExecutionOrchestrator for managing execution workflows
  - Clean separation between execution providers and strategies
  - Support for multiple execution modes (File, Selection, Addin)

- **Tree-Based Code Structure**
  - New tree model for representing directory and file hierarchies
  - Efficient tree state management with caching
  - Smart file watching with debouncing for hot reload
  - Enhanced tree operations (expand, collapse, refresh)
  - Visual feedback with highlight ranges for executed code

  ![Code Execute Hot Reload](https://github.com/trgiangv/RevitDevTool/wiki/images/RevitDevTool_CodeExecuteHotReload.gif)

- **Add-in Manager**
  - Load and execute external Revit add-ins (.dll) dynamically
  - Assembly Load Context isolation for proper unloading
  - Track last executed add-in for quick re-execution
  - Support for IExternalCommand implementations

#### Python Dashboard Demo

Professional-grade Python analytics dashboard showcasing advanced integration:

- **Modern Web-Based UI**
  - Built with React, TypeScript, and TailwindCSS
  - Hosted in WebView2 with seamless Revit integration
  - Real-time bidirectional communication bridge
  - Support for light/dark themes

  ![Python Dashboard](https://github.com/trgiangv/RevitDevTool/wiki/images/RevitDevTool_PythonDashboard.png)

- **Comprehensive Analytics**
  - Project metrics and statistics dashboard
  - Family and category inventory analysis
  - Health monitoring with warnings matrix
  - Heavy families tracker for performance optimization
  - Schedule data explorer with export to Excel

- **Advanced Features**
  - Element filtering and selection synchronization
  - Keyboard shortcuts for power users
  - Session history tracking
  - Automatic data refresh with progress indicators

  ![Python Demo](https://github.com/trgiangv/RevitDevTool/wiki/images/RevitDevTool_PythonDemo.gif)

### 🎯 New Features

- **Code Execute View**
  - New dockable panel for code execution interface
  - Tree view with directory and file browsing
  - Syntax highlighting for selected code regions
  - Double-click to execute files or selections

- **Trace Toggle Setting**
  - New `IsTraceEnabled` setting to enable/disable trace listener
  - Improves performance when tracing is not needed
  - Configurable via settings UI

- **CSharp Execution Thread Safety**
  - Wrapped command execution in external event handler
  - Prevents threading issues when executing code from UI

- **Python Package Imports**
  - Ensured newly-installed packages are immediately importable
  - Fixed module path resolution after package installation

### 📚 Documentation

- **Comprehensive Architecture Documentation**
  - Added architecture guides for all major modules:
    - Code Execution (Strategy Pattern, Tree Model)
    - Logging System (Listeners, Theme System, Python Integration)
    - Visualization System (Geometry Processing)
    - Python Demo (Dashboard, WebView2 Integration)
    - PythonNetStubGenerator (Stub Generation Process)
  - Developer guides for extending functionality
  - Detailed README files with diagrams and examples

### 🔧 Improvements

- **Refactored Logging Infrastructure**
  - Reorganized listeners for better modularity
  - Improved separation between LoggerTraceListener and NotifyListener
  - Enhanced GeometryListener with Python iterable support
  - Better error handling and diagnostics

- **Optimized File Operations**
  - Enhanced file watching with better performance
  - Debouncing for file change events
  - Reduced unnecessary tree refreshes

- **Code Quality**
  - Cleaned up invalid assembly and directory paths
  - Simplified module removal logic in PythonExecutor
  - Better script execution and output handling
  - More robust error handling throughout

- **Settings Management**
  - Added CodeExecuteConfig for execution-related settings
  - Improved settings persistence and loading
  - Better validation for configuration values

### 🐛 Fixes

- **Dockable Pane Visibility**
  - Streamlined visibility handling for trace command
  - Better state management for floating vs docked windows

### 🛠️ Technical Changes

- **Build System**
  - Added Git LFS filters for executable and archive files (.exe, .dll, .msi, .zip)
  - Updated global.json for SDK compatibility
  - Enhanced project dependencies management

- **Resources**
  - Added Python icon (python32.png) for UI consistency
  - Bundled uv executables (uv.exe, uvw.exe, uvx.exe) for offline package management
  - Moved and reorganized image assets

---

**Stats**: 236 files changed, 32,835 insertions(+), 773 deletions(-)

## [2.0.1]

### Fixed

- Ensure UI thread handling for open/close FloatingWindow

### Documentation

- Updated usage instructions in README
- Clarified `Trace` methods support for Geometry and Pretty JSON

## [2.0.0]

### Breaking Changes

- **Dropped Revit 2021 Support** - Minimum supported version is now Revit 2022
- **Removed SQLite Log Format** - SQLite (.db) logging format has been removed. Use JSON or CLEF formats for structured logging
- **Removed CLEF Log Format** - CLEF (.clef) format has been removed. Use JSON format for Seq integration

### Added

- **WPF Trace Listener**
  - Capture WPF binding errors and trace output directly in the log panel
  - Configurable WPF trace level (Off, Error, Warning, Information, Verbose)
  - Helps debug XAML binding issues without external tools

- **Filter Keywords for Log Level Detection**
  - Automatic log level detection based on message content
  - Customizable keywords for each log level (Information, Warning, Error, Critical)
  - Default keywords: `info,success,completed` for Info, `warning,warn,caution` for Warning, etc.
  - Supports prefix detection: `[INFO]`, `[WARN]`, `[ERROR]`, `[FATAL]`, `[DEBUG]`

- **Pretty JSON Output**
  - Enable formatted JSON output for complex objects in trace logs
  - Objects logged via `Trace.WriteLine(object)` are automatically serialized
  - Configurable via settings UI

- **Revit Enrichers**
  - Add Revit context to every log entry automatically
  - Available enrichers: Revit Version, Document Title, Document Path, Model Path, Addin ID
  - Configurable via settings UI

- **New Single-Page Settings UI**
  - All settings now accessible in a single integrated panel
  - No more separate settings window - everything in the dockable panel
  - Cleaner, more intuitive configuration experience

- **Live Geometry Count Badge**
  - Real-time badge showing count of geometry objects currently visualized
  - Visual feedback for geometry pool status
  - Helps track visualization state at a glance

- **Python Stack Trace Support**
  - Enhanced logging for Python/pyRevit scripts with full traceback
  - `PyTrace.Write(message, traceback)` bridge for Python integration
  - Respects stack trace depth settings
  - Helper script: [`source/RevitDevTool/Logging/Python/trace.py`](source/RevitDevTool/Logging/Python/trace.py)

- **Auto-Clean Log Files**
  - Automatically clean old log files based on rolling interval
  - Prevents log folder from growing indefinitely

- **Process ID in Log Files**
  - Log file names now include process ID for multi-instance scenarios
  - Easier identification of logs from different Revit sessions

### Changed

- **Logging Architecture Refactored**
  - Complete reorganization of logging infrastructure
  - Improved separation of concerns between trace listener and logger adapter
  - Better extensibility for future logging backends

- **UI Enhancements**
  - Improved settings panel layout and organization
  - Better visual feedback for pending changes
  - Enhanced theme consistency

### Fixed

- Stack trace now properly included in UI output
- Settings reset functionality improved
- geometry rendering ratio calculations

## [1.4.0]

### Added

- **Automatic Floating Window on Trace Events**
  - Floating trace log window automatically opens when trace events occur and no document is open
  - Listener monitors document open/close events to manage window visibility
  - Auto-hides when document is opened to avoid interference

- **External File Logging System**
  - Multiple log file format support:
    - **Plain Text (.log)** - Human-readable format with timestamps
    - **JSON (.json)** - Structured JSON format for parsing
    - **CLEF (.clef)** - Compact Log Event Format for analysis tools like Seq
    - **SQLite (.db)** - Database format for querying and data analysis
  - Configurable rolling intervals (daily, hourly, etc.)
  - File size limit controls
  - Shared file access support for multi-process logging

- **Log Configuration UI**
  - Settings panel for managing log output preferences
  - Enable/disable external file logging
  - Select log format and output path
  - Configure rolling intervals and file management
  - Stack trace inclusion toggle with depth control

- **Enhanced Stack Trace in Logs**
  - Stack traces now show actual caller location (method, file, line number)
  - Automatic filtering of framework and system internals
  - Configurable stack trace depth
  - Displays call chain in readable format (e.g., `MyClass.Execute:42 > Helper.Process:18`)
  - Includes Revit version and active document name in structured log context

### Changed

- **Visualization System**
  - Adjusted default axis length for better scale
  - Optimized geometry rendering pipeline

- **UI Adjustments**
  - Disabled window backdrop (mica/acrylic) to fix RichTextBox overlay issues
  - Adjusted glass frame thickness for better WinForms control integration

### Fixed

- Proper cleanup of trace listener when Revit closes
- Window theme subscription leaks on close

## [1.3.3]

### Changed

- Updated manual test case: batch log

### Fixed

- `Clear` method in TraceLog - text not actually clearing and reappearing on next trace event due to `OnIdling` event handler interference
- Curve Test case - cast to `Edge` instead of `Curve`

## [1.3.2]

### Added

- DockablePane visibility tracking to automatically subscribe/unsubscribe TraceLog when panel is shown/hidden
- Proper lifecycle management for TraceLog with subscription state tracking

### Changed

- Changed default `AxisLength` in `XyzVisualizationSettings` from 6 to 2 for better default visualization scale
- Changed Settings window startup location from `CenterScreen` to `CenterOwner`
- Improved TraceLog initialization and disposal flow with better state management
- Refactored TraceLog to completely unsubscribe when panel is not visible
- Enhanced theme change handling with proper dispatcher invocation
- Removed unused external event handlers (`AsyncEventHandler`, `AsyncCollectionEventHandler`, `IdlingEventHandler`)
- Updated `.csproj` repack configuration to exclude only UI assemblies

### Fixed

- Prevented multiple Settings windows from opening simultaneously by controlling `OpenSettings` command execution state
- TraceLog resource cleanup and memory management
- Trace listeners registration to ensure persistence across application lifecycle

## [1.3.1]

### Fixed

- Removed `PixiEditor.ColorPicker` to avoid conflicts between `Microsoft.Xaml.Behaviors.Wpf` and other add-ins.

## [1.3.0]

### Added

- Settings integration
  - Visualization options
  - Theme management options
- Suppor `Outline` object

### Fixed

- Revit 2026 context isolation
- Ensure Trace.Listeners are re-added if removed by other add-ins

## [1.2.0]

### Added

- DirectContext3D visualization support for geometry rendering
- Support for visualizing multiple geometry types (Solid, Face, Curve, XYZ, CurveLoop, Outline)
- Trace support for ICollection `<object>` and IEnumerable `<CurveLoop>`
- Serilog sink for WinForms RichTextBox with theme support
- Nice3Point packages integration
- New designed icons and button icons

### Fixed

- Multiple geometries visualization
- Face normal vector visualization
- SolidVisualizationServer rendering issues
- VisualizationServerController startup
- Exception handling when retrieving bounding box of solids
- Skip solids with zero volume in bounding box calculation

### Changed

- Improved theme management and resource handling
- Enhanced TraceLog with RichTextBox using dynamic theme and max log lines
- Optimized bounding box calculations by transforming corners individually
- Streamlined buffer disposal and clearing methods
- Refactored XYZ rendering methods with updated color settings and axis length support
- Updated PolylineVisualizationServer rendering
- Improved safe server registration
- Better start/stop mechanism for Visualization server

### Performance

- Disposed unmanaged resources properly

### Documentation

- Added RenderHelper in-depth documentation
- Updated README with Acknowledgments section
- Refined geometry visualization details in README
- Streamlined table of contents and updated Python references for Revit 2025

## [1.1.1]

- Listen to Console.WriteLine
- Auto start listening on revit start

## [1.1.0]

- Use single DockablePanel
- Simplified codebase
- UI ehancements

## [1.0.0]

Initial release. Enjoy!

# Code rules

The [platform rules](#platform-rules) hold for every C# project in `source/`, and the [Python rules](#python-rules) for the
platform's Python. The other sections hold for the four projects below.

Strict scope: `source/DevTools.Daemon`, `DevTools.Daemon.Core`, `DevTools.Mcp.Engine`, and `DevTools.Mcp`
(one list in `tests/DevTools.Daemon.Tests/Architecture/RepoRoot.cs`). Decision:
[0083](../decisions/0083-daemon-and-mcp-stdio-native-aot.md); plan:
[daemon-native-aot](../plans/active/2026-12-20-daemon-native-aot.md).

One row per rule. The **Check** column names the test, property or script that fails on it,
or *review* when only a reviewer holds it. `RuleTableTests` fails when a named check does not exist.

## Known lists

`tests/DevTools.Daemon.Tests/Architecture/*.known.txt` hold the violations that exist today. A list only shrinks:
a new violation fails its test, and so does a line that no longer violates.

Never add a line. Fix the code, or ask the owner. A new line needs the owner's OK, a one-sentence reason,
and an ADR number; report it, do not hide it.

## Platform rules

Scope: every project in `source/` outside the strict scope; a new project is in from its first commit
([0096](../decisions/0096-platform-code-limits-only-tighten.md)). Known violations:
`tests/Build.Tests/Architecture/platform.known.txt`, under the same terms as the lists above. Run
`dotnet run --project tests/Build.Tests/Build.Tests.csproj -- --filter PlatformRulesTests` after an edit there.

| Rule | Example | Check |
|---|---|---|
| The type, method, complexity, constructor, code-behind and folder limits of [Structure](#structure) | A type is at most 200 lines | `PlatformRulesTests.Shape_stays_in_limits` |
| A `catch` for every exception uses the exception or rethrows | `catch (IOException)` when only that is expected; else log it or return it | `PlatformRulesTests.No_new_silent_catch` |
| No thread waits for the UI thread: a closing host waits there for its workers | `Dispatcher.BeginInvoke(...)`, never `Dispatcher.Invoke(...)` | `PlatformRulesTests.No_thread_waits_for_dispatcher` |

## Python rules

Scope: `source/RevitDevTool.PyTest` (`src`, `tests/plugin`, `tests/golden`) and the scripts in
`source/DevTools.Execution/Resources/scripts`. `ruff.toml` and `ty.toml` at the repo root are the only configuration;
the reason for an exception is the per-file entry that names it. `samples/` and the live host suites are out of scope.
`pixi run lint` in `source/RevitDevTool.PyTest` runs every check with the pinned ruff and ty; `ci pytest` runs it.

| Rule | Example | Check |
|---|---|---|
| Every ruff rule is on except the short `ignore` list; complexity at most 9, at most 5 arguments, 9 branches and 30 statements | Extract a named function; pass a dataclass | `source/RevitDevTool.PyTest/pyproject.toml` |
| `ruff format` output, line length 120 | `pwsh -File scripts/format-lint.ps1` | `scripts/format-lint.ps1` |
| Every ty rule is an error, client on Python 3.10 and scripts on the add-in's Python | `str \| None` where a value can be missing | `build/Modules/Test/TestPyTestModule.cs` |
| No inline suppression and no second configuration file | Fix the code; else add a per-file entry in `ruff.toml` or `ty.toml` | `PythonRulesTests.No_inline_suppressions` |
| A change to the scripts, `ruff.toml` or `ty.toml` starts the `pytest` CI job | `Product.CheckedPaths` | `ProductPathsTests.Checked_paths_start_but_do_not_bump` |
| The scripts that IronPython runs (`IpyDebugger.py`, `IpyTestDriver.py`, `Output.py`) use Python 2.7 and 3.4 syntax: no annotations, no f-strings | `"{}".format(x)` | review |
| Every function is annotated; `Any` only at a boundary with untyped data | `TypedDict`, `Protocol`, `X \| None` | `source/RevitDevTool.PyTest/pyproject.toml` |

## Structure

| Rule | Example | Check |
|---|---|---|
| A folder holds at most 20 `.cs` files | Split a large folder by job | `ShapeTests.FoldersStaySmall` |
| Namespace equals folder | `Tunnel/` in `DevTools.Daemon.Core` uses `DevTools.Daemon.Core.Tunnel` | `StructureTests.NamespacesMatchFolders` |
| Type names are unique | One `ToolCatalog` name | `StructureTests.TypeNamesStayUnique` |
| A type is at most 200 lines across its partial files | Split by job, into the folder of that job | `ShapeTests.TypesStayShort` |
| A method is at most 40 lines | Extract a named method | `ShapeTests.MethodsStayShort` |
| A method keeps cognitive complexity at 9 or less | Extract a branch into a named method | `ShapeTests.MethodsStaySimple` |
| A class constructor takes at most 5 dependencies | Split the class by job; records are exempt | `ShapeTests.ConstructorsStaySmall` |
| Code-behind (`.xaml.cs`, `.axaml.cs`) is at most 40 lines | Behavior goes to the view model | `ShapeTests.CodeBehindStaysShort` |
| No new static helper class to pass a limit; the code goes to the type that owns it | Move the method into its owner | `StructureTests.StaticClassesListed` |
| One concept per file; companions share the main type's file | A request and its result in one file | review |
| Clean cut, no compat paths | The new flow replaces the old in the same change | review |

## Text

| Rule | Example | Check |
|---|---|---|
| No line or XML doc comments; `// ignore` in an empty catch is the one exception | Name the method instead | `TextTests.CodeHasNoComments` |
| Short names; the class gives the context | `IsHidden`, not `IsHiddenByPanel` | review |

## Native AOT

| Rule | Example | Check |
|---|---|---|
| A project that sets `EnableNativeAot=true` gets `IsAotCompatible`, the trim and AOT analyzers, and IL2xxx/IL3xxx warnings as errors | `<EnableNativeAot>true</EnableNativeAot>` in the csproj; settings in `props/NativeAot.targets` | `NativeAotPropsTests.Opt_in_sets_analyzers_and_errors` |
| No project opts in before it builds clean | Opt in when the project moves to AOT | `NativeAotPropsTests.Default_leaves_projects_alone` |

## Third-party AOT warnings

`tests/DevTools.Mcp.Tests/aot.known.txt` lists the IL2xxx and IL3xxx warnings that the Native AOT publish of
`DevTools.Mcp` prints for an assembly we do not own. One line per assembly and warning code:
`assembly | warning code | reason | test name | ADR 0083`. `AotWarningTests.Publish_warns_only_known` publishes the exe and fails on a
warning that has no line, and on a line whose warning no longer appears. Our own code has no line: the build fails on a
warning in an opted-in project, and the publish check fails on one in any other of our assemblies. The test named on a line
runs the AOT exe against JIT for that assembly. The Core probe (`tests/DevTools.Daemon.Core.AotProbe`) and the Daemon exe publish with the same list: their graphs hold the same Jint and ACadSharp lines through the engine, and no line of their own (Avalonia, the HandyControl fork, and Skia publish clean; the Daemon does not use DataGrid). A new line needs the owner's OK.

| Rule | Example | Check |
|---|---|---|
| The publish prints only warnings that the list names | A new Jint code fails the test until the owner agrees | `AotWarningTests.Publish_warns_only_known` |
| Every list line names a test that exists | `Js_runs_like_jit` | `AotWarningTests.Known_lines_name_tests` |
| The Core probe exe publishes with only the warnings of the same list; it behaves like the JIT, including the update-check log line (ZLogger formats an enum hole through reflection under AOT, so log `enum.ToString()`) | A new warning in `DevTools.Daemon.Core` or `DevTools.Update` fails the test | `CoreAotTests.Publish_warns_only_known`, `CoreAotTests.Core_runs_like_jit` |
| The Daemon exe publishes with only the warnings of the same list, and its publish folder holds the exe and the Avalonia native libraries only | A warning from Avalonia or the HandyControl fork fails the test | `DaemonAotTests.Publish_warns_only_known`, `DaemonAotTests.Natives_sit_beside_exe` |
| `PublishAot` finds the C++ linker without a developer prompt | `props/NativeAot.targets` adds the Visual Studio Installer folder to `PATH` for the build process only | `StdioExeTests` (publish succeeds) |

## Docs

| Rule | Example | Check |
|---|---|---|
| Every rule names a check that exists | `RuleTableTests` reads this table | `RuleTableTests.RulesNameRealChecks` |

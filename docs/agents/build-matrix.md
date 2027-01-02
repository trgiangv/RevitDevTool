# Build Matrix

## Source Of Truth

- Solution: `RevitDevTool.slnx`.
- Build pipeline: `build/Program.cs` and `build/Modules/*`.
- Required SDK: `global.json`.

## Supported Host Configurations

| Autodesk year | Configuration suffix | Target framework |
|---------------|----------------------|------------------|
| 2022 | `Autodesk.2022` | `net48` |
| 2023 | `Autodesk.2023` | `net48` |
| 2024 | `Autodesk.2024` | `net48` |
| 2025 | `Autodesk.2025` | `net8.0-windows` |
| 2026 | `Autodesk.2026` | `net8.0-windows` |
| 2027 | `Autodesk.2027` | `net10.0-windows` |

Valid modes are `Debug` and `Release`, so full names look like `Debug.Autodesk.2025`.

Host `#if` symbols are generated in `props/Revit.targets` and `props/AutoCad.targets`
from `SupportedRevitVersion` / `SupportedAutoCadVersion` (2022–2032 listed;
future years are no-ops until `Directory.Build.props` sets that year).
Building year *Y* defines `REVIT` / `AUTOCAD`, `REVIT{Y}` / `AUTOCAD{Y}`, and
`{HOST}{year}_OR_GREATER` for each listed year from the minimal (default 2022)
through *Y*. Override `RevitVersionMinimal` / `AutoCadVersionMinimal`, or set
`DisableImplicitRevitDefines` / `DisableImplicitAutoCadDefines` to skip.

## Commands

- Focused host compile and deploy: [`scripts/build-host.ps1`](#host-build-script).
- `build/` takes `<target> <product>`; run `dotnet run --project build` for the list. Products: `daemon`, `addin`, `nettest`, `pytest`. Releases: [release.md](release.md).
- Add-in bundle: `dotnet run --project build -- compile addin`, then `pack addin`, into `output/addin`.
- Daemon: `dotnet run --project build -- pack daemon` into `output/daemon` (Velopack).
- TestAdapter NuGet: `dotnet run --project build -- pack nettest` runs `PackTestAdapterModule` (restore, pack; the csproj builds the MTP projects and framework runtimes and publishes the TestRunner into `tools/runner`). See `docs/architecture/Testing/README.md`.
- `ci <product>` compiles and runs the product's tests, as `ci.yml` does. The TestRunner ships only in the TestAdapter package.
- Each test project belongs to one product: the one with the smallest closure that holds every `source/` project the test builds, so one CI run runs it once. A test whose sources span products runs in each product it references. `.github/product-paths.yml` lists only the tests a product owns.
- `test <product>` builds its test projects in one MSBuild call per configuration through `output/tests/<product>.<configuration>.proj` (`Debug`, or the newest `Debug.Autodesk` on one node for tests that reach a host), then runs them one at a time with `--no-build`.
- The add-in compile builds the solution with `-t:RevitDevTool;ACadDevTool`, so only the host projects and their references build, with the solution's configuration mapping.
- On one machine host versions stay sequential. Shared projects are solution-mapped to `Debug`/`Release`, so later host versions reuse `bin/<Debug|Release>/<tfm>`.
- Targets are stages: `compile`, `test`, `ci` (compile + test), `pack`, `release` (all three). The add-in compile empties the host `bin/<configuration>` folders first, then collects each host version into `output/hosts/<v>`: `shared` (files both hosts publish, byte-identical) and one folder per bundle (`RevitDevTool.bundle`, `AcadDevTool.bundle`), and writes `output/hosts/<v>.version` with the version it stamped. It refuses a host whose DLLs call an init setter that the shipped DLL does not have, which means a package lost its build for that target framework ([0084](../decisions/0084-net8-binds-init-setters-with-cecil.md)). `pack addin` builds one bundle per host from `shared` plus that host's folder (0061), only from `output/hosts`, at that version, and refuses when a `Release.Autodesk.*` host version is missing or was compiled at another version, so run `compile addin` first.
- `ci.yml` runs each add-in host version on its own runner instead; jobs, caches, and timing are in [ci.md](ci.md). `release.yml` still runs `release addin` on one runner.
- NUnit, TUnit, and MSTest host packaging builds those runtime projects with `Debug` or `Release`, not `*.Autodesk.YYYY`.
- `CompileBaseModule` builds the first release configuration. `CompileExpandModule` builds the later years, still one at a time. Bundle creation waits for every year.
- The add-in compile of `build/` sets `DeployAddin=false` and `PublishAddin=true`. `Revit.targets` and `AutoCad.targets` both read those two properties; each project imports only one of those files. The bundle zips are packed from `output/hosts`, so `build/` does not copy into `%AppData%\Autodesk\ApplicationPlugins`. A local deploy puts Revit into `RevitDevTool.bundle` and AutoCAD into `AcadDevTool.bundle`, each with its template from `props/<bundle>/PackageContents.xml`. Local host deploy stays `scripts/build-host.ps1`.

## DevTools.Daemon and DevTools.Mcp

`DevTools.Daemon` is the tray application (Avalonia with the HandyControl Avalonia fork) that runs
outside the hosts and connects them to the gateway. `DevTools.Mcp` is the stdio MCP server. Both
publish as Native AOT for `net10.0-windows` / `win-x64`
([0083](../decisions/0083-daemon-and-mcp-stdio-native-aot.md)); the publish needs the Visual Studio C++ tools.

| Command | Result |
|---------|--------|
| `dotnet publish source/DevTools.Daemon -c Release` | Publishes to `bin/Release/net10.0-windows/win-x64/publish` |
| `dotnet publish source/DevTools.Daemon -c Release -p:DeployDaemon=true` | Also stops the running Daemon and copies the exe and its native libraries to `%AppData%\Autodesk\ApplicationPlugins\RevitDevTool.bundle\Contents\` |
| `dotnet publish source/DevTools.Mcp -c Release -r win-x64 -p:DeployMcp=true` | The same for `DevTools.Mcp.exe` |
| `dotnet run --project build -- ci daemon` | Builds the product, then runs its tests |
| `dotnet run --project build -- pack daemon` | Packs it with Velopack into `output/daemon` |

## DevTools.TestRunner

`DevTools.TestRunner` is the host-test CLI (`DevTools.TestRunner.exe`). It locates/reuses Revit or AutoCAD pipes. It ships only inside `RevitDevTool.TestAdapter` at `tools/runner/` (the csproj `PackTools` target publishes it during `dotnet pack`); no command deploys it to the bundle or the Velopack folder.

### Build Characteristics

- Target: `net10.0-windows` / `win-x64` (major in `props/TestingRuntime.props`)
- Framework-dependent single-file, `RollForward=Major`
- Properties: `PublishSingleFile=true`, `SelfContained=false`

## Host build script

`scripts/build-host.ps1` stops the selected host years, then builds and deploys them. Years run one after another. Other running years stay up. The parameter is `-HostApp` (one dash). `-HostApp` and `-Year` are required: without both, the script stops with an error and does nothing.

| Parameter | Values | Default |
|-----------|--------|---------|
| `-HostApp` | `Revit`, `AutoCAD`, or both (`Revit,AutoCAD`) | required |
| `-Year` | `all`, or one or more of `2022`–`2027` (`2024,2025`) | required |
| `-Mode` | `Debug` or `Release` | `Release` |

For each year the script stops only processes whose install folder is `Revit {year}` or `AutoCAD {year}`, then builds:

| `-HostApp` | What is built |
|------------|----------------|
| `Revit` | `source/RevitDevTool/RevitDevTool.csproj` |
| `AutoCAD` | `source/AcadDevTool/ACadDevTool.csproj` |
| both | `RevitDevTool.slnx` once, which deploys both add-ins |

Configuration is `{Mode}.Autodesk.{Year}`.

```powershell
scripts/build-host.ps1 -HostApp Revit -Year 2025 -Mode Debug
scripts/build-host.ps1 -HostApp Revit,AutoCAD -Year 2025,2026
```

After the deploy, the script runs `pack nettest` once when `output/nettest` has no TestAdapter package, or the
package is older than the latest commit or uncommitted change in its sources (the `source/`, `props/` and
`Directory.*` paths of `nettest` in `.github/product-paths.yml`). An old local package makes sample and live tests
fail against the new add-in.

A direct `dotnet build` on a `UseRevit` / `UseAutoCad` project still deploys, and fails if that host year is running. Use `build-host.ps1`, or pass the compile-only props from `.agents/skills/build/SKILL.md` (shared `DevTools.*` need neither). `Clean` removes the whole AppData bundle of that host.

## ILRepack

ILRepack lives in `props/ILRepack.targets` (imported for every project). Opt in
with `ILRepackable=true` and list loose DLLs in `RepackBinariesExcludes`. The
driver adds the `ILRepack` PackageReference when that flag is true. DLLs whose
types must win a `/union` collision go first through `RepackBinariesPriority`. On net48 `System.Memory` and its
dependencies stay loose too: IronPython needs them, and the host ships an older version. A net48 build fails with
`RPL001` when the merged output does not load. Policy for `/union`, Polyfill, and isolated ALC:
[0019](../decisions/0019-ilrepack-and-polyfill-isolated-alc.md).
`DevTools.TestAdapter` opts in the same way (`ILRepackable` on every TFM,
`RepackBinariesShared` for `DevTools.Testing.Abstractions.dll`); consumers of
`RevitDevTool.TestAdapter` do not.

Scintilla natives stay under `runtimes/win-x64/native/` and
`runtimes/win-arm64/native/` (not output root). `ZLogger.Scintilla` deploys them on
every TFM, net48 included, and leaves out `win-x86`; set `ScintillaNativeRuntimes`
to change the list. No direct `Scintilla5.NET` reference is needed.

### Merge log

`/union` makes `ILRepack.exe` print `WARNING:` lines on stdout for duplicate
resources and for members it did not carry over. They are tool chatter, not build
warnings (MSBuild reports `0 Warning(s)`); `RepackAddinFiles` logs them at low
importance, so the default build shows only `Repacking <dll>`. Re-read them with
`dotnet build -v detailed`.

## Compatibility

Any shared `DevTools.*` change can affect every target framework. Polyfill covers
missing BCL APIs on every TFM (`ThrowIfNull` via `PolyArgumentExceptions`). Compile
with `.agents/skills/build/SKILL.md` (multi-TFM `Debug`, or Autodesk 2022, 2025, and
2027 for host API projects). Avoid a newer BCL API only when the compile fails and
no Polyfill or helper exists.

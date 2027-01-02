# Changelog

All notable changes to `RevitDevTool.TestAdapter` are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [0.6.0]

### Breaking

- Needs the RevitDevTool `4.0.0-beta.12` add-in or later (`testing.runtime` 3). An older add-in, or an older adapter on a newer add-in, stops the run with one sentence that names the update.

### Changed

- In TUnit and MSTest every unfinished `await` in a test gives the host its thread back, so the host can draw a view, raise events, or run an external event before the test goes on. A test that leaves a transaction open across an `await` fails.
- Built against `NUnit` 5.1.0 and `TUnit` 1.96.0, which are now the oldest versions that build. `MSTest` stays at 4.5.3.

### Fixed

- TUnit and MSTest report each result when its test ends, as NUnit does. They reported all results after the last test, so `PerTestTimeout` limited the whole run and one hanging test lost every other result.
- When a run stops early, a selected test that had already ended keeps its own result.
- An MSTest project whose types use host types (a class that implements a host interface, a lambda that holds a host enum) lists its tests. Discovery outside the host stopped with `Test discovery failed`.
- An MSTest test class that cannot load outside the host fails the listing with its name and the missing DLL. MSTest left it out without a message.
- The init setter repair of a net8 WPF test project no longer stops the build with `Failed to resolve System.Windows.Threading.DispatcherPriority`.

## [0.5.0]

### Added

- MSTest 5 works in net10.0 and .NET Framework test projects. It has no net8 build, so a net8.0 project that references it stops the build; use MSTest 4 there.

### Changed

- The build stops on a framework older than the adapter was built against (`NUnit` 5.0.0, `TUnit` 1.95.10, `MSTest` 4.5.3) and names the version to update to. Such a version never ran: it failed with `Could not load file or assembly`, although the 0.4.0 notes said that any version runs. Any newer version is accepted.

### Fixed

- TUnit and MSTest test bodies, setup and cleanup methods, and test class constructors run on the host API thread. They ran on a thread-pool thread, where Autodesk API calls could fail or crash the host.
- A cancelled run ends as aborted, not as an error, and a TUnit test that was still running is reported as cancelled.
- A host that the test run started no longer keeps the caller's output open. `dotnet run | tee` and CI steps end with the test run, not when the host closes.
- A net8 test project can use a package without a net8 build, such as Microsoft Testing Platform 3. The build repairs init setter calls in the test output that would throw `MissingMethodException`; `FixInitSetters=false` turns it off.

### Upgrade

- Raise `TUnit` to 1.95.10 or later. Version 0.4.0 of the adapter was built against 1.95.7.

## [0.4.0]

### Breaking

- Needs the RevitDevTool `4.0.0-beta.10` add-in or later (`testing.runtime` 2). An older add-in, or an older adapter on a newer add-in, stops the run with one sentence that names the update.
- Run tests with `dotnet run --project <proj>` or the built exe. The package no longer sets `TestingPlatformDotnetTestSupport`. `dotnet test` needs `"test": { "runner": "Microsoft.Testing.Platform" }` in `global.json`.

### Changed

- No framework version rule: any NUnit, TUnit, or MSTest version builds and runs. The build no longer stops on a lower version or another major. If a member the runtime uses changed, the run stops with one sentence that names the framework version found and the version the runtime was built against.
- `PerTestTimeout` no longer scales with the test count. The host must start the run within it; after that it is the longest wait between two host events. A run that never starts names a dialog open in the host as the likely cause.
- A cancel closes the runner's pipe, and the host stops the run at the next test. A second run while one is in progress fails at once with `Host testing session is busy.` Host test projects run one after another.
- Built against `NUnit` 5.0.0, `TUnit` 1.95.7, and `MSTest` 4.5.3 on Microsoft Testing Platform 2.5.3. These are not minimum versions.

### Added

- `--pid <n>` (or `HostPid`) runs the tests in that running host process. Without it the oldest matching host is reused, as before.
- A `--pid` or `HostPid` run never launches a host. It stops with one sentence when that process is not a running host of the `HostName` and `HostVersion`, when the value is not a positive process id, or when it is combined with `ForceLaunch`.

### Fixed

- A cancel sent before the test runner is ready is no longer lost: the adapter creates the cancel event before it starts the runner.
- Mapping NUnit results onto discovered tests takes time linear in the test count.
- A test that loads WPF content from the DevTools.UI theme no longer fails in the host with a `XamlParseException`. The host now binds DevTools.UI to its own loaded copy instead of a second copy from the test output.
- An Inconclusive result is reported as skipped, and an Inconclusive `[Explicit]` NUnit test shows its own message.

## [0.3.0]

### Changed

- The TestRunner ships inside the package under `tools/runner`. The adapter no longer looks for a runner in the RevitDevTool install folder.
- The NUnit, TUnit, and MSTest runtimes come from the RevitDevTool add-in. The package keeps only the test host side.
- The framework versions the runtimes were built against are `NUnit` 5.0.0, `TUnit` 1.81.10, and `MSTest` 4.5.2. A newer version with the same major works.

### Requirements

- The RevitDevTool `4.0.0-beta.8` add-in or later. An older add-in stops the run with a sentence that says to update it.
- The .NET 10 runtime or later on the machine that runs `dotnet test`.

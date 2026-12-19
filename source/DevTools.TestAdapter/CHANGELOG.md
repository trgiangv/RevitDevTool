# Changelog

All notable changes to `RevitDevTool.TestAdapter` are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Changed

- No framework version rule: any NUnit, TUnit, or MSTest version builds and runs. The build no longer stops on a lower version or another major. If a member the runtime uses changed, the run stops with one sentence that names the framework version found and the version the runtime was built against.
- Run tests with `dotnet run --project <proj>` or the built exe. The package no longer sets `TestingPlatformDotnetTestSupport`. `dotnet test` needs `"test": { "runner": "Microsoft.Testing.Platform" }` in `global.json`, and host test projects run one after another.

### Added

- `--pid <n>` (or `HostPid`) runs the tests in that running host process. Without it the oldest matching host is reused, as before.
- A `--pid` or `HostPid` run never launches a host. It stops with one sentence when that process is not a running host of the `HostName` and `HostVersion`, when the value is not a positive process id, or when it is combined with `ForceLaunch`.

### Fixed

- A cancel sent before the test runner is ready is no longer lost: the adapter creates the cancel event before it starts the runner.
- Mapping NUnit results onto discovered tests takes time linear in the test count.
- A test that loads WPF content from the DevTools.UI theme no longer fails in the host with a `XamlParseException`. The host now binds DevTools.UI to its own loaded copy instead of a second copy from the test output.

## [0.3.0]

### Changed

- The TestRunner ships inside the package under `tools/runner`. The adapter no longer looks for a runner in the RevitDevTool install folder.
- The NUnit, TUnit, and MSTest runtimes come from the RevitDevTool add-in. The package keeps only the test host side.
- The framework versions the runtimes were built against are `NUnit` 5.0.0, `TUnit` 1.81.10, and `MSTest` 4.5.2. A newer version with the same major works.

### Requirements

- The RevitDevTool `4.0.0-beta.8` add-in or later. An older add-in stops the run with a sentence that says to update it.
- The .NET 10 runtime or later on the machine that runs `dotnet test`.

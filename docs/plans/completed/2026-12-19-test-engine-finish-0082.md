# Test engine finish (0082)

Branch `update/test-engine`. Decision: [0082](../../decisions/0082-test-engine-core-contract-and-dotnet-run.md).
Goal: finish the test engine and merge to `develop`.

## Status

Completed. Merged to `develop` on 2026-12-20 (pull request 13) and shipped the same day in `nettest` 0.4.0 and
`addin` 4.0.0-beta.10. No record of the P8 live run (repeated runs and cancel on one Revit process) was found.

## Baseline

- Package bumps: Microsoft.* 10.0.16 (11.x has no net8 asset for System.Text.Json), MTP 2.5.3,
  MSTest.Sdk 4.5.3, TUnit 1.95.7. NUnit stays at 5.0.0, the latest stable.

## Phases

Each phase builds the touched projects, runs their focused tests with
`dotnet run --project tests/<proj>`, and runs `scripts/format-lint.ps1` once.

| # | Scope | Files | Proof | Ships in |
|---|-------|-------|-------|----------|
| P1 | Drop the framework version rule (0082 §1) | adapter `build/*.targets` `CheckFrameworkVersion`, `RuntimeCompatChecker`, `FrameworkVersion`, the bind failure sentence, `RuntimeManifest` users | TestAdapter.Tests, Testing.Host.Tests, Testing.Transport.Tests; a consumer below the old floor builds | nettest + addin |
| P2 | `dotnet run` standard (0082 §2) | `global.json`, `samples/ricaun.NUnit.SampleTests/global.json`, `RevitDevTool.TestAdapter.props`, docs and skills listed in 0082 Follow-Up | `scripts/test-adapter-matrix.ps1`; samples run with `dotnet run` | nettest |
| P3 | One-pass generation and cleanup (0082 §3) | `Testing.Host/Loading/TestingGenerationStore.cs`, `Generation/TestingGenerationPublisher.cs`, `TestingGenerationFiles.cs`, `TestingGenerationPlan.cs`, `FrameworkProvider.cs` | Testing.Host.Tests; stopwatch on `Build` before and after with a large test output; live repeat run on one host | addin |
| P4 | Early cancel (0082 §4) | `Testing.Transport/ProcessTestRunnerClient.cs`, `TestingProtocol.cs`, `TestRunner/RunnerCommands.cs` | TestRunner.Tests, Testing.Transport.Tests | nettest |
| P5 | Retire a failed session (0082 §4) | `Testing.Host/TestingRequestHandler.cs`, `TestingCancellation.cs` (delete), `Runtime/TestingRuntimeSessionManager.cs` | Testing.Host.Tests | addin |
| P6 | Oversize response error (0082 §4) | `DevTools.Execution/External/DevToolsPipeServer.cs` (shared with pytest: see `docs/agents/host-boundaries.md`) | Execution tests; pytest bridge unchanged | addin |
| P7 | Linear NUnit mapping (0082 §4) | `NUnit.MTP/NUnitTestRunMapper.cs`, `NUnitIdentityIndex.cs`, `TestAdapter/TestFramework.cs`, `TestNodeProperties.cs` | NUnit.MTP.Tests, TestAdapter.Tests | nettest |
| P9 | Legacy removed before 4.0.0 (0082 §5): timeout, one cancel path, busy reservation, MSTest list per generation, runner collapse, NUnit calling-thread only, `testing.runtime` 2 | Transport, TestRunner, Testing.Host, Testing.Abstractions (+ `PublicAPI.*`), NUnit/MSTest runtimes, TestAdapter | All testing test projects; matrix | nettest + addin |
| P8 | Live proof (after P9) | NUnit, TUnit, MSTest samples on one long-lived Revit process, repeated runs, cancel early and mid-run | `revit-test` skill, `docs/agents/host-testing.md` | — |

P1, P2, P4, P7 touch nettest only (pack). P3, P5, P6 need an add-in deploy.

## Open

- Net48 add-in load after each merge (the last net48 break came from a merge).

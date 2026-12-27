# 0082 Test Engine: Core Contract Only, `dotnet run`, One-Pass Generations

Date: 2026-12-19

## Status

Accepted. Amends [0060](0060-framework-runtime-shims-ship-with-nettest.md): it
removes the framework version rule (§2 second row, the floor in §3, §4 steps 3
and 4, §7, the floor in §9 and §10). Everything else in 0060 stays, including the
`testing.runtime` range, the bind failure sentence (§4 step 6), one NUnit copy per
host process (§5), and add-only `Testing.Abstractions` (§8).
[Plan](../plans/completed/2026-12-19-test-engine-finish-0082.md).

> Amended 2026-12-26: the build stops on a framework older than the manifest
> `version` (`CheckFrameworkPackage`). Any newer version, another major included, is
> still accepted. Reason: §1 says a runtime runs on whatever framework the user
> references. Only newer versions do. Our DLLs reference the framework assembly
> version they were built against, and .NET does not bind to a lower one, so an older
> framework fails with `Could not load file or assembly` before any sentence of ours.
> Moving a repo pin raises the lowest version for consumers of the next adapter only:
> the runtimes ship in the adapter package, so no add-in release is involved. Seen on net10 and net48 with NUnit 4.6.0, TUnit 1.95.9 and MSTest 4.5.2.

## Context

- 0060 requires the user's framework to have the same major as, and be no lower
  than, the version a framework runtime was built against. A framework release
  with no change to what our runtime uses still fails that check. Every pin move
  raises the floor for every consumer: the MTP 2.5.3 / TUnit 1.95.7 bump would
  reject TUnit 1.81–1.95 users, and an NUnit 5.1 pin would reject 5.0.0, the only
  stable 5.x. The check guards versions, not breaks. The real break, a framework
  member our runtime uses that is gone or changed, is already caught and turned
  into one sentence by the bind failure rule.
- On the .NET 10 SDK, `dotnet test` without `"test": {"runner":
  "Microsoft.Testing.Platform"}` in `global.json` fails the build ("Testing with
  VSTest target is no longer supported..."), with or without
  `TestingPlatformDotnetTestSupport` (spiked with MSTest 4.5.3 / MTP 2.5.3). The
  package cannot ship a `global.json`. `dotnet run --project` and the built exe
  need no key. Repo CI (`TestProductModule`) already runs `dotnet run --no-build`.
  `TestingPlatformCommandLineArguments` applies to `dotnet run`, not to a direct
  exe start.
- A review of the engine (2026-12-19) found where the time and risk are. The
  process and pipe hops are cheap. The cost is the generation build, and four
  correctness gaps sit in cancel, session reuse, and the pipe response.

## Decision

### 1. The only contract between our pieces and a test framework is what our runtime uses

- The package ships the adapter, the testhost siblings
  `DevTools.{NUnit,TUnit,MSTest}.MTP.dll`, the framework runtimes with their
  manifests, and the runner. It has no dependency on a framework package and no
  framework version rule.
- No build check and no host check compare framework versions. A framework
  runtime runs on whatever framework the user references. If a member it uses is
  gone or changed, the bind failure sentence of 0060 §4 step 6 names the framework
  version found and the version the runtime was built against.
- The manifest keeps `version` only as the "built against" text of that sentence.
- Kept checks, each a real requirement: the `testing.runtime` range (kernel ↔
  runtime), one NUnit file version per host process, and `TestingFramework=tunit`
  needing the `TUnit` package.
- Repo pins (`Directory.Packages.props`, `global.json` `MSTest.Sdk`) follow the
  latest stable release. They are what we build and test against, and moving one
  asks nothing of consumers. Prereleases are not pinned.

### 2. `dotnet run` is the one documented command

- Tests run with `dotnet run --project <proj> [-c <config>] [-- <MTP options>]`,
  or the built exe. IDE Test Explorer is unchanged (server mode).
- Remove `test.runner` from the root `global.json` and delete
  `samples/ricaun.NUnit.SampleTests/global.json`, which only switched it back.
- Remove `TestingPlatformDotnetTestSupport` from the package props: it no longer
  changes anything. Fix the `TestingPlatformCommandLineArguments` comment: it
  applies to `dotnet run`.
- Docs say one sentence about `dotnet test`: a consumer may add the `global.json`
  key. Host test projects run one after another, because a second runner meets a
  busy host.

### 3. A generation is built in one pass and cleaned up

- `TestingGenerationStore.Build` compares the plan's files (relative path, length,
  last write time) with the stamp of the last manifest of that assembly. Equal,
  with the published folder still there, returns that manifest without reading
  file content.
- Otherwise each file is copied once while the same bytes feed the hash. The
  sources' length and write time are checked again at the end, then the
  generation is reused or published by id. The repeated hash passes, the
  validation of published folders, and `TestingGenerationCorruptionException` go.
- Generations live under a folder per host process, removed when the store is
  disposed. Folders of processes that no longer run are removed at start. Folders
  of live processes are never removed by age.

### 4. Correctness fixes

- **Early cancel:** the adapter creates the runner's cancel event before it starts
  the runner, and the runner opens the same event. A cancel before the runner is
  ready is no longer lost.
- **Failed session:** when a provider throws anything other than
  `ArgumentException` or `TestingRuntimeIncompatibleException`, the session manager
  retires that session, and the next run builds a new one. The handler's
  `TestingCancellation` state, the Poisoned stop, and their helpers are deleted.
  No wire or `Testing.Abstractions` change.
- **Oversize response:** when the pipe server cannot write a response (over
  `MaxFrameBytes`), it writes a short error response with one sentence, so the
  runner does not wait out the request budget.
- **NUnit result mapping:** the identity index is built once per run and looked
  up by id, so mapping stays linear in test count.

### 5. Legacy removed before 4.0.0

No `addin` release is stable yet, so the cross-product surface is cut now instead
of carried. `testing.runtime` moves to `current = min = 2`; a beta adapter or add-in
on the other side stops with the 0055 §4 sentence. `PublicAPI.Shipped.txt` is reset
to the new surface (it is the baseline until the first stable `addin`, 0060 §8).

- **Timeout:** no budget scaled by test count. The host must start the run within
  `PerTestTimeout`; a host that never starts it (a modal dialog on the main thread)
  fails with one sentence that names that cause. After the start, `PerTestTimeout`
  is the longest allowed gap between events from the host. `RequestTimeoutSeconds`,
  `ScaleForRun` and `ScalePerTestTimeoutSeconds` go.
- **Cancel:** one path. The runner closes the pipe, and the disconnect cancels the
  run token the runtime session already receives. `testing/cancel`,
  `TestCancelResponse`, the session `Cancel` members, `_activeRuns` and
  `_pendingCancelRunId` go. The adapter → runner cancel event (§4) stays.
- **Busy:** the host reserves the run before it queues it on the main thread. A
  second run gets the busy sentence at once.
- **MSTest:** the `--list-tests` result is kept per generation instead of listed
  before every id run.
- **Runner:** events are written in order on one path; `RunnerCommandContext`
  stops copying `TestHostOptions`; single-caller abstractions (`ITestCoordinator`
  generic execute, `ExecutionResult<T>`, `TestRunSession`) collapse into their
  caller.
- **NUnit:** the worker-thread run path and its poll loop go; the host always runs
  NUnit on the calling thread.
- Leftover folders of earlier builds (`%TEMP%\DevTools.<Framework>\<id>`) are not
  migrated or cleaned by code.

### 6. Not decided here

- MTP 3.0, which drops .NET 8/9 assets, against net8 Revit 2025/2026 testhosts.

## Alternatives Considered

1. **Keep the 0060 floor and move pins rarely.** Pins would lag, and every move
   would still reject consumers for a version difference that breaks nothing.
2. **Keep the major check only.** A new major that keeps what our runtime uses
   would still be rejected, and one that removes it is already named by the bind
   failure sentence.
3. **Keep `dotnet test` as the documented command.** It needs a `global.json` key
   the package cannot provide, and it parallelizes modules, which a single host
   cannot serve.
4. **Delete published generations by age.** On .NET, loaded files are not locked,
   so another running host could lose a generation it still resolves from.

## Consequences

Positive:

- A framework update needs nothing from us unless it changes what our runtime
  uses, and then the user gets one sentence.
- Pin moves are free for consumers, so the repo can stay on the latest stable.
- One command works without repo configuration, in this repo and for consumers.
- A repeat run on an unchanged output reads no file content on the host thread,
  and `%TEMP%` no longer grows.

Tradeoffs:

- A framework version that changes behavior without changing a member our runtime
  binds is not caught before the run.
- A file rewritten with the same length and write time is not seen as changed. A
  build always changes the write time.
- Generation corruption and handler cancel-state tests go away with the code.

## Follow-Up

- Update `docs/architecture/Testing/README.md`, `docs/product/host-testing.md`,
  `docs/agents/host-testing.md`, `.agents/skills/revit-test/**`,
  `source/DevTools.TestAdapter/README.md` and `CHANGELOG.md` with the plan's phases.

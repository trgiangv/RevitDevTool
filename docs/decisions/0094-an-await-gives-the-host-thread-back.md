# 0094 An Await Gives The Host Thread Back

Date: 2026-12-30

## Status

**Proposed 2026-12-30.** Proven with MSTest in Revit 2024, 2025 and 2026, and with TUnit in Revit 2026. Not run in a host yet:
AutoCAD, and an older adapter against a newer add-in. Builds on
[0060](0060-framework-runtime-shims-ship-with-nettest.md) and
[0082](0082-test-engine-core-contract-and-dotnet-run.md).

## Context

A test run was one external event from the first test to the last. The host could do nothing
in between: a view that a test opened was not drawn, and an external event that a test raised
never came. Tests had to split a flow over several runs.

TUnit and MSTest already run their engine on the thread pool and send only test code to the
host thread, so the engine does not need the thread while a test waits.

## Decision

1. Every unfinished `await` in a TUnit or MSTest test ends the turn. There is no second API and
   no grace time: a time limit would make the result depend on speed.
2. Between two tests, when no test waits, the thread is kept.
3. The next turn is never inside the current one. In Revit it is a new external event.
4. No transaction may be open across an `await`. The host looks before it gives the thread
   back. If one is open it keeps the thread, lets the test close it, and fails the test.
5. NUnit runs on the calling thread and stays as it is.
6. The runtime contract goes from 2 to 3 on both sides, with no fallback. An older adapter or an
   older add-in is refused with the sentence that names the one to update.
7. With `REVITDEVTOOL_TESTING_ONLY=1` the add-in starts only its test pipe, so a test assembly
   can bring the only copy of the libraries it tests.

8. MSTest and TUnit report each result when its test ends, so the per-test timeout measures the
   silence between two results, and a hanging test loses only its own result.

## Consequences

- One test can open a view, wait, and read what the host drew, or raise an external event and
  wait for it.
- Between two turns the host is live. Its own events, other add-ins, and the user can act.
- An open transaction group is not reported. Revit ends it when the turn ends.
- Dialogs and failures are answered automatically only inside a turn.
- A test that waits for the host with an open transaction holds the thread until the per-test
  timeout.

# Pytest Bridge

Local pytest collects. The host runs tests over `DevTools_{Host}_{Version}_{PID}` (`BridgeMessage`). Not `DevToolsMcp_*`.

Client plugin: `source/RevitDevTool.PyTest`. How to write tests: `.agents/skills/revit-pytest/SKILL.md`.

## Files

| Path | Role |
|------|------|
| `External/Handlers/PytestRequestHandler.cs` | `tests/run` |
| `External/Handlers/IpyTestRequestHandler.cs` | `ipytests/run` |
| `External/Testing/PytestExecutionService.cs` | in-host `PytestRunner.py` |
| `External/Testing/IpyTestExecutionService.cs` | in-host `IpyTestDriver.py` (pyRevit, else embedded 3.4) |
| `External/Testing/PytestDependencyService.cs` | PEP 723 via active provider — **CPython `tests/run` only** |
| `External/Testing/PytestContracts.cs` | wire models |
| `Resources/scripts/PytestRunner.py` | `pytest.main(--capture=sys)` |
| `Resources/scripts/IpyTestDriver.py` | unittest, dialect 2.7 ∩ 3.4 |
| `Resources/scripts/SetupRevit.py` / `SetupAcad.py` | host builtins |

## Flow

```mermaid
flowchart LR
    Plugin[plugin collect] --> Pipe["DevTools_* pipe"]
    Pipe --> CPython["tests/run\nPEP 723 then pytest.main"]
    Pipe --> IPy["ipytests/run\nunittest, no pixi"]
    CPython --> Plugin
    IPy --> Plugin
```

`test_*_ipy.py` is pytest routing only. Host unittest does not care about that name. Policy: [0026](../../decisions/0026-ironpython-unittest-script-execution.md).

## Rules

- `PytestRunner.py` must start with `from __future__ import annotations`. `import pytest` is inside `_run()` so a missing package becomes a JSON error; annotations must not evaluate `pytest` at exec (Python 3.13 `NameError: name 'pytest' is not defined`). On Python 3.14, pluggy 1.6 evaluates hook annotations during `pytest.main`; the runner keeps those annotations as strings for that call, then restores `inspect.signature`.
- Guard `Suppress` for the whole run.
- PEP 723 on CPython `conftest.py` / `test_*.py` only — never on `test_*_ipy.py`.
- Capture: CPython `--capture=sys` + restore `print` onto `sys.stdout`; IPy per-test tee. No session StringIO.
- IPy: no f-strings; never assign to the name `print`. `sys.path` includes the test dir up to workspace.
- Lease + mutex: `host + version + workspace`. One pytest process. Mixed `test_*.py` + `test_*_ipy.py` under one conftest is fine.
- `--maxfail=N` forwarded verbatim. Local stop is pytest Session. IPy: driver `shouldStop` in-file, C# loop across files.
- Pipe wait: CPython `per_test × N + launch_timeout`; IPy `per_test × N`.
- CPython `tests/run` uses the same `PythonInitializer` as scripts (host-attach + uv sidecar; PEP 723 via `PytestDependencyService` on the active provider).
- `ExecuteAsync` does not take the pipe-disconnect token (breakpoint can park later runs).

## Wire

Same request for both methods: `workspace_root`, `test_root`, `nodeids`, `pytest_args`. IPy response may set `engine` to `pyrevit` or `embedded`.

Contracts: `PytestContracts.cs` ↔ `models.py`, held together by the golden fixtures in
`source/RevitDevTool.PyTest/tests/golden/` (`GoldenWireTests` in C#, `test_golden.py` in Python). A wire
change edits the fixtures and both sides in one PR. A missing `engine` reads as `""` in C# and `None` in
Python; the fixtures set it.

Versions ([0055](../../decisions/0055-product-version-wire-contracts-and-satellite-compatibility.md)):
`instance/info` reports `productVersion` and `protocols.pytest { current, min }` (`PytestProtocol`), which the
client checks after connecting. Each run request carries `sender { version, protocol }`; the host rejects a
missing or non-overlapping one with one sentence. Bump `PytestProtocol` and `constants.py` `PROTOCOL_*` in
the same PR.

## Verify

- `pixi run test` in `source/RevitDevTool.PyTest`.
- `GoldenWireTests`, `PytestRunRequestParseTests`, `PytestProtocolTests`, `DevToolsPipeServerTests`, and the
  handler tests in the Execution test projects.
- In-host `PytestRunner.py` is not in headless CI: [test-matrix.md](../../agents/test-matrix.md#current-gaps).

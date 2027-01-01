"""Whole pytest runs against a fake bridge."""

from __future__ import annotations

from typing import TYPE_CHECKING
from unittest.mock import MagicMock

import pytest

from revitdevtool_pytest import plugin
from revitdevtool_pytest.bridge import HostBridge
from revitdevtool_pytest.connection import ConnectionResult
from revitdevtool_pytest.models import CaseResult, RunResponse

if TYPE_CHECKING:
    from collections.abc import Callable

    from revitdevtool_pytest.bridge import NotificationCallback

    _Run = Callable[[MagicMock], pytest.RunResult]

_PY = "def test_a():\n    pass\n"
_IPY = "import unittest\n\nclass T(unittest.TestCase):\n    def test_b(self):\n        pass\n"


def _bridge(run_tests: Callable[..., RunResponse]) -> MagicMock:
    bridge = MagicMock(spec=HostBridge)
    bridge.connected = True
    bridge.run_tests.side_effect = run_tests
    bridge.run_ipy_tests.side_effect = ConnectionError("The host closed the pipe.")
    return bridge


@pytest.fixture
def run(pytester: pytest.Pytester, monkeypatch: pytest.MonkeyPatch) -> _Run:
    monkeypatch.delenv("REVITDEVTOOL_PYTEST_DISABLE", raising=False)
    monkeypatch.delenv("TEST_RUN_PIPE", raising=False)
    pytester.makeini("[pytest]\n")

    def start(bridge: MagicMock) -> pytest.RunResult:
        monkeypatch.setattr(plugin, "ensure_bridge", lambda **_: ConnectionResult(bridge=bridge))
        return pytester.runpytest_inprocess("-p", "no:cacheprovider")

    return start


def _case(
    outcome: str = "passed",
    phase: str = "call",
    *,
    nodeid: str = "test_a.py::test_a",
    message: str = "",
) -> CaseResult:
    return CaseResult(nodeid=nodeid, outcome=outcome, phase=phase, message=message)


def _answer(*results: CaseResult) -> Callable[..., RunResponse]:
    return lambda *_, **__: RunResponse(exit_code=0, results=results)


def test_remote_failure_names_reason(pytester: pytest.Pytester, run: _Run) -> None:
    pytester.makepyfile(test_a=_PY)

    def die(*_: object, **__: object) -> RunResponse:
        raise ConnectionError("The host closed the pipe.")

    result = run(_bridge(die))

    result.assert_outcomes(failed=1)
    result.stdout.fnmatch_lines(["*The host closed the pipe.*"])


def test_ipy_failure_keeps_passed_results(
    pytester: pytest.Pytester, run: _Run, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setenv("TEST_RUN_PIPE", "ide")
    pytester.makepyfile(test_a=_PY, test_b_ipy=_IPY)

    result = run(_bridge(_answer(_case())))

    result.assert_outcomes(passed=1, failed=1)


def test_lost_response_fails_streamed_run(pytester: pytest.Pytester, run: _Run) -> None:
    pytester.makepyfile(test_a=_PY)

    def die_after_progress(*_: object, on_notification: NotificationCallback, **__: object) -> RunResponse:
        on_notification(
            "notifications/tests/progress",
            {"nodeid": "test_a.py::test_a", "outcome": "passed", "phase": "call"},
        )
        raise ConnectionError("The host closed the pipe.")

    result = run(_bridge(die_after_progress))

    assert result.ret == pytest.ExitCode.TESTS_FAILED
    result.stdout.fnmatch_lines(["*The host closed the pipe.*"])


def test_unstreamed_teardown_error_counts(pytester: pytest.Pytester, run: _Run) -> None:
    pytester.makepyfile(test_a=_PY)
    call = _case()
    teardown = _case("error", "teardown", message="teardown broke")

    def stream_call_only(*_: object, on_notification: NotificationCallback, **__: object) -> RunResponse:
        on_notification(
            "notifications/tests/progress",
            {"nodeid": call.nodeid, "outcome": "passed", "phase": "call"},
        )
        return RunResponse(exit_code=1, results=(call, teardown))

    result = run(_bridge(stream_call_only))

    assert result.ret == pytest.ExitCode.TESTS_FAILED
    result.assert_outcomes(passed=1, errors=1)


def test_xpass_does_not_fail(pytester: pytest.Pytester, run: _Run) -> None:
    pytester.makepyfile(test_a=_PY)

    result = run(_bridge(_answer(_case("xpassed", message="known bug"))))

    assert result.ret == pytest.ExitCode.OK
    result.assert_outcomes(xpassed=1)


def test_unknown_nodeid_is_named(pytester: pytest.Pytester, run: _Run) -> None:
    pytester.makepyfile(test_a=_PY)

    result = run(_bridge(_answer(_case(nodeid="tests/test_a.py::test_a"))))

    result.assert_outcomes(failed=1)
    result.stdout.fnmatch_lines(["*tests/test_a.py::test_a*"])


def test_lost_connection_is_not_skipped(pytester: pytest.Pytester, run: _Run) -> None:
    pytester.makepyfile(test_a=_PY)
    bridge = _bridge(_answer(_case()))
    bridge.connected = False

    result = run(bridge)

    assert result.ret == pytest.ExitCode.USAGE_ERROR
    result.assert_outcomes()

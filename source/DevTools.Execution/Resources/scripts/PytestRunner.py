from __future__ import annotations

import functools
import json
import os
import sys
import traceback
from pathlib import Path
from typing import TYPE_CHECKING, Any, NamedTuple, TextIO

if TYPE_CHECKING:
    from collections.abc import Callable

    import pytest

_REQUEST_JSON = "__pytest_request_json__"
_RESULT_JSON = "__result_json__"
_PROGRESS_CALLBACK = "__progress_callback__"
_LOG_FUNC = "__log_func__"

_PHASE_CALL = "call"
_PHASE_SETUP = "setup"
_PHASE_TEARDOWN = "teardown"

_OUTCOME_PASSED = "passed"
_OUTCOME_FAILED = "failed"
_OUTCOME_SKIPPED = "skipped"
_OUTCOME_ERROR = "error"
_OUTCOME_XFAILED = "xfailed"
_OUTCOME_XPASSED = "xpassed"
_OUTCOME_ERRORS = "errors"

_FAILURE_OUTCOMES = frozenset({_OUTCOME_FAILED, _OUTCOME_ERROR})
_SUMMARY_OUTCOMES = frozenset(
    {
        _OUTCOME_PASSED,
        _OUTCOME_FAILED,
        _OUTCOME_SKIPPED,
        _OUTCOME_XFAILED,
        _OUTCOME_XPASSED,
    }
)

_EMPTY_SUMMARY: dict[str, int] = {
    _OUTCOME_PASSED: 0,
    _OUTCOME_FAILED: 0,
    _OUTCOME_SKIPPED: 0,
    _OUTCOME_ERRORS: 1,
    _OUTCOME_XFAILED: 0,
    _OUTCOME_XPASSED: 0,
}


class _CollectError(NamedTuple):
    nodeid: str
    path: str
    message: str
    traceback: str

    def to_dict(self) -> dict[str, Any]:
        return self._asdict()


class _CaseResult(NamedTuple):
    nodeid: str
    outcome: str
    phase: str
    duration_ms: float
    stdout: str
    stderr: str
    message: str
    traceback: str

    def to_dict(self) -> dict[str, Any]:
        return self._asdict()


def _extract_outcome(report: pytest.TestReport) -> str:
    if report.passed and hasattr(report, "wasxfail"):
        return _OUTCOME_XPASSED
    if report.skipped and hasattr(report, "wasxfail"):
        return _OUTCOME_XFAILED
    if report.failed and report.when in {_PHASE_SETUP, _PHASE_TEARDOWN}:
        return _OUTCOME_ERROR
    return report.outcome


def _extract_message(report: pytest.TestReport) -> str:
    if hasattr(report, "wasxfail"):
        return str(getattr(report, "wasxfail", "") or "")
    if getattr(report, "longreprtext", ""):
        return report.longreprtext.splitlines()[0]
    return ""


def _summary_key(report: pytest.TestReport) -> str:
    outcome = _extract_outcome(report)
    if outcome in _SUMMARY_OUTCOMES:
        return outcome
    return _OUTCOME_ERRORS


def _build_case_result(report: pytest.TestReport) -> _CaseResult:
    return _CaseResult(
        nodeid=report.nodeid,
        outcome=_extract_outcome(report),
        phase=report.when or _PHASE_CALL,
        duration_ms=float(report.duration or 0.0) * 1000.0,
        stdout=getattr(report, "capstdout", "") or "",
        stderr=getattr(report, "capstderr", "") or "",
        message=_extract_message(report),
        traceback=getattr(report, "longreprtext", "") or "",
    )


def _log(message: str) -> None:
    import builtins

    log_func = getattr(builtins, _LOG_FUNC, None)
    if log_func is not None:
        log_func(message)


def _echo_to_log_viewer(result: _CaseResult) -> None:
    """Replay test result to Revit's Log Viewer via __log_func__."""
    if result.phase != _PHASE_CALL:
        if result.outcome in _FAILURE_OUTCOMES and result.traceback:
            _log(f"[{result.nodeid}] {result.phase} FAILED:\n{result.traceback}")
        return

    _log(f"[{result.nodeid}] {result.outcome.upper()} ({result.duration_ms:.0f}ms)")
    if result.stdout:
        _log(result.stdout)
    if result.stderr:
        _log(result.stderr)
    if result.traceback and result.outcome in _FAILURE_OUTCOMES:
        _log(result.traceback)


class _BridgePlugin:
    def __init__(self, progress_callback: Callable[[str], object] | None = None) -> None:
        self.results: list[_CaseResult] = []
        self.collection_errors: list[_CollectError] = []
        self.summary: dict[str, int] = {
            _OUTCOME_PASSED: 0,
            _OUTCOME_FAILED: 0,
            _OUTCOME_SKIPPED: 0,
            _OUTCOME_ERRORS: 0,
            _OUTCOME_XFAILED: 0,
            _OUTCOME_XPASSED: 0,
        }
        self._progress = progress_callback

    def pytest_collectreport(self, report: pytest.CollectReport) -> None:
        if not report.failed:
            return
        self.collection_errors.append(
            _CollectError(
                nodeid=getattr(report, "nodeid", ""),
                path=str(getattr(report, "fspath", "") or ""),
                message=getattr(report, "longreprtext", "") or str(report.longrepr),
                traceback=getattr(report, "longreprtext", "") or str(report.longrepr),
            )
        )

    def pytest_runtest_logreport(self, report: pytest.TestReport) -> None:
        if report.when != _PHASE_CALL and not (report.failed or report.skipped):
            return

        if report.when == _PHASE_CALL:
            self.summary[_summary_key(report)] += 1
        elif report.failed and report.when in {_PHASE_SETUP, _PHASE_TEARDOWN}:
            self.summary[_OUTCOME_ERRORS] += 1
        elif report.skipped and report.when in {_PHASE_SETUP, _PHASE_TEARDOWN}:
            self.summary[_OUTCOME_SKIPPED] += 1

        result = _build_case_result(report)
        self.results.append(result)
        _echo_to_log_viewer(result)
        self._emit_progress(result)

    def _emit_progress(self, result: _CaseResult) -> None:
        if self._progress is None:
            return
        try:
            self._progress(json.dumps(result.to_dict(), ensure_ascii=False))
        except Exception as ex:
            _log(f"[{result.nodeid}] progress was not delivered: {ex}")


def _load_request() -> dict[str, Any]:
    payload = globals().get(_REQUEST_JSON, "")
    if not isinstance(payload, str) or not payload:
        raise RuntimeError("Pytest request payload is required.")
    request = json.loads(payload)
    if not isinstance(request, dict):
        raise TypeError("Pytest request payload must be a JSON object.")
    return request


def _build_args(request: dict[str, Any]) -> list[str]:
    test_root = request.get("test_root") or ""
    if not isinstance(test_root, str) or not test_root:
        raise RuntimeError("test_root is required.")

    args: list[str] = [
        "-p",
        "no:faulthandler",
        "--disable-plugin-autoload",
        "--capture=sys",
        "-W",
        "ignore::pytest.PytestConfigWarning",
    ]
    args.extend(str(arg) for arg in request.get("pytest_args", []) if isinstance(arg, str) and arg)
    args.extend(str(nid) for nid in request.get("nodeids", []) if isinstance(nid, str) and nid)
    if not request.get("nodeids"):
        args.append(test_root)
    return args


def _prepare_paths(request: dict[str, Any]) -> tuple[str, str]:
    """Configure sys.path for the test run.

    Returns ``(test_root, saved_cwd)``. The caller restores the whole ``sys.path``.
    """
    workspace_root = request.get("workspace_root") or request.get("test_root") or str(Path.cwd())
    test_root = request.get("test_root") or workspace_root
    workspace_root = os.path.abspath(str(workspace_root))
    test_root = os.path.abspath(str(test_root))

    saved_cwd = str(Path.cwd())
    os.chdir(workspace_root)
    if workspace_root not in sys.path:
        sys.path.insert(0, workspace_root)
    if test_root not in sys.path:
        sys.path.insert(0, test_root)
    return test_root, saved_cwd


def _enable_pytest_streams() -> tuple[TextIO, TextIO, Callable[..., object]]:
    """Route ``print()`` through ``sys.stdout`` so pytest ``--capture=sys`` is per-test.

    Setup scripts replace ``builtins.print`` with Trace. Leave stdout/stderr as
    ``StdOutRedirector`` (already has ``isatty``). Restore both in ``finally`` in
    case pytest.main leaves capture installed. Do not use a session StringIO.
    """
    import builtins

    saved_stdout = sys.stdout
    saved_stderr = sys.stderr
    saved_print = builtins.print

    builtins.print = vars(sys)["__devtool__"]["print"]
    return saved_stdout, saved_stderr, saved_print


def _disable_pytest_streams(saved_stdout: TextIO, saved_stderr: TextIO, saved_print: Callable[..., object]) -> None:
    """Restore Trace-backed streams."""
    import builtins

    sys.stdout = saved_stdout
    sys.stderr = saved_stderr
    vars(builtins)["print"] = saved_print


def _success_response(exit_code: int, plugin: _BridgePlugin, test_root: str) -> str:
    return json.dumps(
        {
            "exit_code": int(exit_code),
            "summary": plugin.summary,
            "results": [r.to_dict() for r in plugin.results],
            "collection_errors": [e.to_dict() for e in plugin.collection_errors],
            "rootdir": test_root,
        }
    )


def _stopped_error(exit_code: int, request: dict[str, Any], test_root: str) -> _CollectError:
    """pytest reports a usage error only on stderr, which the host routes to the log viewer."""
    import pytest

    nodeids = ", ".join(str(nid) for nid in request.get("nodeids", []) if nid) or test_root
    message = f"pytest stopped with {pytest.ExitCode(exit_code).name} before running {nodeids}. Check that they exist."
    return _CollectError("", test_root, message, "")


def _error_response(test_root: str, ex: Exception) -> str:
    return json.dumps(
        {
            "exit_code": 1,
            "summary": _EMPTY_SUMMARY,
            "results": [],
            "collection_errors": [_CollectError("", test_root, str(ex), traceback.format_exc()).to_dict()],
            "rootdir": test_root,
        }
    )


def _guard_pluggy_annotations() -> Callable[..., object] | None:
    """Keep hook annotations as strings while pytest starts.

    pluggy 1.6 calls ``inspect.signature``, which on Python 3.14 evaluates
    deferred annotations. ``PytestPluginManager`` is imported only under
    ``TYPE_CHECKING``, so that raises ``NameError``. Python 3.13 does not.
    """
    if sys.version_info < (3, 14):
        return None
    import inspect

    import annotationlib

    original = inspect.signature
    vars(inspect)["signature"] = functools.partial(original, annotation_format=annotationlib.Format.STRING)
    return original


def _restore_pluggy_annotations(original: Callable[..., object] | None) -> None:
    if original is None:
        return
    import inspect

    vars(inspect)["signature"] = original


def _run() -> str:
    request: dict[str, Any] = {}
    test_root = ""
    saved_cwd = str(Path.cwd())
    saved_path = list(sys.path)
    saved_streams: tuple[TextIO, TextIO, Callable[..., object]] | None = None
    saved_signature = None
    try:
        request = _load_request()
        test_root, saved_cwd = _prepare_paths(request)
        saved_streams = _enable_pytest_streams()
        saved_signature = _guard_pluggy_annotations()

        import pytest

        progress_callback = globals().get(_PROGRESS_CALLBACK)
        plugin = _BridgePlugin(progress_callback)
        args = _build_args(request)
        exit_code = pytest.main(args, plugins=[plugin])
        if exit_code in (pytest.ExitCode.USAGE_ERROR, pytest.ExitCode.INTERNAL_ERROR) and not plugin.collection_errors:
            plugin.collection_errors.append(_stopped_error(exit_code, request, test_root))
        return _success_response(exit_code, plugin, test_root)
    except Exception as ex:
        return _error_response(
            test_root or request.get("test_root", ""),
            ex,
        )
    finally:
        _restore_pluggy_annotations(saved_signature)
        if saved_streams is not None:
            _disable_pytest_streams(*saved_streams)
        sys.path[:] = saved_path
        os.chdir(saved_cwd)


globals()[_RESULT_JSON] = _run()

"""Map remote host test results to pytest reports.

Pure functions — no module state, no globals. Every function receives
what it needs as explicit parameters.
"""

from __future__ import annotations

import json
import logging
import os
from collections import Counter
from dataclasses import dataclass, field
from typing import TYPE_CHECKING, Literal, cast

import pytest

from .constants import (
    BRIDGE_NOTIFY_TEST_PROGRESS,
    NODEID_SEP,
    OUTCOME_ERROR,
    OUTCOME_FAILED,
    OUTCOME_PASSED,
    OUTCOME_SKIPPED,
    OUTCOME_XFAILED,
    OUTCOME_XPASSED,
    PHASE_CALL,
    PLUGIN_NAME,
    SUITE_ITEM_NAME,
)
from .ipy_collect import IpyTestItem
from .models import CaseResult, RunRequest, RunResponse

if TYPE_CHECKING:
    from collections.abc import Sequence

    from .bridge import HostBridge, NotificationCallback

log = logging.getLogger(PLUGIN_NAME)

PytestOutcome = Literal["passed", "failed", "skipped"]
_Phase = Literal["setup", "call", "teardown"]
Streamed = dict[str, Counter[tuple[str, str]]]


def host_pytest_args(config: pytest.Config) -> list[str]:
    """Forward local ``-x`` / ``--maxfail`` to the host (CPython and IronPython)."""
    maxfail = int(getattr(config.option, "maxfail", 0) or 0)
    if maxfail:
        return [f"--maxfail={maxfail}"]
    return []


def pipe_wait_timeout_s(
    timeout_per_test: float,
    item_count: int,
    *,
    ipy: bool,
    prepare_timeout_s: float = 0.0,
) -> float:
    """Named-pipe wait for one remote run.

    CPython ``tests/run`` includes host PEP 723 prepare, so *prepare_timeout_s*
    is added. IronPython ``ipytests/run`` never installs deps — run budget only.
    """
    run_budget = timeout_per_test * max(item_count, 1)
    if ipy:
        return run_budget
    return run_budget + prepare_timeout_s


def fan_suite_results(
    items: Sequence[pytest.Item],
    results_by_nodeid: dict[str, list[CaseResult]],
) -> dict[str, list[CaseResult]]:
    """Attach host child nodeid results onto local suite collect items."""
    remapped = dict(results_by_nodeid)
    for item in items:
        if not isinstance(item, IpyTestItem) or item.name != SUITE_ITEM_NAME:
            continue
        prefix = item.nodeid.removesuffix(SUITE_ITEM_NAME)
        if not prefix.endswith(NODEID_SEP):
            continue
        fanned: list[CaseResult] = list(remapped.get(item.nodeid, []))
        keys_to_remove: list[str] = []
        for nodeid, results in remapped.items():
            if nodeid == item.nodeid:
                continue
            if nodeid.startswith(prefix):
                fanned.extend(results)
                keys_to_remove.append(nodeid)
        for key in keys_to_remove:
            del remapped[key]
        if fanned:
            remapped[item.nodeid] = fanned
    return remapped


@dataclass(frozen=True, slots=True)
class RemoteRun:
    items: Sequence[pytest.Item]
    timeout_per_test: float
    ipy: bool = False
    prepare_timeout_s: float = 0.0
    pytest_args: list[str] = field(default_factory=list)


def run_remote_session(
    session: pytest.Session,
    bridge: HostBridge,
    run: RemoteRun,
) -> tuple[dict[str, list[CaseResult]], Streamed, bool, str | None]:
    """Run tests remotely, streaming progress as it arrives.

    Returns ``(results_by_nodeid, streamed, collection_failed, error_msg)``.
    When an IDE adapter is active, streaming is disabled to avoid
    duplicate reports in the test tree.

    ``prepare_timeout_s`` is added to the pipe wait for CPython ``tests/run``
    (PEP 723 / pixi). It is ``0`` for IronPython, where ``ipytests/run`` does not
    install packages.
    """
    workspace_root = str(session.config.rootpath)
    total_timeout = pipe_wait_timeout_s(
        run.timeout_per_test,
        len(run.items),
        ipy=run.ipy,
        prepare_timeout_s=run.prepare_timeout_s,
    )
    request = RunRequest(
        workspace_root=workspace_root,
        test_root=workspace_root,
        nodeids=[item.nodeid for item in run.items],
        pytest_args=run.pytest_args,
    )
    streamed: Streamed = {}

    on_notification = None if run.ipy else _build_streaming_callback(run.items, streamed)
    try:
        send = bridge.run_ipy_tests if run.ipy else bridge.run_tests
        response = send(request, timeout_s=total_timeout, on_notification=on_notification)
    except Exception as exc:
        message = f"{PLUGIN_NAME}: Remote execution failed: {type(exc).__name__}: {exc}"
        if streamed:
            report_collection_error(session, "<remote run>", message, "")
        return {}, streamed, True, message

    if run.ipy and response.engine:
        log.info("IronPython test engine: %s", response.engine)

    collection_error_message = _report_collection_errors(session, response)
    if _is_global_collection_failure(response):
        return {}, streamed, True, collection_error_message

    results_by_nodeid: dict[str, list[CaseResult]] = {}
    for r in response.results:
        results_by_nodeid.setdefault(r.nodeid, []).append(r)

    return results_by_nodeid, streamed, False, None


def _build_streaming_callback(
    items: Sequence[pytest.Item],
    streamed: Streamed,
) -> NotificationCallback | None:
    """Build the notification callback for real-time streaming.

    Streaming is disabled when running under an IDE test adapter
    (VS Code / Cursor) because the adapter already processes the
    batch results and duplicate ``logreport`` events would cause
    double-counted results in the test tree.
    """
    if items and _is_ide_adapter_active(items[0].session):
        return None

    items_by_nodeid = {item.nodeid: item for item in items}

    def on_notification(method: str, params: object) -> None:
        if method != BRIDGE_NOTIFY_TEST_PROGRESS or params is None:
            return
        _emit_streaming_report(params, items_by_nodeid, streamed)

    return on_notification


def _is_ide_adapter_active(session: pytest.Session) -> bool:
    """Detect if an IDE test adapter plugin is loaded."""
    pm = session.config.pluginmanager
    return pm.hasplugin("vscode_pytest") or bool(os.environ.get("TEST_RUN_PIPE"))


def _report_collection_errors(
    session: pytest.Session,
    response: RunResponse,
) -> str | None:
    first_message: str | None = None
    for err in response.collection_errors:
        report_collection_error(session, err.nodeid, err.message, err.traceback)
        if first_message is None:
            first_message = err.message or err.traceback or "Remote collection failed."
    return first_message


def _emit_streaming_report(
    params: object,
    items_by_nodeid: dict[str, pytest.Item],
    streamed: Streamed,
) -> None:
    """Emit a live TestReport from a progress notification (CLI only).

    Emits ``logstart`` / ``logreport`` / ``logfinish`` so the terminal
    reporter can display results as they arrive. Items emitted here are
    tracked in *streamed* so the batch phase does not repeat them.
    """
    try:
        data = json.loads(params) if isinstance(params, str) else params
        if not isinstance(data, dict):
            return

        result = CaseResult.from_dict(data)
        item = items_by_nodeid.get(result.nodeid)
        if item is None:
            return

        ihook = item.ihook
        if result.nodeid not in streamed:
            ihook.pytest_runtest_logstart(nodeid=item.nodeid, location=item.location)

        report = make_report(item, result)
        ihook.pytest_runtest_logreport(report=report)
        streamed.setdefault(result.nodeid, Counter())[result.phase, result.outcome] += 1

        if result.phase in {PHASE_CALL, "teardown"} or result.outcome in {
            OUTCOME_FAILED,
            OUTCOME_ERROR,
        }:
            ihook.pytest_runtest_logfinish(nodeid=item.nodeid, location=item.location)
    except Exception:
        log.debug("Failed to emit streaming report", exc_info=True)


def emit_item_reports(
    item: pytest.Item,
    results: list[CaseResult],
    *,
    collection_failed: bool,
    collection_error_message: str | None,
) -> list[pytest.TestReport]:
    ihook = item.ihook
    ihook.pytest_runtest_logstart(nodeid=item.nodeid, location=item.location)

    if collection_failed:
        message = collection_error_message or "Remote collection failed before test execution."
        reports = [_emit_single(item, make_error_report(item, message))]
    elif not results:
        reports = [
            _emit_single(
                item,
                make_error_report(item, "No result received from host for this test."),
            )
        ]
    else:
        reports = [_emit_single(item, make_report(item, r)) for r in results]

    ihook.pytest_runtest_logfinish(nodeid=item.nodeid, location=item.location)
    return reports


def emit_unstreamed_reports(
    item: pytest.Item,
    results: list[CaseResult],
    sent: Counter[tuple[str, str]],
) -> None:
    """Report what the final response holds and no progress notification carried."""
    remaining = Counter(sent)
    for result in results:
        key = (result.phase, result.outcome)
        if remaining[key]:
            remaining[key] -= 1
        else:
            _emit_single(item, make_report(item, result))


def _emit_single(item: pytest.Item, report: pytest.TestReport) -> pytest.TestReport:
    item.ihook.pytest_runtest_logreport(report=report)
    return report


def make_report(item: pytest.Item, result: CaseResult) -> pytest.TestReport:
    outcome, wasxfail = _normalize_outcome(result)
    longrepr = _build_longrepr(outcome, result)

    sections: list[tuple[str, str]] = []
    if result.stdout:
        sections.append(("Captured stdout", result.stdout))
    if result.stderr:
        sections.append(("Captured stderr", result.stderr))

    report = pytest.TestReport(
        nodeid=item.nodeid,
        location=item.location,
        keywords=dict(item.keywords),
        outcome=outcome,
        longrepr=longrepr,
        when=cast("_Phase", result.phase),
        duration=result.duration_ms / 1000.0,
        sections=sections,
    )
    if wasxfail:
        report.wasxfail = wasxfail
    return report


def make_error_report(item: pytest.Item, message: str) -> pytest.TestReport:
    return pytest.TestReport(
        nodeid=item.nodeid,
        location=item.location,
        keywords=dict(item.keywords),
        outcome=OUTCOME_FAILED,
        longrepr=message,
        when=PHASE_CALL,
    )


def _normalize_outcome(result: CaseResult) -> tuple[PytestOutcome, str]:
    outcome = result.outcome
    if outcome == OUTCOME_XFAILED:
        return OUTCOME_SKIPPED, result.message or "expected failure"
    if outcome == OUTCOME_XPASSED:
        return OUTCOME_PASSED, result.message or "expected failure but passed"
    if outcome == OUTCOME_PASSED:
        return OUTCOME_PASSED, ""
    if outcome == OUTCOME_SKIPPED:
        return OUTCOME_SKIPPED, ""
    return OUTCOME_FAILED, ""


def _build_longrepr(
    outcome: str,
    result: CaseResult,
) -> str | tuple[str, int, str] | None:
    if outcome == OUTCOME_FAILED and (result.message or result.traceback):
        return result.traceback or result.message
    if outcome == OUTCOME_SKIPPED:
        return "", -1, f"Skipped: {result.message}" if result.message else "Skipped"
    return None


def report_collection_error(
    session: pytest.Session,
    nodeid: str,
    message: str,
    tb: str,
) -> None:
    full = f"{message}\n{tb}" if tb else message
    session.config.hook.pytest_collectreport(
        report=pytest.CollectReport(
            nodeid=nodeid or "<collection>",
            outcome=OUTCOME_FAILED,
            longrepr=full,
            result=[],
        ),
    )


def _is_global_collection_failure(response: RunResponse) -> bool:
    return bool(response.collection_errors) and not response.results

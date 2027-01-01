"""pytest plugin — redirect test execution to a running host instance.

Thin hook orchestrator. Delegates to:
- ``connection`` — bridge lifecycle, discovery, lease, launch, retry
- ``reporting``  — remote result <-> pytest report mapping
- ``suite_lock`` — Windows Mutex + suite context resolution
"""

from __future__ import annotations

import os
from dataclasses import dataclass, field
from typing import TYPE_CHECKING

import pytest

from .connection import HostRequest, ensure_bridge
from .constants import (
    DEFAULT_HOST,
    DEFAULT_LAUNCH_TIMEOUT_S,
    DEFAULT_TEST_TIMEOUT_S,
    EXIT_CODE_CONFIG_ERROR,
    HOST_REGISTRY,
    OPT_FORCE_LAUNCH,
    OPT_HOST,
    OPT_LAUNCH_TIMEOUT,
    OPT_PER_TEST_TIMEOUT,
    OPT_PIPE,
    OPT_VERSION,
    PLUGIN_NAME,
)
from .ipy_collect import IpyTestFile, IpyTestItem, is_ipy_test_path
from .models import CaseResult
from .reporting import (
    RemoteRun,
    Streamed,
    emit_item_reports,
    emit_unstreamed_reports,
    fan_suite_results,
    host_pytest_args,
    run_remote_session,
)
from .suite_leasing import SuiteLeaseStore
from .suite_lock import SuiteMutex, resolve_suite_context

if TYPE_CHECKING:
    from collections.abc import Generator, Sequence
    from pathlib import Path

    from .bridge import HostBridge


@dataclass
class _State:
    bridge: HostBridge | None = None
    lease_store: SuiteLeaseStore | None = None
    suite_mutex: SuiteMutex = field(default_factory=SuiteMutex)


@dataclass
class _Outcomes:
    results: dict[str, list[CaseResult]] = field(default_factory=dict)
    streamed: Streamed = field(default_factory=dict)
    errors: dict[str, str] = field(default_factory=dict)


_state = _State()

_remote_results_key = pytest.StashKey[dict[str, list[CaseResult]]]()
_streamed_key = pytest.StashKey[Streamed]()
_remote_errors_key = pytest.StashKey[dict[str, str]]()

_SUPPORTED_HOSTS = ", ".join(sorted(HOST_REGISTRY))


def pytest_addoption(parser: pytest.Parser) -> None:
    grp = parser.getgroup("host", "Host application testing (Revit, AutoCAD, Civil3D, etc.)")
    grp.addoption(
        "--host",
        dest=OPT_HOST,
        default=None,
        help=f"Host application name. Supported: {_SUPPORTED_HOSTS} (default: {DEFAULT_HOST}).",
    )
    grp.addoption(
        "--host-version",
        dest=OPT_VERSION,
        default=None,
        help="Host version (e.g. 2025, 8.0). Required when --force-launch is set.",
    )
    grp.addoption(
        "--per-test-timeout",
        dest=OPT_PER_TEST_TIMEOUT,
        default=None,
        type=float,
        help=(
            f"Per-test execution budget in seconds (default: {DEFAULT_TEST_TIMEOUT_S}). "
            "The tests/run pipe wait is this value times the number of collected tests."
        ),
    )
    grp.addoption(
        "--host-pipe",
        dest=OPT_PIPE,
        default=None,
        help="Explicit pipe name (bypasses auto-discovery).",
    )
    grp.addoption(
        "--force-launch",
        dest=OPT_FORCE_LAUNCH,
        action="store_true",
        default=False,
        help="Force-launch a new host instance (skip reusing existing). Requires --host-version.",
    )
    grp.addoption(
        "--launch-timeout",
        dest=OPT_LAUNCH_TIMEOUT,
        default=None,
        type=float,
        help=f"Seconds to wait for host pipe after launch (default: {DEFAULT_LAUNCH_TIMEOUT_S}).",
    )

    parser.addini(OPT_HOST, "Host application name", type="string", default=DEFAULT_HOST)
    parser.addini(OPT_VERSION, "Host version (e.g. 2025, 8.0)", type="string", default=None)
    parser.addini(
        OPT_PER_TEST_TIMEOUT,
        "Per-test execution budget (seconds); tests/run wait is this times collected tests",
        type="string",
        default=str(DEFAULT_TEST_TIMEOUT_S),
    )
    parser.addini(OPT_PIPE, "Explicit pipe name", type="string", default=None)
    parser.addini(
        OPT_FORCE_LAUNCH,
        "Force-launch a new host instance (skip reusing existing)",
        type="bool",
        default=False,
    )
    parser.addini(
        OPT_LAUNCH_TIMEOUT,
        "Wait for host pipe after launch (seconds)",
        type="string",
        default=str(DEFAULT_LAUNCH_TIMEOUT_S),
    )


def pytest_configure(config: pytest.Config) -> None:
    config.addinivalue_line("markers", "revit: mark test to run inside host process")

    reportchars = getattr(config.option, "reportchars", "") or ""
    if "P" not in reportchars:
        config.option.reportchars = reportchars + "P"

    _state.lease_store = SuiteLeaseStore()


@pytest.hookimpl(wrapper=True)
def pytest_collect_file(file_path: Path, parent: pytest.Collector) -> Generator[None, object, object]:
    collected = yield
    if not is_ipy_test_path(file_path):
        return collected
    return [IpyTestFile.from_parent(parent, path=file_path)]


@pytest.hookimpl(tryfirst=True)
def pytest_runtestloop(session: pytest.Session) -> bool | None:
    if getattr(session.config.option, "collectonly", False):
        return True
    if os.environ.get("REVITDEVTOOL_PYTEST_DISABLE") == "1":
        return None

    host_name = _resolve_host_name(session.config)
    bridge = _ensure_bridge(session, host_name)
    if session.items:
        _dispatch_remote_run(session, bridge)
    return True


@pytest.hookimpl(tryfirst=True)
def pytest_runtest_protocol(item: pytest.Item) -> bool | None:
    results_by_nodeid = item.session.stash.get(_remote_results_key, None)
    if results_by_nodeid is None:
        return None

    results = results_by_nodeid.get(item.nodeid, [])
    sent = item.session.stash.get(_streamed_key, {}).get(item.nodeid)
    if sent is not None:
        emit_unstreamed_reports(item, results, sent)
        return True

    error = item.session.stash.get(_remote_errors_key, {}).get(item.nodeid)
    emit_item_reports(
        item,
        results,
        collection_failed=error is not None,
        collection_error_message=error,
    )
    return True


def pytest_unconfigure() -> None:
    _state.suite_mutex.release()
    if _state.bridge is not None:
        _state.bridge.disconnect()
        _state.bridge = None
    _state.lease_store = None


def _dispatch_remote_run(session: pytest.Session, bridge: HostBridge) -> None:
    ipy_items = [item for item in session.items if isinstance(item, IpyTestItem)]
    py_items = [item for item in session.items if not isinstance(item, IpyTestItem)]

    outcomes = _Outcomes()
    py_error = _run_py_items(session, bridge, py_items, outcomes) if py_items else None
    if py_error is not None:
        outcomes.errors.update(dict.fromkeys((item.nodeid for item in ipy_items), py_error))
    elif ipy_items and not session.shouldfail and not session.shouldstop:
        _run_ipy_items(session, bridge, ipy_items, outcomes)

    _note_unknown_results(session, outcomes)
    session.stash[_remote_results_key] = outcomes.results
    session.stash[_streamed_key] = outcomes.streamed
    session.stash[_remote_errors_key] = outcomes.errors
    _replay_items(session)


def _run_py_items(
    session: pytest.Session,
    bridge: HostBridge,
    items: Sequence[pytest.Item],
    outcomes: _Outcomes,
) -> str | None:
    prepare_timeout_s = _opt_float(session.config, OPT_LAUNCH_TIMEOUT, OPT_LAUNCH_TIMEOUT) or DEFAULT_LAUNCH_TIMEOUT_S
    run = RemoteRun(
        items=items,
        timeout_per_test=_per_test_timeout(session.config),
        prepare_timeout_s=prepare_timeout_s,
        pytest_args=host_pytest_args(session.config),
    )
    results, streamed, failed, message = run_remote_session(session, bridge, run)
    outcomes.results.update(results)
    outcomes.streamed.update(streamed)
    if not failed:
        return None
    error = message or ""
    outcomes.errors.update(dict.fromkeys((item.nodeid for item in items), error))
    return error


def _run_ipy_items(
    session: pytest.Session,
    bridge: HostBridge,
    items: Sequence[pytest.Item],
    outcomes: _Outcomes,
) -> None:
    run = RemoteRun(
        items=items,
        timeout_per_test=_per_test_timeout(session.config),
        ipy=True,
        pytest_args=host_pytest_args(session.config),
    )
    results, streamed, failed, message = run_remote_session(session, bridge, run)
    outcomes.results.update(fan_suite_results(items, results))
    outcomes.streamed.update(streamed)
    if failed:
        outcomes.errors.update(dict.fromkeys((item.nodeid for item in items), message or ""))


def _note_unknown_results(session: pytest.Session, outcomes: _Outcomes) -> None:
    unknown = outcomes.results.keys() - {item.nodeid for item in session.items}
    if not unknown:
        return
    note = (
        f"{PLUGIN_NAME}: No result received from host for this test. "
        f"The host returned results for other node ids: {', '.join(sorted(unknown)[:5])}"
    )
    for item in session.items:
        if item.nodeid not in outcomes.results:
            outcomes.errors.setdefault(item.nodeid, note)


def _replay_items(session: pytest.Session) -> None:
    for index, item in enumerate(session.items):
        if session.shouldstop or session.shouldfail:
            break
        nextitem = session.items[index + 1] if index + 1 < len(session.items) else None
        session.config.hook.pytest_runtest_protocol(item=item, nextitem=nextitem)


def _per_test_timeout(config: pytest.Config) -> float:
    return _opt_float(config, OPT_PER_TEST_TIMEOUT, OPT_PER_TEST_TIMEOUT) or DEFAULT_TEST_TIMEOUT_S


def _ensure_bridge(session: pytest.Session, host_name: str) -> HostBridge:
    config = session.config
    version = _opt(config, OPT_VERSION, OPT_VERSION)
    suite_key, _ = resolve_suite_context(session, host_name, version)

    explicit_pipe = _opt(config, OPT_PIPE, OPT_PIPE)
    if not explicit_pipe and not _state.suite_mutex.acquire(suite_key):
        pytest.exit(
            f"{PLUGIN_NAME}: Suite is already running in another pytest process (suite={suite_key}).",
            returncode=EXIT_CODE_CONFIG_ERROR,
        )

    force_launch = _opt_bool(config, OPT_FORCE_LAUNCH, OPT_FORCE_LAUNCH)
    if force_launch and _state.bridge is not None:
        _state.bridge.disconnect()
        _state.bridge = None

    launch_timeout_s = _opt_float(config, OPT_LAUNCH_TIMEOUT, OPT_LAUNCH_TIMEOUT) or DEFAULT_LAUNCH_TIMEOUT_S
    request = HostRequest(
        host_name=host_name,
        version=version,
        explicit_pipe=explicit_pipe,
        suite_key=suite_key,
        launch_timeout_s=launch_timeout_s,
        force_launch=force_launch,
    )
    result = ensure_bridge(request=request, current_bridge=_state.bridge, lease_store=_state.lease_store)
    if result.error is not None and result.bridge is None:
        pytest.exit(
            f"{PLUGIN_NAME}: Could not connect to {host_name}: {result.error}",
            returncode=EXIT_CODE_CONFIG_ERROR,
        )
    _state.bridge = result.bridge
    if result.bridge is None or not result.bridge.connected:
        pytest.exit(
            f"{PLUGIN_NAME}: Lost the connection to {host_name} right after connecting.",
            returncode=EXIT_CODE_CONFIG_ERROR,
        )
    return result.bridge


def _resolve_host_name(config: pytest.Config) -> str:
    raw = _opt(config, OPT_HOST, OPT_HOST)
    return raw.strip().lower() if raw else DEFAULT_HOST


def _opt(config: pytest.Config, cli: str, ini: str) -> str | None:
    val = config.getoption(cli, default=None)
    if val is not None:
        return str(val)
    ini_val = config.getini(ini)
    return str(ini_val) if ini_val not in (None, "") else None


def _opt_float(config: pytest.Config, cli: str, ini: str) -> float | None:
    raw = _opt(config, cli, ini)
    return float(raw) if raw else None


def _opt_bool(config: pytest.Config, cli: str, ini: str) -> bool:
    cli_val = config.getoption(cli, default=None)
    if cli_val:
        return True
    ini_val = config.getini(ini)
    return bool(ini_val)

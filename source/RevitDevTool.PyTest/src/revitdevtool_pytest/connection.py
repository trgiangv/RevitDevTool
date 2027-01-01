"""Bridge lifecycle — discover, connect, lease, launch, retry.

Stateless module: every function receives what it needs as parameters.
No ``global`` statements, no module-level mutable state.
"""

from __future__ import annotations

import ctypes
import ctypes.wintypes
import logging
import time
from dataclasses import dataclass
from typing import TYPE_CHECKING

import pytest

from .bridge import HostBridge
from .constants import (
    DEFAULT_HOST,
    EXIT_CODE_CONFIG_ERROR,
    PLUGIN_NAME,
    get_host_config,
)
from .discovery import (
    find_host_pipes,
    start_host,
    wait_for_host_pipe,
)
from .hosts import find_executable
from .protocol import explain_mismatch

if TYPE_CHECKING:
    import subprocess

    from .discovery import HostInstance
    from .suite_leasing import SuiteLeaseStore

log = logging.getLogger(PLUGIN_NAME)

CONNECT_RETRIES = 3
CONNECT_RETRY_DELAY_S = 1.0
_PROCESS_QUERY_LIMITED_INFORMATION = 0x1000


@dataclass
class ConnectionResult:
    bridge: HostBridge | None = None
    error: ConnectionError | None = None

    @property
    def ok(self) -> bool:
        return self.bridge is not None and self.bridge.connected


@dataclass(frozen=True, slots=True)
class HostRequest:
    host_name: str
    version: str | None
    explicit_pipe: str | None
    suite_key: str
    launch_timeout_s: float
    force_launch: bool = False


def ensure_bridge(
    *,
    request: HostRequest,
    current_bridge: HostBridge | None,
    lease_store: SuiteLeaseStore | None,
) -> ConnectionResult:
    """Main entry point: return a connected bridge or an error.

    A forced launch skips reusing existing instances and always spawns a fresh host process
    (requires --host-version).
    """
    if not request.force_launch and current_bridge is not None and current_bridge.connected:
        return ConnectionResult(bridge=current_bridge)

    if request.explicit_pipe and not request.force_launch:
        return _connect_explicit_pipe_or_exit(request.explicit_pipe)

    return _connect_discovered_or_launched(request, lease_store)


def _connect_discovered_or_launched(request: HostRequest, lease_store: SuiteLeaseStore | None) -> ConnectionResult:
    host_name, version, suite_key = request.host_name, request.version, request.suite_key
    instances = instances_for_version(host_name, version)

    if not request.force_launch:
        if lease_store is not None:
            bridge = _try_reconnect_leased(host_name, lease_store, suite_key, instances)
            if bridge is not None:
                return ConnectionResult(bridge=bridge)
            instances = instances_for_version(host_name, version)

        free = lease_store.find_free(suite_key, instances) if lease_store else instances
        bridge, error = _connect_and_lease(free, suite_key, lease_store, "Assigned free instance")
        if bridge is not None:
            return ConnectionResult(bridge=bridge)
        if error is not None:
            return ConnectionResult(error=error)

    launch_version = _resolve_launch_version(host_name, version, instances)
    from .dialog_resolver import StartupDialogResolver

    process = _start(host_name, launch_version)
    with StartupDialogResolver(process.pid):
        instance = _wait_until_ready(process, host_name, launch_version, request.launch_timeout_s)
        bridge, error = _connect_and_lease([instance], suite_key, lease_store, "Spawned and leased")
    return ConnectionResult(bridge=bridge, error=error)


def _start(host_name: str, version: str) -> subprocess.Popen[bytes]:
    if find_executable(host_name, version) is None:
        pytest.exit(
            f"{PLUGIN_NAME}: {host_name} {version} is not installed on this machine.",
            returncode=EXIT_CODE_CONFIG_ERROR,
        )

    log.info("Launching %s %s...", host_name, version)
    return start_host(host_name, version)


def _wait_until_ready(
    process: subprocess.Popen[bytes], host_name: str, version: str, launch_timeout_s: float
) -> HostInstance:
    instance = wait_for_host_pipe(host_name, version, timeout_s=launch_timeout_s, process=process)
    if instance is None:
        code = process.poll()
        reason = (
            f"launched but Named Pipe did not appear within {launch_timeout_s}s"
            if code is None
            else f"exited with code {code} before its Named Pipe appeared"
        )
        pytest.exit(
            f"{PLUGIN_NAME}: {host_name} {version} {reason}.",
            returncode=EXIT_CODE_CONFIG_ERROR,
        )

    time.sleep(2.0)
    return instance


def instances_for_version(host_name: str, version: str | None) -> list[HostInstance]:
    instances = find_host_pipes(host_name)
    if version is not None:
        return [i for i in instances if i.version == version]
    return sorted(instances, key=lambda i: i.version, reverse=True)


def find_instance_by_pid(
    instances: list[HostInstance],
    process_id: int,
) -> HostInstance | None:
    for instance in instances:
        if instance.process_id == process_id:
            return instance
    return None


def is_process_alive(process_id: int, host_name: str = DEFAULT_HOST) -> bool:
    """Check if process is alive AND matches the expected executable name.

    Plain PID-alive checks are vulnerable to Windows PID reuse.
    For hosts without a known exe_name, only checks PID liveness.
    """
    cfg = get_host_config(host_name)
    expected_name = cfg.exe_name

    handle = ctypes.windll.kernel32.OpenProcess(
        _PROCESS_QUERY_LIMITED_INFORMATION,
        0,
        int(process_id),
    )
    if handle == 0:
        return False
    try:
        if expected_name is None:
            return True
        buf = ctypes.create_unicode_buffer(260)
        size = ctypes.wintypes.DWORD(260)
        ok = ctypes.windll.kernel32.QueryFullProcessImageNameW(
            handle,
            0,
            buf,
            ctypes.byref(size),
        )
        if not ok:
            return True
        return str(buf.value).lower().endswith(f"\\{expected_name.lower()}")
    finally:
        ctypes.windll.kernel32.CloseHandle(handle)


def _try_reconnect_leased(
    host_name: str,
    store: SuiteLeaseStore,
    suite_key: str,
    instances: list[HostInstance],
) -> HostBridge | None:
    """Try reconnecting to a previously-leased host instance."""
    lease = store.get_suite_lease(suite_key)
    if lease is None:
        return None

    if not is_process_alive(lease.process_id, host_name):
        store.clear_suite(suite_key)
        return None

    leased_instance = find_instance_by_pid(instances, lease.process_id)
    if leased_instance is None:
        store.clear_suite(suite_key)
        return None

    bridge, _, _ = _connect_first_available([leased_instance])
    if bridge is not None:
        store.assign(suite_key, leased_instance)
        log.info(
            "Reusing lease suite=%s pid=%d pipe=%s",
            suite_key,
            leased_instance.process_id,
            leased_instance.pipe_name,
        )
        return bridge

    store.clear_suite(suite_key)
    return None


def _connect_and_lease(
    instances: list[HostInstance],
    suite_key: str,
    store: SuiteLeaseStore | None,
    label: str,
) -> tuple[HostBridge | None, ConnectionError | None]:
    bridge, selected, connect_error = _connect_first_available(instances)
    if bridge is None or selected is None:
        return None, connect_error
    if store:
        store.assign(suite_key, selected)
    log.info(
        "%s suite=%s pid=%d pipe=%s",
        label,
        suite_key,
        selected.process_id,
        selected.pipe_name,
    )
    return bridge, None


def _connect_first_available(
    instances: list[HostInstance],
) -> tuple[HostBridge | None, HostInstance | None, ConnectionError | None]:
    last_error: ConnectionError | None = None
    for instance in instances:
        try:
            return connect_pipe(instance.pipe_name), instance, None
        except ConnectionError as exc:
            last_error = exc
    return None, None, last_error


def _connect_explicit_pipe_or_exit(pipe_name: str) -> ConnectionResult:
    try:
        return ConnectionResult(bridge=connect_pipe(pipe_name))
    except ConnectionError as exc:
        pytest.exit(
            f"{PLUGIN_NAME}: Could not connect to host: {exc}",
            returncode=EXIT_CODE_CONFIG_ERROR,
        )


def connect_pipe(pipe_name: str) -> HostBridge:
    last_exc: ConnectionError | None = None
    for attempt in range(CONNECT_RETRIES):
        bridge = HostBridge(pipe_name)
        try:
            bridge.connect()
            _exit_if_incompatible(bridge)
        except TimeoutError as exc:
            raise ConnectionError(f"{pipe_name}: {exc}") from exc
        except ConnectionError as exc:
            bridge.disconnect()
            last_exc = exc
            if attempt < CONNECT_RETRIES - 1:
                log.debug("Pipe connect attempt %d failed, retrying...", attempt + 1)
                time.sleep(CONNECT_RETRY_DELAY_S)
        else:
            return bridge
    raise last_exc or ConnectionError(pipe_name)


def _exit_if_incompatible(bridge: HostBridge) -> None:
    mismatch = explain_mismatch(bridge.instance_info())
    if mismatch is None:
        return

    bridge.disconnect()
    pytest.exit(f"{PLUGIN_NAME}: {mismatch}", returncode=EXIT_CODE_CONFIG_ERROR)


def _resolve_launch_version(
    host_name: str,
    version: str | None,
    instances: list[HostInstance],
) -> str:
    if version is not None:
        return version
    if instances:
        return max(instances, key=lambda i: i.version).version
    pytest.exit(
        f"{PLUGIN_NAME}: --host-version is required when no existing {host_name} instances are available.",
        returncode=EXIT_CODE_CONFIG_ERROR,
    )

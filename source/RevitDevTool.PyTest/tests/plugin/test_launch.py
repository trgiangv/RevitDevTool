"""Launching a host and watching its startup dialogs."""

from __future__ import annotations

import threading
from typing import ClassVar

import pytest

from revitdevtool_pytest import connection, dialog_resolver
from revitdevtool_pytest.bridge import HostBridge
from revitdevtool_pytest.discovery import HostInstance


class _ExitedHost:
    pid = 4242

    def poll(self) -> int:
        return 3


class _Resolver(dialog_resolver.StartupDialogResolver):
    events: ClassVar[list[str]] = []

    def start(self) -> None:
        self.events.append("watch")

    def stop(self) -> None:
        self.events.append("stop")


@pytest.fixture
def events(monkeypatch: pytest.MonkeyPatch) -> list[str]:
    _Resolver.events.clear()
    monkeypatch.setattr(connection, "find_executable", lambda *_: "Revit.exe")
    monkeypatch.setattr(connection, "start_host", lambda *_: _ExitedHost())
    monkeypatch.setattr(connection.time, "sleep", lambda _: None)
    monkeypatch.setattr(dialog_resolver, "StartupDialogResolver", _Resolver)
    monkeypatch.setattr("revitdevtool_pytest.discovery._list_named_pipes", list)
    return _Resolver.events


def _launch() -> connection.ConnectionResult:
    request = connection.HostRequest("revit", "2025", None, "suite", 0.2, force_launch=True)
    return connection.ensure_bridge(request=request, current_bridge=None, lease_store=None)


def test_early_exit_is_reported(events: list[str]) -> None:
    with pytest.raises(pytest.exit.Exception, match="exited with code 3"):
        _launch()

    assert events == ["watch", "stop"]


def test_dialogs_are_left_alone_after_connect(monkeypatch: pytest.MonkeyPatch, events: list[str]) -> None:
    instance = HostInstance("pipe", "revit", "2025", 4242)
    monkeypatch.setattr(connection, "wait_for_host_pipe", lambda *_, **__: instance)

    def connect(_: str) -> HostBridge:
        events.append("connect")
        return HostBridge("pipe")

    monkeypatch.setattr(connection, "connect_pipe", connect)

    assert _launch().bridge is not None
    assert events == ["watch", "connect", "stop"]


def test_resolver_survives_failed_scan(recwarn: pytest.WarningsRecorder) -> None:
    scanned_again = threading.Event()
    scans: list[int] = []

    class _Flaky(dialog_resolver.StartupDialogResolver):
        def _scan(self) -> None:
            scans.append(1)
            if len(scans) == 1:
                raise OSError("window vanished")
            scanned_again.set()

    resolver = _Flaky(1, dialog_resolver.DialogResolverOptions(poll_interval_s=0.001))
    resolver.start()
    survived = scanned_again.wait(2.0)
    resolver.stop()

    assert survived
    assert "window vanished" in str(recwarn.pop(pytest.PytestWarning).message)

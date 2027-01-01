"""Bridge behaviour against a fake host on a real local pipe."""

from __future__ import annotations

import struct
import threading
import uuid
from typing import TYPE_CHECKING

import pytest
import win32file
import win32pipe

from revitdevtool_pytest import connection
from revitdevtool_pytest.bridge import HostBridge
from revitdevtool_pytest.models import BridgeResponse

if TYPE_CHECKING:
    from collections.abc import Callable, Iterator


class _FakeHost:
    def __init__(self) -> None:
        self.name = f"RevitDevToolTest-{uuid.uuid4().hex}"
        self.handle = win32pipe.CreateNamedPipe(
            rf"\\.\pipe\{self.name}",
            win32pipe.PIPE_ACCESS_DUPLEX,
            win32pipe.PIPE_TYPE_BYTE | win32pipe.PIPE_WAIT,
            1,
            65536,
            65536,
            0,
            None,
        )

    def die(self) -> None:
        if self.handle is not None:
            self.handle.Close()
            self.handle = None


@pytest.fixture
def host() -> Iterator[_FakeHost]:
    fake = _FakeHost()
    yield fake
    fake.die()


@pytest.fixture
def bridge(host: _FakeHost) -> Iterator[HostBridge]:
    client = HostBridge(host.name, connect_timeout_ms=1000)
    client.connect()
    yield client
    host.die()
    client.disconnect()


def _finish(call: Callable[[], object], host: _FakeHost) -> BaseException | None:
    raised: list[BaseException] = []

    def run() -> None:
        try:
            call()
        except (OSError, RuntimeError) as exc:
            raised.append(exc)

    thread = threading.Thread(target=run, daemon=True)
    thread.start()
    thread.join(3.0)
    hung = thread.is_alive()
    if hung:
        host.die()
        thread.join(3.0)
    assert not hung, "the client waits forever"
    return raised[0] if raised else None


def test_silent_host_times_out(host: _FakeHost, bridge: HostBridge) -> None:
    error = _finish(lambda: bridge.instance_info(timeout_s=0.2), host)

    assert isinstance(error, TimeoutError)
    assert "busy or showing a dialog" in str(error)
    assert not bridge.connected


def test_half_sent_frame_times_out(host: _FakeHost, bridge: HostBridge) -> None:
    win32file.WriteFile(int(host.handle or 0), struct.pack("<I", 100) + b"{")

    error = _finish(lambda: bridge.instance_info(timeout_s=0.2), host)

    assert isinstance(error, TimeoutError)


def test_dead_host_is_connection_error(host: _FakeHost, bridge: HostBridge) -> None:
    host.die()

    error = _finish(lambda: bridge.instance_info(timeout_s=1.0), host)

    assert isinstance(error, ConnectionError)
    assert "host closed the pipe" in str(error)


def test_disconnect_ignores_unread_request(host: _FakeHost, bridge: HostBridge) -> None:
    bridge._write_frame(b"{}")

    assert _finish(bridge.disconnect, host) is None


def test_connect_error_names_reason() -> None:
    client = HostBridge(f"RevitDevToolTest-{uuid.uuid4().hex}", connect_timeout_ms=0)

    with pytest.raises(ConnectionError, match="CreateFile"):
        client.connect()


def test_host_error_reply_blocks_connect(monkeypatch: pytest.MonkeyPatch) -> None:
    def broken(*_: object, **__: object) -> BridgeResponse:
        return BridgeResponse(id="1", is_error=True, error_message="host is broken")

    monkeypatch.setattr(HostBridge, "connect", lambda _: None)
    monkeypatch.setattr(HostBridge, "_request", broken)
    monkeypatch.setattr(connection, "CONNECT_RETRIES", 1)

    with pytest.raises(ConnectionError, match="host is broken"):
        connection.connect_pipe("DevTools_Revit_2025_1")


def test_silent_host_blocks_connect(monkeypatch: pytest.MonkeyPatch) -> None:
    def silent(*_: object, **__: object) -> dict[str, object]:
        raise TimeoutError("no answer")

    monkeypatch.setattr(HostBridge, "connect", lambda _: None)
    monkeypatch.setattr(HostBridge, "instance_info", silent)

    with pytest.raises(ConnectionError, match="no answer"):
        connection.connect_pipe("DevTools_Revit_2025_1")

"""Named Pipe client for the DevTool bridge.

Frame: ``[4-byte LE body length][UTF-8 JSON body]``.
"""

from __future__ import annotations

import contextlib
import json
import logging
import struct
import time
from collections.abc import Callable
from typing import Any

from .constants import (
    BRIDGE_METHOD_INSTANCE_INFO,
    BRIDGE_METHOD_IPY_TESTS_RUN,
    BRIDGE_METHOD_TESTS_RUN,
    BRIDGE_MSG_TYPE_NOTIFICATION,
    DEFAULT_CONNECT_TIMEOUT_MS,
    DEFAULT_TEST_TIMEOUT_S,
    PLUGIN_NAME,
)
from .models import (
    BridgeRequest,
    BridgeResponse,
    CollectionError,
    RunRequest,
    RunResponse,
)

log = logging.getLogger(PLUGIN_NAME)

_MAX_FRAME_SIZE = 16 * 1024 * 1024
_HEADER_FMT = "<I"
_HEADER_LEN = struct.calcsize(_HEADER_FMT)
_READ_POLL_S = 0.01

NotificationCallback = Callable[[str, Any], None]


class HostBridge:
    """Synchronous Named Pipe client for the DevTool bridge."""

    def __init__(
        self,
        pipe_name: str,
        *,
        connect_timeout_ms: int = DEFAULT_CONNECT_TIMEOUT_MS,
    ) -> None:
        self._pipe_name = pipe_name
        self._connect_timeout_ms = connect_timeout_ms
        self._handle: Any = None

    def connect(self) -> None:
        import win32file
        import win32pipe

        pipe_path = rf"\\.\pipe\{self._pipe_name}"
        deadline = time.monotonic() + self._connect_timeout_ms / 1000.0

        while True:
            try:
                self._handle = win32file.CreateFile(
                    pipe_path,
                    win32file.GENERIC_READ | win32file.GENERIC_WRITE,
                    0,
                    None,
                    win32file.OPEN_EXISTING,
                    0,
                    None,
                )
                win32pipe.SetNamedPipeHandleState(
                    int(self._handle),
                    win32pipe.PIPE_READMODE_BYTE,
                    None,
                    None,
                )
            except Exception as exc:
                if time.monotonic() >= deadline:
                    raise ConnectionError(
                        f"Cannot connect to pipe '{self._pipe_name}' within {self._connect_timeout_ms}ms: {exc}"
                    ) from exc
                time.sleep(0.2)
            else:
                return

    def disconnect(self) -> None:
        handle, self._handle = self._handle, None
        if handle is None:
            return
        import pywintypes
        import win32file

        with contextlib.suppress(pywintypes.error):
            win32file.CloseHandle(handle)

    @property
    def connected(self) -> bool:
        if self._handle is None:
            return False
        import pywintypes
        import win32pipe

        try:
            win32pipe.PeekNamedPipe(self._handle, 0)
        except pywintypes.error:
            log.debug("Pipe health check failed, marking as disconnected")
            return False
        return True

    def instance_info(self, timeout_s: float = DEFAULT_CONNECT_TIMEOUT_MS / 1000.0) -> dict[str, Any]:
        response = self._request(BridgeRequest(method=BRIDGE_METHOD_INSTANCE_INFO), timeout_s)
        if response.is_error:
            raise ConnectionError(f"instance/info failed: {response.error_message}")
        return response.result

    def run_tests(
        self,
        request: RunRequest,
        *,
        timeout_s: float = DEFAULT_TEST_TIMEOUT_S,
        on_notification: NotificationCallback | None = None,
    ) -> RunResponse:
        return self._run(BRIDGE_METHOD_TESTS_RUN, request, timeout_s, on_notification)

    def run_ipy_tests(
        self,
        request: RunRequest,
        *,
        timeout_s: float = DEFAULT_TEST_TIMEOUT_S,
        on_notification: NotificationCallback | None = None,
    ) -> RunResponse:
        return self._run(BRIDGE_METHOD_IPY_TESTS_RUN, request, timeout_s, on_notification)

    def _run(
        self,
        method: str,
        request: RunRequest,
        timeout_s: float,
        on_notification: NotificationCallback | None,
    ) -> RunResponse:
        message = BridgeRequest(method=method, params=request.to_params())
        return _parse_run_response(self._request(message, timeout_s, on_notification=on_notification))

    def _request(
        self,
        req: BridgeRequest,
        timeout_s: float,
        *,
        on_notification: NotificationCallback | None = None,
    ) -> BridgeResponse:
        import pywintypes

        deadline = time.monotonic() + timeout_s
        try:
            self._write_frame(req.to_json_bytes())
            while True:
                parsed = json.loads(self._read_frame(deadline))
                if parsed.get("type") != BRIDGE_MSG_TYPE_NOTIFICATION:
                    return BridgeResponse.from_json(parsed)
                _dispatch_notification(parsed, on_notification)
        except pywintypes.error as exc:
            self.disconnect()
            raise ConnectionError(f"The host closed the pipe: {exc.strerror}") from exc
        except TimeoutError as exc:
            self.disconnect()
            raise TimeoutError(
                f"No response from the host within {timeout_s:g}s. It may be busy or showing a dialog."
            ) from exc
        except BaseException:
            self.disconnect()
            raise

    def _write_frame(self, body: bytes) -> None:
        import win32file

        win32file.WriteFile(self._handle, struct.pack(_HEADER_FMT, len(body)) + body)

    def _read_frame(self, deadline: float) -> bytes:
        header = self._read_exact(_HEADER_LEN, deadline)
        (body_len,) = struct.unpack(_HEADER_FMT, header)
        if body_len <= 0 or body_len > _MAX_FRAME_SIZE:
            raise RuntimeError(f"Invalid frame length: {body_len}")
        return self._read_exact(body_len, deadline)

    def _read_exact(self, count: int, deadline: float) -> bytes:
        import win32file
        import win32pipe

        buf = bytearray()
        while len(buf) < count:
            available = win32pipe.PeekNamedPipe(self._handle, 0)[1]
            if available:
                size = min(available, count - len(buf))
                _, data = win32file.ReadFile(self._handle, size)
                buf.extend(data)
            elif time.monotonic() >= deadline:
                raise TimeoutError
            else:
                time.sleep(_READ_POLL_S)
        return bytes(buf)


def _parse_run_response(response: BridgeResponse) -> RunResponse:
    if response.is_error:
        return RunResponse(
            exit_code=1,
            collection_errors=(CollectionError(message=response.error_message),),
        )
    if isinstance(response.result, dict):
        return RunResponse.from_dict(response.result)
    return RunResponse(
        exit_code=1,
        collection_errors=(CollectionError(message=f"Unexpected response: {response.result}"),),
    )


def _dispatch_notification(
    parsed: dict[str, Any],
    callback: NotificationCallback | None,
) -> None:
    if callback is None:
        return
    method = parsed.get("method", "")
    params = parsed.get("params")
    try:
        callback(method, params)
    except Exception:
        log.debug("Notification callback error for method=%s", method, exc_info=True)

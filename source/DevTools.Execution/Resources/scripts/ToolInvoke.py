import asyncio
import hashlib
import importlib.util
import json
import logging
import sys
import threading
from collections.abc import Mapping
from types import ModuleType
from typing import Any, NamedTuple, SupportsInt, TypeAlias, TypedDict, TypeGuard, cast

from mcp.client import Client
from mcp.server.lowlevel import Server as LowLevelServer
from mcp.server.mcpserver import MCPServer
from pydantic import BaseModel

PrimitiveServer: TypeAlias = MCPServer | LowLevelServer[Any]
InvokeScope: TypeAlias = Mapping[str, object]


class _Session(NamedTuple):
    client: Client
    loop: asyncio.AbstractEventLoop
    stop: asyncio.Event
    holder: asyncio.Task[None]
    thread_id: int


class _Entry(TypedDict):
    module: ModuleType
    server: PrimitiveServer
    session: _Session | None


CacheDict: TypeAlias = dict[tuple[str, int], _Entry]


class _Source(NamedTuple):
    cache: CacheDict
    path: str
    root: str
    mtime_ticks: int


_SCOPE_FILE = "__file__"
_SCOPE_ROOT = "__root__"
_SCOPE_SOURCE_FILE = "__source_file__"
_SCOPE_OPERATION = "__operation__"
_SCOPE_TOOL_NAME = "__tool_name__"
_SCOPE_PAYLOAD_JSON = "__payload_json__"
_SCOPE_RESOURCE_URI = "__resource_uri__"
_SCOPE_CACHE = "__mcp_client_cache__"
_SCOPE_MTIME_TICKS = "__mtime_ticks__"

_OP_TOOL = "tool"
_OP_RESOURCE = "resource"
_OP_ENSURE_SERVER = "ensure_server"
_OP_CLEAR_CACHE = "clear_cache"

_log = logging.getLogger("rdt_toolset")


def __dump_mcp_result(result: object) -> dict[str, Any]:
    if isinstance(result, BaseModel):
        dumped = result.model_dump(by_alias=True, exclude_none=True)
        if isinstance(dumped, dict):
            return dumped
        raise RuntimeError(f"Unexpected MCP result dump type: {type(dumped)!r}")
    raise RuntimeError(f"Unexpected MCP result type: {type(result)!r}")


def __read_scope_string(scope: InvokeScope, key: str, default: str = "") -> str:
    value = scope.get(key, default)
    return value if isinstance(value, str) else default


def __read_scope_int(scope: InvokeScope, key: str) -> int:
    value = scope.get(key, 0)
    if isinstance(value, int):
        return value
    if isinstance(value, SupportsInt):
        return int(value)
    return 0


def __read_cache(scope: InvokeScope) -> CacheDict:
    cache = scope.get(_SCOPE_CACHE)
    if isinstance(cache, dict):
        return cast("CacheDict", cache)
    raise RuntimeError("MCP client cache is required.")


def __add_root_to_sys_path(root_path: str) -> None:
    if root_path and root_path not in sys.path:
        sys.path.insert(0, root_path)


def __is_supported_server(obj: object) -> TypeGuard[PrimitiveServer]:
    return isinstance(obj, (MCPServer, LowLevelServer))


def __find_server(module: ModuleType) -> PrimitiveServer:
    for obj in vars(module).values():
        if __is_supported_server(obj):
            return obj
    raise RuntimeError("No supported MCP server found in toolset module.")


def __stable_module_name(module_path: str) -> str:
    digest = hashlib.sha256(module_path.encode("utf-8")).hexdigest()[:16]
    return f"rdt_toolset_{digest}"


def __load_server(module_path: str, root_path: str) -> tuple[ModuleType, PrimitiveServer]:
    __add_root_to_sys_path(root_path)
    module_name = __stable_module_name(module_path)
    sys.modules.pop(module_name, None)
    module_spec = importlib.util.spec_from_file_location(module_name, module_path)
    if module_spec is None or module_spec.loader is None:
        raise RuntimeError(f"Cannot load module: {module_path}")
    module = importlib.util.module_from_spec(module_spec)
    sys.modules[module_name] = module
    module_spec.loader.exec_module(module)
    server = __find_server(module)
    return module, server


def __cache_key(module_path: str, mtime_ticks: int) -> tuple[str, int]:
    return (module_path, mtime_ticks)


def __drop_other_mtimes(cache: CacheDict, module_path: str, keep: tuple[str, int]) -> None:
    """Drop older snapshots of the same file. A loop is closed only on its owner thread."""
    thread_id = threading.get_ident()
    for key in list(cache):
        if key[0] != module_path or key == keep:
            continue
        entry = cache[key]
        session = entry["session"]
        if session is not None and session.thread_id != thread_id:
            continue
        cache.pop(key, None)
        __dispose_entry(entry)


def __ensure_server_loaded(source: _Source) -> _Entry:
    key = __cache_key(source.path, source.mtime_ticks)
    __drop_other_mtimes(source.cache, source.path, key)
    entry = source.cache.get(key)
    if entry is not None:
        return entry

    module, server = __load_server(source.path, source.root)
    entry: _Entry = {"module": module, "server": server, "session": None}
    source.cache[key] = entry
    return entry


async def __hold_client(client: Client, ready: asyncio.Event, stop: asyncio.Event) -> None:
    async with client:
        ready.set()
        await stop.wait()


def __open_session(server: PrimitiveServer) -> _Session:
    loop = asyncio.new_event_loop()
    client = Client(server)
    ready = asyncio.Event()
    stop = asyncio.Event()
    holder = loop.create_task(__hold_client(client, ready, stop))
    waiter = loop.create_task(ready.wait())
    loop.run_until_complete(asyncio.wait({holder, waiter}, return_when=asyncio.FIRST_COMPLETED))
    if holder.done():
        waiter.cancel()
        loop.run_until_complete(asyncio.wait({waiter}))
        loop.close()
        holder.result()
        raise RuntimeError("MCP client closed while it was starting.")
    return _Session(client, loop, stop, holder, threading.get_ident())


def __dispose_entry(entry: _Entry) -> None:
    session = entry["session"]
    if session is None:
        return
    entry["session"] = None
    session.stop.set()
    try:
        session.loop.run_until_complete(session.holder)
    except Exception:
        _log.exception("MCP client did not close.")
    try:
        session.loop.close()
    except Exception:
        _log.exception("MCP event loop did not close.")


def __ensure_client_entered(entry: _Entry) -> tuple[Client, asyncio.AbstractEventLoop]:
    session = entry["session"]
    if session is not None and session.thread_id == threading.get_ident():
        return session.client, session.loop

    __dispose_entry(entry)

    server = entry["server"]
    if not __is_supported_server(server):
        raise RuntimeError("Cached MCP server is missing or invalid.")

    session = __open_session(server)
    entry["session"] = session
    return session.client, session.loop


def __parse_payload(payload_json: str) -> dict[str, object]:
    payload = json.loads(payload_json) if payload_json else {}
    if not isinstance(payload, dict):
        raise TypeError("Tool payload must be a JSON object.")

    arguments_raw = payload.get("arguments")
    if arguments_raw is None:
        return {}
    if isinstance(arguments_raw, dict):
        return dict(arguments_raw)
    raise TypeError("Tool arguments must be a JSON object.")


def __run_call_tool(
    client: Client,
    loop: asyncio.AbstractEventLoop,
    tool_name: str,
    arguments: dict[str, object],
) -> dict[str, Any]:
    async def _call() -> object:
        return await client.session.call_tool(tool_name, arguments)

    result = loop.run_until_complete(_call())
    return __dump_mcp_result(result)


def __run_read_resource(
    client: Client,
    loop: asyncio.AbstractEventLoop,
    resource_uri: str,
) -> dict[str, Any]:
    async def _read() -> object:
        return await client.session.read_resource(resource_uri)

    result = loop.run_until_complete(_read())
    return __dump_mcp_result(result)


def __invoke_tool(source: _Source, tool_name: str, payload_json: str) -> str:
    entry = __ensure_server_loaded(source)
    client, loop = __ensure_client_entered(entry)
    arguments = __parse_payload(payload_json)
    call_result = __run_call_tool(client, loop, tool_name, arguments)
    return json.dumps(call_result)


def __invoke_resource(source: _Source, resource_uri: str) -> str:
    entry = __ensure_server_loaded(source)
    client, loop = __ensure_client_entered(entry)
    resource_result = __run_read_resource(client, loop, resource_uri)
    return json.dumps(resource_result)


def __clear_client_cache(cache: CacheDict) -> None:
    entries = [cache.pop(key) for key in list(cache)]
    for entry in entries:
        __dispose_entry(entry)


def __invoke_from_scope(scope: InvokeScope) -> str:
    operation = __read_scope_string(scope, _SCOPE_OPERATION, _OP_TOOL)
    cache = __read_cache(scope)

    if operation == _OP_CLEAR_CACHE:
        __clear_client_cache(cache)
        return "{}"

    module_path = __read_scope_string(scope, _SCOPE_FILE)
    root_path = __read_scope_string(scope, _SCOPE_ROOT)
    mtime_ticks = __read_scope_int(scope, _SCOPE_MTIME_TICKS)

    if not module_path:
        raise RuntimeError("Tool source file path is required.")

    source = _Source(cache, module_path, root_path, mtime_ticks)
    if operation == _OP_ENSURE_SERVER:
        __ensure_server_loaded(source)
        return "{}"

    if operation == _OP_TOOL:
        tool_name = __read_scope_string(scope, _SCOPE_TOOL_NAME)
        if not tool_name:
            raise RuntimeError("Tool name is required.")
        payload_json = __read_scope_string(scope, _SCOPE_PAYLOAD_JSON)
        return __invoke_tool(source, tool_name, payload_json)

    if operation == _OP_RESOURCE:
        resource_uri = __read_scope_string(scope, _SCOPE_RESOURCE_URI)
        if not resource_uri:
            raise RuntimeError("Resource URI is required.")
        return __invoke_resource(source, resource_uri)

    raise RuntimeError(f"Unsupported invoke operation: {operation}")


__result_json__ = __invoke_from_scope(globals())

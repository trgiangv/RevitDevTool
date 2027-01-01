from __future__ import annotations

import importlib
import os
import sys
from pathlib import Path
from typing import TYPE_CHECKING, cast

if TYPE_CHECKING:
    from collections.abc import Iterable
    from types import ModuleType

root = cast("str | None", globals()["__root__"])
state = cast("dict[str, str | None]", vars(sys)["__devtool__"])
folders = {root, str(Path(os.path.abspath(__file__)).parent), state.get("root")}
targets = tuple(os.path.normcase(os.path.abspath(f)).rstrip(os.sep) + os.sep for f in folders if f)


def _locations(module: ModuleType) -> list[str]:
    file = getattr(module, "__file__", None)
    if isinstance(file, str):
        return [file]
    try:
        paths = cast("Iterable[object]", getattr(module, "__path__", []))
        return [p for p in paths if isinstance(p, str)]
    except (AttributeError, KeyError, TypeError):
        return []


for name, module in list(sys.modules.items()):
    if any(
        Path(p).is_absolute() and os.path.normcase(os.path.abspath(p)).startswith(targets) for p in _locations(module)
    ):
        sys.modules.pop(name, None)

added = state.pop("added_path", None)
if added in sys.path:
    sys.path.remove(added)

entries: list[object] = list(sys.path)
known = {os.path.normcase(os.path.abspath(p)) for p in entries if isinstance(p, str) and p}
if root and os.path.normcase(os.path.abspath(root)) not in known:
    sys.path.append(root)
    state["added_path"] = root
state["root"] = root

importlib.invalidate_caches()

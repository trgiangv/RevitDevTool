"""Revit installs via the Autodesk Revit registry key."""

from __future__ import annotations

import os
import winreg
from pathlib import Path
from typing import Final

from revitdevtool_pytest.constants import REVIT

from .version import is_autodesk_version
from .winreg import open_hklm

_HOST: Final = REVIT
_EXE: Final = "Revit.exe"
_REGISTRY_KEY: Final = r"SOFTWARE\Autodesk\Revit\Autodesk Revit {version}"
_REGISTRY_VALUE: Final = "InstallationLocation"
_FOLDER: Final = "Revit {version}"


def supports(host_name: str) -> bool:
    return host_name == _HOST


def find_revit_executable(version: str) -> str | None:
    if not is_autodesk_version(version):
        return None
    path = _from_registry(version)
    if path:
        return path
    return _from_filesystem(version)


def _from_registry(version: str) -> str | None:
    try:
        with open_hklm(_REGISTRY_KEY.format(version=version)) as key:
            install_dir, _ = winreg.QueryValueEx(key, _REGISTRY_VALUE)
        if not isinstance(install_dir, str):
            return None
        exe = Path(install_dir) / _EXE
        return str(exe) if exe.is_file() else None
    except OSError:
        return None


def _from_filesystem(version: str) -> str | None:
    autodesk_dir = Path(os.environ.get("PROGRAMFILES", r"C:\Program Files")) / "Autodesk"
    folder = _FOLDER.format(version=version)
    exact = autodesk_dir / folder / _EXE
    if exact.is_file():
        return str(exact)
    if not autodesk_dir.is_dir():
        return None
    for entry in sorted(autodesk_dir.glob(f"{folder}*")):
        exe = entry / _EXE
        if exe.is_file():
            return str(exe)
    return None

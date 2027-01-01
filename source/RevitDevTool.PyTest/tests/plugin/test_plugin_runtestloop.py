from unittest.mock import MagicMock

import pytest

from revitdevtool_pytest import plugin


def test_runtestloop_disable_defers_to_pytest(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv("REVITDEVTOOL_PYTEST_DISABLE", "1")
    session = MagicMock()
    session.config.option.collectonly = False
    assert plugin.pytest_runtestloop(session) is None


def test_runtestloop_collect_only_is_noop(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.delenv("REVITDEVTOOL_PYTEST_DISABLE", raising=False)
    session = MagicMock()
    session.config.option.collectonly = True
    assert plugin.pytest_runtestloop(session) is True


def test_runtest_protocol_without_stash_defers_to_pytest() -> None:
    item = MagicMock()
    item.session.stash.get.return_value = None
    assert plugin.pytest_runtest_protocol(item) is None

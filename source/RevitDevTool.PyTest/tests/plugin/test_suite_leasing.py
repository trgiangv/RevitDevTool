import os
from pathlib import Path

import pytest

from revitdevtool_pytest.discovery import HostInstance
from revitdevtool_pytest.suite_leasing import SuiteLeaseStore


def test_save_leases_uses_tempfile_not_random(tmp_path: Path) -> None:
    state = tmp_path / "suite-leases.json"
    store = SuiteLeaseStore(state_file=state)
    store.assign(
        "abc123",
        HostInstance(
            pipe_name="DevTools_Revit_2025_1",
            host_name="revit",
            version="2025",
            process_id=1,
        ),
    )
    assert state.is_file()
    reloaded = SuiteLeaseStore(state_file=state)
    lease = reloaded.get_suite_lease("abc123")
    assert lease is not None
    assert lease.process_id == 1
    leftovers = list(tmp_path.glob("*.tmp"))
    assert leftovers == []


def _instance(process_id: int, version: str = "2025") -> HostInstance:
    return HostInstance(
        pipe_name=f"DevTools_Revit_{version}_{process_id}",
        host_name="revit",
        version=version,
        process_id=process_id,
    )


def test_parallel_stores_keep_both_leases(tmp_path: Path) -> None:
    state = tmp_path / "suite-leases.json"
    first = SuiteLeaseStore(state_file=state)
    second = SuiteLeaseStore(state_file=state)

    first.assign("one", _instance(1))

    assert second.find_free("two", [_instance(1)]) == []
    second.assign("two", _instance(2))
    assert SuiteLeaseStore(state_file=state).get_suite_lease("one") is not None


def test_reused_pid_is_free(tmp_path: Path) -> None:
    store = SuiteLeaseStore(state_file=tmp_path / "suite-leases.json")
    store.assign("one", _instance(7, "2024"))

    assert store.find_free("two", [_instance(7, "2025")]) == [_instance(7)]


@pytest.mark.parametrize(
    "content",
    [
        '{"version": "x"}',
        '{"version": 3, "suite_leases": {"a": {"suite_key": "a", "process_id": null}}}',
        "{half",
    ],
)
def test_corrupt_state_warns(tmp_path: Path, content: str) -> None:
    state = tmp_path / "suite-leases.json"
    state.write_text(content, encoding="utf-8")

    with pytest.warns(pytest.PytestWarning, match="suite-leases.json"):
        store = SuiteLeaseStore(state_file=state)

    assert store.get_suite_lease("a") is None


def test_partial_writes_are_completed(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    write = os.write
    monkeypatch.setattr(os, "write", lambda fd, data: write(fd, data[:10]))
    state = tmp_path / "suite-leases.json"

    SuiteLeaseStore(state_file=state).assign("one", _instance(1))

    monkeypatch.undo()
    assert SuiteLeaseStore(state_file=state).get_suite_lease("one") is not None


def test_unwritable_state_only_warns(tmp_path: Path) -> None:
    blocker = tmp_path / "file"
    blocker.write_text("")
    store = SuiteLeaseStore(state_file=blocker / "suite-leases.json")

    with pytest.warns(pytest.PytestWarning, match="Cannot save"):
        store.assign("one", _instance(1))

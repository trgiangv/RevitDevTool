# AGENTS

The `revitdevtool_pytest` package. Repo rules start at the root `AGENTS.md`.

- Wire contract, golden fixtures, and host side: `docs/architecture/Execution/pytest-bridge.md`.
- Writing and running host tests: `.agents/skills/revit-pytest/SKILL.md`.
- `pyproject.toml` is the package and the pixi workspace (`[tool.pixi.*]`); there is no `pixi.toml`. Flow: `docs/docs/testing/pytest-development.md`.
- Dev tasks (from this folder): `pixi run lint`, `pixi run test`, `pixi run build`, `pixi run live` (live host, settings in `tests/live.ini`).

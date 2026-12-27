# RevitDevTool

A .NET dev-tool platform for CAD/BIM applications. Add-ins inside Revit 2022–2027 and
the AutoCAD family run C#, F#, and Python, stream logs, and host tests. Outside the
host, `DevTools.Mcp` (stdio) and `DevTools.Daemon` (tray and gateway) let AI clients
call a live host, and NuGet and pytest packages run test suites inside it.

- Shared platform: `source/DevTools.*`. Hosts: `source/RevitDevTool/`, `source/AcadDevTool/`.
- pytest client: `source/RevitDevTool.PyTest/`, its own pixi workspace.
- Solution: `RevitDevTool.slnx`. Packaging and CI logic: `build/` (C#).

## Traps

- Building a host project deploys it to `%AppData%` and fails while that host year runs.
  To compile only, pass `-p:DeployAddin=false -p:ILRepackable=false`.
- `scripts/build-host.ps1 -Year <year>` closes every running host of that year before it deploys.
- Start hosts with the MCP tool `launch_host`; it answers the add-in security dialog. A host
  started directly waits on that dialog.
- Shared code compiles for net48, net8, and net10, and uses no Revit or AutoCAD API types.
- A wire contract (`BridgeMessage`, pytest, test pipe, MCP pipe names) has two sides. Change both together.
- Tests run on Microsoft Testing Platform: `dotnet run --project tests/<proj>/<proj>.csproj -- --filter ClassName`.
  VSTest filter expressions match nothing. Run one testhost per project at a time.
- Many Skips and low coverage numbers are expected. Read the Current gaps section of
  `docs/agents/test-matrix.md` before chasing one.
- A second checkout inside the repo folder breaks `build/`. Keep worktrees outside it.
- `docs/docs/` is the public website. The rest of `docs/` is engineering documentation.

## Authority

Do these without asking:

- Edit code, build, test, and deploy.
- Open, close, and restart the host of the year you are working on.
- Edit sample models, then roll the edits back.
- Decide the easy calls. Say in the report what you chose.

Ask first:

- Commit, push, merge, or release.
- Add a line to a known list (`*.known.txt`).
- Close a host of another year. It may hold someone's unsaved work.
- Change product behavior that no document or request decides.

A question, review, or diagnosis gets an answer. It does not authorize a fix.

## When a task is done

- The requested outcome exists, and a command that exercises it has passed. The `build`
  skill says which proof fits which change. A diff alone is not proof.
- `pwsh -File scripts/format-lint.ps1` ran once after the last `.cs` or `.xaml` edit.
- The one documentation layer that owns a changed fact is updated. Other layers link to it.
- The report separates what was verified from what was not run, and names each blocker.

Work that spans sessions, or that nobody could resume safely from the diff, gets one plan in
`docs/plans/active/` from `docs/templates/exec-plan.md`. Keep its progress current.

## Where to look

Skills in `.agents/skills/<name>/SKILL.md` hold procedures. Documents hold facts.

| Need | Go to |
|------|-------|
| Compile, test, deploy, pack | `build` skill |
| Check MCP against a live host | `mcp-live-test` skill |
| Write or run Revit API code | `revit-developer` skill |
| Host tests in NUnit, TUnit, MSTest / in pytest | `revit-test` / `revit-pytest` skill |
| Change CI, or debug a red run | `ci-change` skill |
| What the product does | `docs/product/` |
| How a module is wired | `docs/ARCHITECTURE.md` |
| A lasting choice and its reason | `docs/decisions/` |
| Shared or host project; rules for platform edits | `docs/agents/host-boundaries.md` |
| Test coverage and known gaps | `docs/agents/test-matrix.md` |
| Code limits and known lists | `docs/agents/code-rules.md` |
| Host and Daemon logs, startup crashes | `docs/agents/verification.md` |
| Release a product | `docs/agents/release.md` |

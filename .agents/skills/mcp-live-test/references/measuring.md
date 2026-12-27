# Measuring

Prefer the agent's own token metrics: Cursor (billing dashboard and chat
header), Claude Code (`--usage` or session stats), Codex (`usage.total_tokens`
in the API response), GitHub Copilot (activity log). Otherwise estimate about
one token per 3.5 characters of input plus output JSON; screenshots cost no text
tokens.

```
| Scenario | Tool Call | Input tokens | Output tokens | Total | Retries |
|----------|-----------|-------------|---------------|-------|---------|
| S1.3     | execute_csharp_code | ~600 | ~200 | ~800 | 0 |
```

For each run, report total session tokens, tool calls (success and failed),
retries per scenario, wall-clock time, and retries divided by total calls
(target under 0.3).

`revit://model/context` latency: after a host deploy, open Snowdon Towers and
run three sequential `code_mode` programs that each call
`read("revit://model/context", null, pid)` (no parallel calls). Take `durationMs` from the Daemon or host `resources/read` log lines and
check that element counts match earlier output for the same model.

Targets:

| Measure | Target | Acceptable |
|---------|--------|------------|
| `revit://model/context` cold read (host side, excludes Daemon MCP connect) | < 2000 ms | |
| `revit://model/context` warm read | < 500 ms each | |
| `find_elements` text summary on the structured path | < 120 chars | |
| One program reading 3 resources (capabilities, context, selection) | < 4 KiB JSON | |
| Compilation error recovery | 1 retry | 2 retries |
| Runtime error recovery | 1–2 retries | 3 retries |
| Rollback and retry | 1 retry | 2 retries |
| Undo precision | Exact count | ±1 overshoot |
| Visual verify confidence | 1 screenshot | 2 screenshots |

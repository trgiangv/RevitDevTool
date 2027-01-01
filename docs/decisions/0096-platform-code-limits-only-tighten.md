# 0096 Platform Code Has Limits That Only Tighten

Date: 2027-01-01

## Status

**Accepted 2027-01-01.**

## Context

Every host, product and branch builds on the projects in `source/`. Agents write most of the code there, and an
agent copies the patterns it finds. The limits of [code-rules.md](../agents/code-rules.md) were checked for four
projects only, by `DevTools.Daemon.Tests`, which does not run for a change to the add-in or the test adapter. In the
other 37 projects a new violation was found by a reviewer or not at all.

From 2026-10-01 to 2027-01-01, 82 of 269 commits on `develop` were fixes. A `catch` that hides the exception makes
such a fault hard to find; these projects held 93 of them.

## Decision

1. `PlatformRulesTests` in `tests/Build.Tests` checks every project in `source/` that `DevTools.Daemon.Tests` does not.
   A new project is checked from its first commit. `Build.Tests` runs in the CI of daemon, addin and nettest.
2. It checks shape (type, method, complexity, constructor, code-behind, folder) and silent catches: a `catch` for every
   exception that neither rethrows nor uses the exception.
3. `platform.known.txt` holds what existed on 2027-01-01. A number may only go down.
4. Comments, static classes, namespaces and duplicate names stay outside. They would add about 700 lines to the list,
   and the host projects repeat type names on purpose.

## Consequences

- A change that makes listed code worse fails, so it has to improve the code it touches or ask the owner.
- A change that improves listed code must lower its number or delete its line in the same commit.
- A branch that changed platform code meets these limits when it takes `develop`.

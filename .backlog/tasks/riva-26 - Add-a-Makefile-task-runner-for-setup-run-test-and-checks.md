---
id: RIVA-26
title: Add a Makefile task runner for setup, run, test and checks
status: To Do
assignee: []
created_date: '2026-11-27T15:59:00Z'
labels:
  - tooling
milestone: m-3
dependencies:
  - RIVA-21
type: chore
ordinal: 26000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
A reviewer following the README currently has to know which of npm and dotnet to use for each step, and the two documented commands for running the app (build the SPA, then dotnet run) are easy to get half-right. A single Makefile makes the common paths one word each and keeps the CI command list and the local command list in sync. The owner's constraint: a user should never need to type an npm or dotnet command to run or test the app.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 Running make with no target MUST list the available targets with a one-line description of each.
- [ ] #2 make setup MUST install frontend dependencies and restore the pinned .NET local tools from a clean clone.
- [ ] #3 make run MUST build the SPA and start the app on the documented port, serving the Razor shell from the built assets.
- [ ] #4 make dev MUST start the API and the Vite dev server together and MUST stop both when the command is interrupted.
- [ ] #5 make test MUST run the backend and frontend suites plus the frontend type check, and MUST fail when any of them fails.
- [ ] #6 make check MUST run the same gate CI runs: build, both format checks, backend tests, frontend type check, frontend tests and the production build.
- [ ] #7 The targets MUST work on a machine where dotnet is only installed under the home directory and is not on PATH.
- [ ] #8 make clean MUST remove generated build output and MUST NOT delete source files, node_modules or the local database.
- [ ] #9 Every target MUST be declared phony and the Makefile MUST NOT require any tool beyond make, the .NET SDK, npm and the shell.
<!-- AC:END -->

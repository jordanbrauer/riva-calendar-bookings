---
id: RIVA-21
title: Add a CI workflow that builds and tests both stacks
status: To Do
assignee: []
created_date: '2026-11-27T00:55:00Z'
updated_date: '2026-11-27T00:55:00Z'
labels:
  - tooling
  - tests
milestone: m-3
dependencies:
  - RIVA-23
ordinal: 21000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
A fresh checkout is the first time anyone runs the setup on a clean machine, and the documented commands have only ever been exercised here. A single workflow makes that path reproducible and keeps the backend and frontend gates from silently rotting.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 A GitHub Actions workflow MUST run on push and pull_request.
- [ ] #2 It MUST restore local .NET tools, build the solution, and run the backend test suite.
- [ ] #3 It MUST install frontend dependencies with npm ci, then run the type check, the frontend tests, and the production build.
- [ ] #4 The workflow MUST honour the SDK pinned in global.json rather than the runner default.
- [ ] #5 The job MUST fail on any build, test, type check, or formatting failure.
- [ ] #6 The workflow MUST pass on a clean checkout with no manual setup steps.
<!-- AC:END -->

---
id: RIVA-14
title: Add the frontend interaction test
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
labels:
  - frontend
  - tests
milestone: m-2
dependencies:
  - RIVA-12
  - RIVA-13
ordinal: 14000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The assessment requires one frontend interaction test, and stubbing fetch keeps it deterministic without a backend. It should exercise the flow that matters most: a rejected booking surfaced as a conflict rather than a generic failure.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 The test MUST mount the application with a stubbed fetch and MUST NOT require a running backend.
- [ ] #2 It MUST assert that a 409 response renders the conflict message and adds no booking row.
- [ ] #3 It SHOULD assert that a successful cancel removes the row and issues a DELETE for that booking's identity.
- [ ] #4 Assertions MUST target user-visible text and rendered rows rather than internal component state.
- [ ] #5 The test MUST run as part of the standard frontend test command.
<!-- AC:END -->

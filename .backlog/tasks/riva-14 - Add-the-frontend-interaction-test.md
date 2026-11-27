---
id: RIVA-14
title: Add the frontend interaction test
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T00:55:00Z'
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
- [ ] #1 The tests MUST mount the application with a stubbed fetch and MUST NOT require a running backend.
- [ ] #2 A 409 response MUST render the conflict message and MUST NOT add a booking row.
- [ ] #3 A 400 response MUST render the field-level error for the offending field.
- [ ] #4 A successful cancel MUST remove the row and MUST issue a DELETE for that booking's identity.
- [ ] #5 Assertions MUST target user-visible text and rendered rows rather than internal component state.
- [ ] #6 The tests MUST run as part of the standard frontend test command.
<!-- AC:END -->

---
id: RIVA-2
title: Enforce booking invariants in the SQLite schema
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T00:55:00Z'
labels:
  - database
milestone: m-0
dependencies:
  - RIVA-1
ordinal: 2000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
SQLite has no range exclusion constraint, so the invariants it can express must be enforced by the database rather than trusted to controller code. Without that, a bug or a second code path can persist rows that violate the product rules.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 The schema MUST reject a booking whose end is not strictly after its start.
- [ ] #2 The schema MUST reject a booking whose booker name is empty, whitespace only, or longer than 140 characters.
- [ ] #3 The schema MUST reject a second active booking in the same room starting at the same instant.
- [ ] #4 The schema MUST permit bookings at the same instant in different rooms.
- [ ] #5 Direct SQL inserts that violate these rules MUST fail with a constraint error instead of being stored.
<!-- AC:END -->

---
id: RIVA-7
title: Reject overlapping bookings with 409
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
labels:
  - backend
milestone: m-1
dependencies:
  - RIVA-6
priority: high
ordinal: 7000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
This is the central product rule: an active booking must never overlap another in the same room, and the user must be told which booking blocks them. Adjacent intervals stay legal, so the comparison predicate must be half-open.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 A booking overlapping an active booking in the same room MUST return 409 and MUST NOT persist a row.
- [ ] #2 The conflict response MUST identify the blocking booking and its interval so the UI can name it.
- [ ] #3 A booking starting exactly when another ends MUST be accepted with 201.
- [ ] #4 Two bookings at the same instant in different rooms MUST both be accepted.
- [ ] #5 A booking whose only overlap is with a cancelled booking MUST be accepted.
- [ ] #6 Overlap tests MUST treat intervals as half-open so sharing a boundary is not a conflict.
<!-- AC:END -->

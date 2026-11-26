---
id: RIVA-6
title: Create bookings with validation and a stable error contract
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
labels:
  - backend
milestone: m-1
dependencies:
  - RIVA-5
ordinal: 6000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Clear validation errors is an explicit requirement, and the SPA, the tests, and the reviewer all need one machine-readable contract for failures. Without a fixed contract the frontend ends up string-matching prose.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 A valid request MUST return 201 with the created booking including its identity and a Location header.
- [ ] #2 An end at or before the start MUST return 400 with a stable machine-readable field identifier.
- [ ] #3 Start and end falling on different UTC calendar days MUST return 400.
- [ ] #4 A blank or whitespace-only booker name MUST return 400.
- [ ] #5 An unknown room MUST return 404.
- [ ] #6 A request with several invalid fields MUST report all violations in a single RFC 7807 validation body.
- [ ] #7 Input times carrying an offset MUST be normalised to UTC before validation and storage.
<!-- AC:END -->

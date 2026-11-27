---
id: RIVA-6
title: Create bookings with validation and a stable error contract
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T00:55:00Z'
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
- [ ] #2 An end at or before the start MUST return 400 with a field-level error identifying endAt.
- [ ] #3 A booking that ends after the end of the UTC day in which it starts MUST return 400, while a booking ending exactly at midnight MUST be accepted.
- [ ] #4 A booker name that is blank after trimming, or longer than 140 characters, MUST return 400.
- [ ] #5 A booker name containing control characters MUST return 400.
- [ ] #6 An unknown room MUST return 404.
- [ ] #7 A request with several invalid fields MUST report all violations in a single RFC 7807 validation body whose keys are camelCase property names.
- [ ] #8 Input times carrying a UTC offset MUST be normalised to UTC before validation and storage.
<!-- AC:END -->

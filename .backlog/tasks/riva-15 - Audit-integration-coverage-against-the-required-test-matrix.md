---
id: RIVA-15
title: Audit integration coverage against the required test matrix
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
labels:
  - tests
milestone: m-3
dependencies:
  - RIVA-8
  - RIVA-9
  - RIVA-14
ordinal: 15000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The assessment enumerates cases that must be proven by tests, and they do not map one-to-one onto endpoints. This task closes the gap between each endpoint having some test and the required matrix being demonstrably covered.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 Every API action (list rooms, list a day of bookings, create, cancel) MUST have at least one integration test exercising the real HTTP pipeline.
- [ ] #2 Overlapping, adjacent, and previously-cancelled-slot bookings MUST each be verified by querying persisted rows.
- [ ] #3 Invalid times, day-boundary violations, unknown rooms, and malformed dates MUST each have a failing-path test.
- [ ] #4 The concurrent-request test MUST exist and MUST assert both status codes and the single persisted row.
- [ ] #5 The full suite MUST run with no manual setup and MUST NOT depend on the development database.
<!-- AC:END -->

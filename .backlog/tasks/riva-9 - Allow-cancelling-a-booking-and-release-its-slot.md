---
id: RIVA-9
title: Allow cancelling a booking and release its slot
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T00:55:00Z'
labels:
  - backend
milestone: m-1
dependencies:
  - RIVA-7
ordinal: 9000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Cancellation is how a slot becomes bookable again, so it must be reflected in the overlap predicate while preserving what was booked. The failure path matters because a silent no-op would leave users believing a slot is still held.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 DELETE /api/bookings/{id} on an active booking MUST return 204 and MUST mark it cancelled without deleting the row.
- [ ] #2 A cancelled booking MUST NOT appear in the day listing and MUST NOT block new bookings.
- [ ] #3 Cancelling an unknown identity MUST return 404 and MUST NOT change any row.
- [ ] #4 Cancelling an already-cancelled booking MUST return 409 with the snake_case code already_cancelled and MUST NOT change any row.
- [ ] #5 A cancelled booking's slot MUST be bookable again and MUST persist a new active row.
- [ ] #6 Cancellation MUST NOT alter the original start, end, room, or booker name.
<!-- AC:END -->

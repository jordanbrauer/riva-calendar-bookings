---
id: RIVA-24
title: Fix the host-zone clamp on the last representable booking day
status: To Do
assignee: []
created_date: '2026-11-27T13:34:00Z'
labels:
  - backend
  - tests
milestone: m-3
dependencies:
  - RIVA-5
type: bug
ordinal: 24000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Found while auditing coverage for RIVA-15 and reproduced independently: the day listing computes its upper bound as DateTime.MaxValue when the requested day is DateOnly.MaxValue. That value carries DateTimeKind.Unspecified, so the UTC value converter rewrites it against the host zone, and on hosts east of UTC the listing silently drops bookings that start late on 9999-12-31. It is a year-9999 edge case, which is exactly why it survived every other ticket: no ordinary day exercises the clamp.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 The day listing MUST return a booking that starts late on 9999-12-31 regardless of the host time zone.
- [ ] #2 The listing's upper bound MUST be a UTC instant, or MUST NOT be a value whose kind can be reinterpreted by the UTC converter.
- [ ] #3 A regression test MUST fail if the upper bound is passed to the converter as a host-local or unspecified-kind value.
- [ ] #4 Behaviour for every other day, including the ordinary day-window boundary tests, MUST remain unchanged.
- [ ] #5 The full backend suite MUST pass, including under a non-UTC host time zone.
<!-- AC:END -->

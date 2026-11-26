---
id: RIVA-11
title: Render rooms and their bookings for a selected UTC day
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-26T23:58:00Z'
labels:
  - frontend
milestone: m-2
dependencies:
  - RIVA-10
  - RIVA-18
  - RIVA-19
ordinal: 11000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The schedule is the primary screen: users find a free slot by seeing what is taken. The default day and every label must be explicitly UTC because the application rejects local-time ambiguity everywhere else.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 The page MUST display every room and that day's bookings with an explicit UTC label.
- [ ] #2 The initially selected day MUST be the current UTC date.
- [ ] #3 Changing the selected day MUST refetch and MUST replace the previous day's bookings rather than merge them.
- [ ] #4 Adjacent bookings MUST both be listed and MUST NOT be merged into a single entry.
- [ ] #5 A room with no bookings MUST show a distinct empty state, and a failed load MUST show an error instead of an empty schedule.
- [ ] #6 A cancelled booking MUST disappear from the schedule after the refresh that follows cancellation.
<!-- AC:END -->

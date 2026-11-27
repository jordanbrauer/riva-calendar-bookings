---
id: RIVA-11
title: Render rooms and their bookings for a selected UTC day
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T00:55:00Z'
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
- [ ] #1 Every room MUST be rendered as its own section containing that day's bookings, each booking shown as 24-hour HH:mm with an explicit UTC label and the booker's name.
- [ ] #2 The day control MUST be a native date input defaulting to the current UTC date, with a control that returns the view to today in UTC.
- [ ] #3 Changing the selected day MUST refetch and MUST replace the previous day's bookings rather than merge them.
- [ ] #4 Adjacent bookings MUST both be listed and MUST NOT be merged into a single entry.
- [ ] #5 A room with no bookings MUST show a distinct empty state, and a failed load MUST show an error instead of an empty schedule.
- [ ] #6 Cancelled bookings MUST NOT be displayed, and a booking that is cancelled MUST disappear after the refresh that follows cancellation.
<!-- AC:END -->

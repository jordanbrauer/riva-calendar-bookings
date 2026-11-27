---
id: RIVA-12
title: Add the booking form with validation and conflict messaging
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T00:55:00Z'
labels:
  - frontend
milestone: m-2
dependencies:
  - RIVA-11
  - RIVA-18
  - RIVA-19
ordinal: 12000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The form is where the two failure classes become visible to the user: invalid input versus a slot someone already holds. Both must be actionable, and double submission must not produce duplicate attempts.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 The form MUST collect a booker name, a room chosen from a native select, and start and end times entered as HH:mm and composed with the selected UTC day into startAt and endAt.
- [ ] #2 The form MUST reject an end that is not after the start before sending any request, and MUST reject a name longer than 140 characters.
- [ ] #3 Submitting MUST be disabled while a request is in flight and repeated clicks MUST NOT issue a second request.
- [ ] #4 A 400 response MUST show each field error next to its field, MUST preserve the entered values, and MUST announce the errors through an aria-live region.
- [ ] #5 A 409 response MUST show a conflict message naming the room and the blocking interval, distinct from generic failures.
- [ ] #6 A successful create MUST clear the form and show the new booking in the refreshed schedule.
<!-- AC:END -->

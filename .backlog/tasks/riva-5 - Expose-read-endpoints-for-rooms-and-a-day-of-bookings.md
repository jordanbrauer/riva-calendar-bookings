---
id: RIVA-5
title: Expose read endpoints for rooms and a day of bookings
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T00:55:00Z'
labels:
  - backend
milestone: m-1
dependencies:
  - RIVA-4
ordinal: 5000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The UI must show three rooms and their bookings for a selected day, and the definition of that day window is a backend concern the client cannot invent. Returning all rooms' bookings for one UTC day lets the schedule render from a single request.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 GET /api/rooms MUST return 200 listing every room's identity and name.
- [ ] #2 GET /api/bookings with a date query parameter MUST return 200 with one flat array of every active booking whose start falls inside that UTC day, each carrying its room identity and room name.
- [ ] #3 Booking payloads MUST expose startAt and endAt as ISO-8601 UTC instants with a Z suffix.
- [ ] #4 A missing or unparseable date MUST return 400 with a field-level error and MUST NOT return an unfiltered booking list.
- [ ] #5 Cancelled bookings MUST NOT appear in the day listing.
- [ ] #6 Results MUST be ordered deterministically by room and then start time.
- [ ] #7 Responses MUST be application/json and MUST NOT serialise EF navigation cycles.
<!-- AC:END -->

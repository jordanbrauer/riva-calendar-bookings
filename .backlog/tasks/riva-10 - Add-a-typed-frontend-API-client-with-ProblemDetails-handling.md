---
id: RIVA-10
title: Add a typed frontend API client with ProblemDetails handling
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T00:55:00Z'
labels:
  - frontend
milestone: m-2
dependencies: []
ordinal: 10000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Every view needs one seam to the backend so a shifting contract costs one file, and web/src/api.ts currently only knows the health endpoint. The client must also preserve enough error detail for the UI to tell bad input apart from a booking conflict.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 The client MUST expose typed functions for listing rooms, listing a day of bookings, creating a booking, and cancelling a booking.
- [ ] #2 Failures MUST reject with a typed error carrying the HTTP status, a human-readable message, and field-level errors parsed from an RFC 7807 body.
- [ ] #3 The client MUST expose the server's snake_case error code so callers can distinguish a conflict from an already-cancelled booking without matching on message text.
- [ ] #4 A non-JSON or empty error body MUST degrade to a generic readable message.
- [ ] #5 The client MUST pass UTC instants through unchanged and MUST NOT format or localise times.
<!-- AC:END -->

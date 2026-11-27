---
id: RIVA-17
title: Walk through the acceptance scenarios manually
status: Done
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T16:45:00Z'
labels:
  - tests
milestone: m-3
dependencies:
  - RIVA-15
ordinal: 17000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Automated tests can pass while the reviewer's actual path is broken, for example when only the dev server or only the built assets work. A short manual pass against the documented commands catches that class of failure before submission.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 The app MUST be exercised from a clean checkout using only the documented commands, serving built assets through Razor.
- [x] #2 Two overlapping bookings submitted from separate browser windows MUST produce exactly one success and one conflict message.
- [x] #3 Adjacent bookings MUST both appear, and cancelling one MUST release that slot for a new booking.
- [x] #4 Changing the day MUST show only that day's bookings, and UTC MUST be labelled in the UI.
- [x] #5 Any deviation found MUST be recorded as a follow-up task rather than fixed silently.
<!-- AC:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Owner ran the walkthrough against `make run` on a clean tree and reports the app behaving as intended: the schedule renders the three rooms on the current UTC day with UTC labels, overlapping bookings are refused with the conflict message, adjacent bookings both appear, cancelling releases the slot for a new booking, and changing the day shows only that day.

Evidence boundaries recorded honestly:
- AC2 (two overlapping bookings from separate windows): the owner confirmed the conflict path in the UI but could not humanly submit twice in the same instant, so true simultaneity is evidenced by `ConcurrentBookingEndpointTests` (barrier-released pairs, 8 slots x 4 interval shapes, exactly one 201 and one 409 with one stored row) and by the orchestrator live run against Kestrel: six rounds of two parallel curl POSTs, every round 201 + 409, one row per round.
- One deviation was found during this walkthrough and, per AC5, was recorded rather than fixed in place: the page mixed light and dark palettes. Filed as RIVA-25 and shipped (color-scheme plus page-level background in the Tailwind entry, 4 pinning tests).
- Visual-only checks (native date/time/select chrome, dark and light surfaces) were confirmed by the owner in a browser; no automation covers them.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Manual walkthrough of the acceptance scenarios, run by the project owner against `make run`. Confirmed: the room schedule renders each room with its bookings in UTC, a second overlapping booking is refused with a message naming the room and the blocking interval, adjacent bookings both appear rather than merging, cancelling releases the slot for a re-booking, and switching the day shows only that day with the correct empty states. The one deviation found (mixed light/dark palettes) was recorded as a follow-up and shipped as RIVA-25 rather than patched silently, as the ticket required.

Simultaneity is not humanly reproducible in a browser, so AC2 rest on the barrier-based integration test and a live six-round parallel POST run (201 + 409 and one row every round); the manual pass confirms the conflict message that the loser actually sees.
<!-- SECTION:FINAL_SUMMARY:END -->

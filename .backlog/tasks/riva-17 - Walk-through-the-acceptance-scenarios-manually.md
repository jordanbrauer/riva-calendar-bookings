---
id: RIVA-17
title: Walk through the acceptance scenarios manually
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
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
- [ ] #1 The app MUST be exercised from a clean checkout using only the documented commands, serving built assets through Razor.
- [ ] #2 Two overlapping bookings submitted from separate browser windows MUST produce exactly one success and one conflict message.
- [ ] #3 Adjacent bookings MUST both appear, and cancelling one MUST release that slot for a new booking.
- [ ] #4 Changing the day MUST show only that day's bookings, and UTC MUST be labelled in the UI.
- [ ] #5 Any deviation found MUST be recorded as a follow-up task rather than fixed silently.
<!-- AC:END -->

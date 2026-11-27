---
id: RIVA-13
title: Add cancellation controls to the schedule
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
ordinal: 13000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Cancelling is the only destructive action, so its failure paths matter as much as its success path: a stale row or a silent failure would leave users believing a slot is free when it is not.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 Each displayed booking MUST offer a cancel control that targets only that booking and carries an accessible label.
- [ ] #2 Clicking cancel MUST send the request immediately without a confirmation dialog.
- [ ] #3 A successful cancel MUST refresh the schedule and the booking MUST no longer be displayed.
- [ ] #4 A failed cancel, including the already-cancelled conflict, MUST show a readable message and MUST refresh the schedule instead of leaving stale rows.
- [ ] #5 Repeated clicks on one cancel control MUST NOT issue duplicate requests.
- [ ] #6 After a cancel, the released slot MUST be bookable through the form without reloading the page.
<!-- AC:END -->

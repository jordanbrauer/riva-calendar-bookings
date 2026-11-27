---
id: RIVA-22
title: Make the schedule responsive with loading and feedback polish
status: To Do
assignee: []
created_date: '2026-11-27T00:55:00Z'
labels:
  - frontend
milestone: m-2
dependencies:
  - RIVA-14
ordinal: 22000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The functional UI is deliberately plain so the concurrency behaviour is the thing under review; this ticket is the follow-up that makes it feel finished. It is last on purpose: polish on top of a stable, tested interaction, never a substitute for it.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 The schedule MUST remain usable at narrow viewport widths with a single-column layout and MUST use a wider multi-column room layout on large screens.
- [ ] #2 Requests in flight MUST show a loading treatment that is distinct from both the empty state and the error state.
- [ ] #3 Create and cancel outcomes MUST be conveyed by an accessible transient message in addition to any inline text.
- [ ] #4 Motion MUST respect prefers-reduced-motion.
- [ ] #5 The existing frontend tests MUST still pass and the API contract MUST NOT change.
<!-- AC:END -->

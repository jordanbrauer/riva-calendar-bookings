---
id: RIVA-14
title: Add the frontend interaction test
status: Done
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T06:30:00Z'
labels:
  - frontend
  - tests
milestone: m-2
dependencies:
  - RIVA-12
  - RIVA-13
ordinal: 14000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The assessment requires one frontend interaction test, and stubbing fetch keeps it deterministic without a backend. It should exercise the flow that matters most: a rejected booking surfaced as a conflict rather than a generic failure.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 The tests MUST mount the application with a stubbed fetch and MUST NOT require a running backend.
- [x] #2 A 409 response MUST render the conflict message and MUST NOT add a booking row.
- [x] #3 A 400 response MUST render the field-level error for the offending field.
- [x] #4 A successful cancel MUST remove the row and MUST issue a DELETE for that booking's identity.
- [x] #5 Assertions MUST target user-visible text and rendered rows rather than internal component state.
- [x] #6 The tests MUST run as part of the standard frontend test command.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Add web/src/interaction.test.ts: mount the composed App.vue with a fetch stub routed by method+path (not call order) that records every request, and pin the UTC day.
2. AC2: POST /api/bookings answers 409 booking_conflict with a nested blocking booking; assert the conflict alert names that room and interval, that no booking row is added (only the pre-existing rows remain), and the recorded POST body.
3. AC3: POST answers 400 validation_failed keyed by bookerName; assert the message renders next to the booker-name field only, is announced, the typed value is kept, and the schedule is unchanged.
4. AC4: seed two rows, cancel one, DELETE 204 then a listing without it; assert exactly one DELETE for that identity, the row disappears, the other row stays, and the success text is shown.
5. AC1/AC5/AC6: every case mounts App with the stubbed fetch (no backend, unrouted request fails), asserts only rendered text/rows plus recorded requests (never wrapper.vm), and is picked up by the existing src/**/*.test.ts include.
6. Verify: npm run typecheck, npm test, npm run format:check, npm run build; dotnet build/test/format gates; mutation checks that each case fails when its behaviour regresses.
7. Fresh subagent review, fix findings, finalize the ticket, land one commit.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implementation (base df9bac3), tests only — no application behaviour or markup changed:
- `web/src/interaction.test.ts` (new, 3 cases): mounts the composed `App.vue` with `fetch` stubbed and asserts through the DOM. The stub routes by `METHOD /path` (never by call order), records every request with its serialised body, and throws on an unrouted request, so no case can reach a backend. The UTC day is pinned by faking only `Date`.
- AC2: seeds one existing Room A booking (Ada Lovelace 10:00–11:00), submits Grace Hopper 10:30–11:30, and answers POST with the controller's real 409 body (`code: booking_conflict` plus the nested `booking`). Asserts the conflict block (role=alert) names Room A and 10:00/11:00 UTC, no generic failure or success block, exactly one rendered booking row (the pre-existing one) with no Grace row, and the POST body is the composed 10:30–11:30 interval.
- AC3: answers POST with a 400 `validation_failed` body keyed `bookerName` ("The booker name cannot contain control characters.", reachable because the form cannot predict that server rule). Asserts the message renders inside the booker-name field container only, is announced through the live region, other field containers do not contain it, the typed name/start/end are kept, the schedule shows no booking row, and no conflict/failure/success block appears.
- AC4: seeds two Room A rows, clicks the cancel control found inside Grace Hopper's rendered row, answers DELETE /api/bookings/2 with 204 and the subsequent listing without id 2. Asserts exactly one DELETE for `/api/bookings/2` and no other, the row gone from the re-read schedule, Ada's row still rendered, and the role=status success text names the 11:00–12:00 UTC Room A booking.
- AC5: no `wrapper.vm` anywhere; assertions are rendered text/rows, field containers, input DOM values and the recorded requests (method, URL, body).
- AC6: picked up by the existing `src/**/*.test.ts` include; suite is now 85 tests across 10 files.
Mutation checks (each applied to app code, run, then reverted): removing the form's 409 conflict branch fails AC2; treating a 409 as success fails AC2; routing 400s to the generic failure instead of `adoptFieldErrors` fails AC3; removing the DELETE call fails AC4; sending DELETE for the wrong identity fails AC4; removing the `refresh()` in `useCancellation`'s finally fails AC4; merging instead of replacing the listing on refresh fails AC4.
Gates: `npm run typecheck`, 85 Vitest tests / 10 files, `npm run format:check`, `npm run build`; `dotnet build` 0 warnings, 152 backend tests, `dotnet format --verify-no-changes`.

Review round 1 (fresh general-purpose subagent, no author context): 6/6 ACs PASS, 0 blocking findings. It read the new file and the app code, re-ran every gate independently (`dotnet build` 0 warnings, 152 backend tests, `dotnet format --verify-no-changes`, typecheck, 85 Vitest tests over 10 files, `biome ci`, `vite build`), and ran 10 mutation checks of which all 10 were caught: 409 branch removed, 409 treated as success, 400 routed to the generic failure, DELETE call removed, DELETE for a wrong identity, refresh removed from finally, listing merged instead of replaced, listing path drifted, inline booker-name error removed, blocking room name dropped from the conflict text. Final tree after its reversions: only `web/src/interaction.test.ts` (new) and this task file modified. Nits left deliberately: per-file test helpers match the existing style (RIVA-13 accepted the same); the AC4 case does not re-assert "no confirmation" because RIVA-13's `App.test.ts` already pins that settled decision; the day is proven on the POST body rather than the listing query.

AC evidence: 1) all three cases `mount(App)` with `vi.stubGlobal('fetch', …)` routed by `METHOD /path`, and an unrouted request throws (mutation of a path fails all three); no server is started. 2) `renders the conflict for a rejected booking and adds no booking row` asserts the role=alert conflict block naming Room A and 10:00–11:00 UTC, exactly one booking row (the pre-existing Ada row) and no Grace row. 3) `renders a 400 field error beside the offending field and adds no booking row` asserts the server message inside the booker-name field container only, announced via the live region, with zero rows added. 4) `cancels one booking with a DELETE for its identity and removes its row` asserts exactly `DELETE /api/bookings/2` and the removed row after the re-read. 5) no `wrapper.vm`/`findComponent`/`emitted`; only rendered text/rows, DOM input values and recorded requests. 6) `npm test` picks the file up via `src/**/*.test.ts`: 10 files / 85 tests.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Changed: added `web/src/interaction.test.ts`, the assessment's required frontend interaction test, and nothing else — no application behaviour or markup was touched. It mounts the composed `App.vue` (composable + form + schedule + client) with `fetch` stubbed. The stub routes by `METHOD /path` rather than call order, records each request and its serialised body, and throws on anything unrouted, so the file needs no backend. Three cases cover the required outcomes: a 409 `booking_conflict` renders the conflict alert naming the blocking room and interval while the schedule keeps only the pre-existing row; a 400 `validation_failed` renders the message beside the offending (booker-name) field and adds no row; and cancelling one of two rows issues exactly `DELETE /api/bookings/2`, then shows the row gone after the re-read with the success text naming the booking. Assertions use rendered text/rows, DOM input values and recorded requests only.
Why: the assessment explicitly requires one frontend interaction test, and the interaction that matters most is a rejected booking surfacing as a conflict rather than a generic failure; a cross-cutting file proves the real wiring, which component tests cannot.
Verification: 3 new Vitest cases (suite now 85 tests over 10 files), `npm run typecheck`, `npm run format:check`, `npm run build`; `dotnet build` 0 warnings, 152 backend tests, `dotnet format --verify-no-changes`. Ten mutation checks against app code (409/400 routing, cancel request identity, refresh, listing replacement, conflict text) each failed the interaction test. Independent review: 6/6 ACs PASS, 0 blocking findings.
Risks/follow-ups: test helpers are duplicated per file, matching the existing test-file style; there is no browser/live-backend run in this file by design (AC1 requires the stub). RIVA-15 audits the full test matrix and RIVA-22 owns UI polish; neither is affected.
<!-- SECTION:FINAL_SUMMARY:END -->

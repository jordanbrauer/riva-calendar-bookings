---
id: RIVA-13
title: Add cancellation controls to the schedule
status: Done
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T06:24:00Z'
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
- [x] #1 Each displayed booking MUST offer a cancel control that targets only that booking and carries an accessible label.
- [x] #2 Clicking cancel MUST send the request immediately without a confirmation dialog.
- [x] #3 A successful cancel MUST refresh the schedule and the booking MUST no longer be displayed.
- [x] #4 A failed cancel, including the already-cancelled conflict, MUST show a readable message and MUST refresh the schedule instead of leaving stale rows.
- [x] #5 Repeated clicks on one cancel control MUST NOT issue duplicate requests.
- [x] #6 After a cancel, the released slot MUST be bookable through the form without reloading the page.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Add `web/src/useCancellation.ts`: owns the in-flight booking ids and one feedback message, sends `cancelBooking(id)` immediately (no confirmation), guards a second cancel of the same row, and calls the schedule `refresh()` after success and after every failure, including 409 `already_cancelled`. Tests in `web/src/useCancellation.test.ts` (success, in-flight repeat no-op, concurrent distinct rows, 409 already-cancelled/404/503/network failures each refreshing).
2. Add an icon-only cancel control per booking row to `web/src/components/BookingList.vue` (per-glyph Heroicons `XMarkIcon`, `sr-only` label naming booker + room + interval, `disabled` + `aria-busy` while its own request is in flight) that emits `cancel` with only its booking; forward the prop/event through `web/src/components/RoomCard.vue`. Tests in `BookingList.test.ts` (one control per row, distinct accessible labels, emits only its own booking, only the in-flight row disabled).
3. Wire `useCancellation(refresh)` into `web/src/App.vue`: success banner `role="status"` and failure banner `role="alert"` (the live-region pattern RIVA-12 established), no `window.confirm`.
4. App-level tests in `web/src/App.test.ts` for AC2-AC6: immediate DELETE for the clicked row with no confirm, row gone + successful text after the refresh, 409 already-cancelled readable failure + refetched listing, double click issues one DELETE, and the freed slot booked again through the form without reloading (POST + new row).
5. Verify: `npm run typecheck`, `npm test`, `npm run format:check`, `npm run build`; `dotnet build`/`dotnet test`/`dotnet format --verify-no-changes`; live smoke driving the real `App.vue` against `dotnet run` on a throwaway SQLite file for create -> cancel -> rebook of the freed slot and the double-cancel 409 path.
6. Fresh subagent review, fix findings, finalize the ticket, land one commit.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implementation (base a80dfe2), frontend only — the backend cancel endpoint already existed and is unchanged:
- `web/src/useCancellation.ts` (new): owns the in-flight booking ids (`cancellingIds`) and one feedback message. `cancel(booking)` sends `cancelBooking(id)` (DELETE) immediately — no confirmation — guards a second cancel of the same id, clears the previous message, and calls the schedule `refresh()` in `finally`, so a success and every failure (409 already_cancelled, 404 booking_not_found, 503 database_busy, network) all re-read the day. Requests are tracked per booking id, so another row stays usable while one is in flight. Messages name the booking (interval, room, booker); 409 already_cancelled and 404 booking_not_found get a stale-screen explanation plus "It has been refreshed.", other failures append the server detail.
- `web/src/components/BookingList.vue`: icon-only `XMarkIcon` control per row (per-glyph import), `data-testid="cancel-booking"`, `sr-only` label "Cancel the HH:mm–HH:mm UTC booking for <booker> in <room>", `:disabled` + `aria-busy` from `cancellingIds`, emits `cancel` with only its own booking. `RoomCard.vue` forwards the prop/event; `App.vue` calls `useCancellation(refresh)` and renders a `role="status"` success banner and a `role="alert"` failure banner (the live-region pattern RIVA-12 established) above the schedule.
- Tests: `web/src/useCancellation.test.ts` (8: success + refresh, in-flight repeat = one DELETE, two different rows concurrently, 409 already-cancelled, 404, 503, network, message reset), `BookingList.test.ts` (+3: distinct accessible names per row, emits only the clicked booking, only the in-flight row disabled + aria-busy), `App.test.ts` (+4: click sends DELETE for that id with no confirm and drops the row after the refetch, double click in flight = one DELETE + disabled, 409 already-cancelled shows readable alert + refetched empty state, freed slot rebooked through the same mounted form via POST). Suite 82 tests / 9 files.
Evidence: mutation checks — removing the composable guard fails the repeat-click test; removing `refresh()` from `finally` fails 9 tests; refreshing only on success fails 5 failure-path tests; dropping the booker from the cancel label fails the label test; removing `:disabled` fails the double-click/disabled tests. Live smoke (throwaway Vitest file, deleted): the real `App.vue` against `dotnet run` on 127.0.0.1:5099 with a throwaway SQLite file created "Live Smoke" 10:00–11:00, cancelled it from its row (row gone, success banner names the interval/booker), rebooked the freed 10:00–11:00 slot through the same mounted form ("Rebooked Live", row + "Booking created."), and clicked the cancel control of a booking cancelled out of band: the real 409 `already_cancelled` rendered role=alert "The schedule was out of date: the 12:00–13:00 UTC Room A booking for Stale Row was already cancelled. It has been refreshed.", the row vanished on the refetch, and a repeat DELETE still answered 409 `already_cancelled`. SQLite rows after: 1 Live Smoke cancelled=1, 2 Rebooked Live cancelled=0 at the same instant, 3 Stale Row cancelled=1. `GET /`, `/api/health` and `/assets/index.js` 200 from the built wwwroot; the throwaway database was removed.
Gates: `npm run typecheck`, 82 Vitest tests, `npm run format:check`, `npm run build` (new utilities present in the emitted CSS); `dotnet build` 0 warnings, 152 backend tests, `dotnet format --verify-no-changes`.

Review round 1 (fresh subagent, no author context; live backend on 127.0.0.1:5098 with its own throwaway SQLite file): 6/6 ACs PASS, 0 blocking findings. It independently re-ran every gate (`dotnet build` 0 warnings, 152 backend tests, `dotnet format --verify-no-changes`, typecheck, 82 Vitest tests, `biome ci`, `vite build`) and served `/`, `/api/health`, `/assets/index.js`, `/assets/index.css` 200. Mutation checks it ran: removed in-flight guard, `refresh()` removed from `finally`, refresh only on success, `:disabled` removed, room dropped from the cancel label, 409 treated as success, failure banner `role` changed to `status`, `:cancelling-ids` no longer passed, message reset removed — all caught. Its live DOM run confirmed AC1-AC6 against the real API, including two rows cancelled in the same tick (two DELETEs, both rows gone) and the real 409 `already_cancelled` path. It could not verify real screen-reader output (no browser/AT available) or a live 503 lock; the roles/attributes and the stubbed 503 path were checked instead.
Nits fixed after that review: the 404 `booking_not_found` message now names the booking like the others ("The schedule was out of date: the 10:00–11:00 UTC Room A booking for Ada Lovelace no longer exists, so it could not be cancelled. It has been refreshed.") and the repeat-click test no longer awaits the second `cancel()`, so removing the guard fails it in ~2ms (verified) instead of hanging until the 5s timeout.
Nits deliberately left: one feedback slot, so two concurrent cancellations show the last completion (accepted: the plan specifies one message and the per-row tracking is what the settled decision asked for); the banner is not cleared on a day change and is inserted with its text rather than in an always-mounted `aria-live` wrapper (RIVA-22 owns transient/live-region polish); `aria-busy="false"` renders on idle controls (harmless, explicit); the test helpers are duplicated per file, matching the existing test-file style.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Changed: cancellation controls for the day schedule. New `web/src/useCancellation.ts` owns the in-flight booking ids and one feedback message, sends `DELETE /api/bookings/{id}` the moment the control is clicked (no confirmation), guards a second cancel of the same row, tracks requests per booking so another row stays usable, and calls `useBookings.refresh()` in `finally` — after a success and after every failure — so the server, not the client, decides which rows are still active. `BookingList.vue` renders one icon-only `XMarkIcon` control per row with a visually hidden label naming the booker, room and UTC interval, disabled and `aria-busy` while its own request is in flight, emitting only that row's booking; `RoomCard.vue` forwards it and `App.vue` renders a `role="status"` success banner and a `role="alert"` failure banner, the live-region pattern RIVA-12 established. A 409 `already_cancelled` (and a 404 `booking_not_found`) is reported as a failure that explains the screen was stale, and all of them refresh. No backend change: the endpoint already existed.
Why: cancelling is the only destructive action, so a silent failure or a stale row would leave users believing a slot is free when it is not, while a successful cancel has to make the slot visibly bookable again immediately.
Verification: `npm run typecheck`, 82 Vitest tests over 9 files, `npm run format:check`, `npm run build` (new utilities in the emitted CSS); `dotnet build` 0 warnings, 152 backend tests, `dotnet format --verify-no-changes`. Live smoke with a throwaway SQLite file (deleted, no *.db in the repo): the real `App.vue` against `dotnet run` created a 10:00–11:00 booking, cancelled it from its row (row gone, success banner names the interval and booker), rebooked the freed slot through the same mounted form ("Booking created." plus the new row and the DB row), and clicked the cancel control of a booking cancelled out of band — the real 409 `already_cancelled` rendered role=alert "The schedule was out of date: the 12:00–13:00 UTC Room A booking for Stale Row was already cancelled. It has been refreshed.", the row vanished on the refetch, and a repeat DELETE still answered 409. SQLite showed the cancelled rows kept with `CancelledAt` set beside a new active row on the same instant. Mutation checks: removing the in-flight guard, the `finally` refresh, refreshing only on success, `:disabled`, the booker/room in the label, the 409 failure branch, the alert role, the prop wiring, or the message reset each fails specific tests. Independent review: 6/6 ACs PASS, 0 blocking findings.
Risks/follow-ups: RIVA-14 owns the required cross-cutting frontend interaction test (its AC4 already expects the successful cancel DELETE), RIVA-22 owns transient message lifetime, an always-mounted live region and responsive polish. One feedback slot means two concurrent cancellations show the last completion.
<!-- SECTION:FINAL_SUMMARY:END -->

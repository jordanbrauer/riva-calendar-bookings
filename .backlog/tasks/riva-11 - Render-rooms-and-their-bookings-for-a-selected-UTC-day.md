---
id: RIVA-11
title: Render rooms and their bookings for a selected UTC day
status: Done
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T06:02:00Z'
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
- [x] #1 Every room MUST be rendered as its own section containing that day's bookings, each booking shown as 24-hour HH:mm with an explicit UTC label and the booker's name.
- [x] #2 The day control MUST be a native date input defaulting to the current UTC date, with a control that returns the view to today in UTC.
- [x] #3 Changing the selected day MUST refetch and MUST replace the previous day's bookings rather than merge them.
- [x] #4 Adjacent bookings MUST both be listed and MUST NOT be merged into a single entry.
- [x] #5 A room with no bookings MUST show a distinct empty state, and a failed load MUST show an error instead of an empty schedule.
- [x] #6 Cancelled bookings MUST NOT be displayed, and a booking that is cancelled MUST disappear after the refresh that follows cancellation.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Add `web/src/time.ts`: `todayUtc()` (UTC calendar date of the current instant) and `formatUtcTime(iso)` (zero-padded 24-hour `HH:mm` read from the UTC instant), with `web/src/time.test.ts` proving the UTC (not local) derivation via getter traps and the 24-hour format.
2. Add `web/src/useBookings.ts` composable owning the data: `day` defaulting to today in UTC, `rooms`, `bookings`, `state` (loading/ready/error), `error` as an `ApiError`, `load()` via `Promise.all([listRooms(), listBookings(day)])` that REPLACES bookings, `selectDay()`, `returnToToday()`, `refresh()` for later tickets, `bookingsOf(roomId)` grouping; plus a monotonic request guard so a slow earlier day cannot overwrite the current one. Tests in `web/src/useBookings.test.ts` (stubbed fetch).
3. Add SFCs under `web/src/components/`: `DayPicker.vue` (native `type="date"` bound to the selected UTC day + a `Today (UTC)` control), `BookingList.vue` (one row per booking: `HH:mm–HH:mm UTC` + booker name, adjacent bookings never merged), `RoomCard.vue` (one `<section>` per room, distinct empty state). Per-glyph Heroicons, Tailwind utilities only. Component tests for each.
4. Rewrite `web/src/App.vue` as the composition root (heading, UTC note, day picker, plain loading / error-with-retry / room-section states) and replace the boilerplate health assertions in `web/src/App.test.ts` with schedule tests: room sections + per-booking UTC times + booker names, day change refetching and replacing the previous day, empty state, failed load error, and a cancelled booking disappearing after `refresh()`.
5. Verify: `npm run typecheck`, `npm test`, `npm run format:check`, `npm run build`; `dotnet build/test` and `dotnet format --verify-no-changes`; live smoke of the built SPA against `dotnet run` on a throwaway SQLite database (rooms, day list, cancel + refresh).
6. Fresh subagent review, fix findings, then finalize the ticket and land one commit.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implementation (base deb6f37):
- `web/src/time.ts`: `todayUtc(now)` derives the `yyyy-MM-dd` day from the instant's UTC date (`toISOString().slice(0,10)`), and `formatUtcTime(iso)` renders `HH:mm` from the UTC instant; an unparseable instant is returned unchanged rather than throwing mid-render. No `Intl`/locale formatting anywhere.
- `web/src/useBookings.ts`: the one owner of the schedule data. `day` defaults to `todayUtc()`, the first load starts with the composable, `selectDay()` sets the day and reloads, `refresh()` re-reads the current day on demand for RIVA-13, `bookingsOf(roomId)` groups the flat listing by room, and a monotonic load counter drops a response for a day the user already left. The listing is assigned (`bookings.value = fetched`) so a day change replaces the previous day; a rejected `fetch` (a `TypeError`, not an `ApiError`) is normalised into an `ApiError` with status 0 so the UI renders one error shape. A failed load clears the rows and sets `state = error`.
- `web/src/components/`: `DayPicker.vue` (native `type="date"` bound to the selected UTC day, ignores a cleared value, `Today (UTC)` control emitting today's UTC date), `BookingList.vue` (one `<li>` per booking: `HH:mm–HH:mm UTC` plus booker name; no merging), `RoomCard.vue` (one `<section>` with an `<h2>` per room and a distinct empty state). Per-glyph Heroicons, Tailwind utilities only, no `<style>` blocks, no responsive grid (left to RIVA-22).
- `web/src/App.vue`: composition root only — heading with an explicit "Every time below is shown in UTC" note, day control, plain `role="status"` loading text, `role="alert"` error state with a Try again button, otherwise the room sections. No form, no cancel controls, no toasts/skeletons (RIVA-12/13/22).
- Tests: `web/src/time.test.ts`, `web/src/useBookings.test.ts` (harness with a render function), `web/src/components/{DayPicker,BookingList,RoomCard}.test.ts`, and a rewritten `web/src/App.test.ts`; the boilerplate health assertions are gone. 44 frontend tests total.
Decisions: the composable lives at `web/src/useBookings.ts` (flat, next to `api.ts`, since `web/src/` has no `composables/` convention) and there is no watcher on `day` — the setter loads explicitly so there is no double-fetch and the load order is the caller's. `todayUtc`/`formatUtcTime` live in `web/src/time.ts` so the UTC rule has one home.
Evidence: mutation checks — replacing the listing assignment with a concat fails the App replace test; reading `getHours()` in `formatUtcTime` fails 4 time tests; deriving the day from local getters fails 2; removing the stale-load guard fails `drops a response for a day the user already left`. Live smoke (throwaway Vitest file, deleted): the real `App.vue` mounted against `dotnet run` on 127.0.0.1:5099 with a throwaway SQLite file seeded over `POST /api/bookings` rendered Room A with two adjacent `HH:mm UTC` rows and Room C's empty state, a day change to an empty day replaced all rows with empty states, and cancelling booking 1 through the real `cancelBooking` followed by `refresh()` removed it. `GET /` and `/assets/index.js|css` served 200 from the built wwwroot.
Gates: typecheck, 44 Vitest tests, `biome ci`, `vite build`; `dotnet build` (0 warnings), 152 backend tests, `dotnet format --verify-no-changes`.

Review round 1 (fresh subagent): 6/6 ACs PASS, 0 blocking findings; three nits fixed afterwards — `DayPicker` now restores a cleared native input to the day still on screen (so the control cannot go blank while the schedule keeps a day), the App/composable/DayPicker UTC-default tests moved to the instant `2026-03-03T04:30:00Z` (UTC date 03-03, EST date 03-02) so they distinguish a UTC default from a local one outside `time.test.ts`'s getter-trap test, and the ready state renders "No rooms are available." instead of a blank page when the room list is empty. Final state is 45 frontend tests (7 files), not 44, and the DayPicker note above about a cleared value describes the original behaviour, not the final one. Review round 2 (fresh subagent): 6/6 ACs PASS, 0 blocking findings; it re-verified every AC at DOM level against the live API and mutation-tested merge-instead-of-replace, a no-op `refresh`, local-hour formatting, local-date `todayUtc`, a failure rendered as ready, and the missing cleared-input restore. Left deliberately: no in-app refresh control (RIVA-13 wires the composable's `refresh()` after a cancel), loading live-region/animation polish is RIVA-22's, and `getHealth` remains in `api.ts` as the RIVA-10 boilerplate artefact although the shell no longer calls it.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Changed: added the schedule screen — `web/src/time.ts` (UTC day derivation and 24-hour `HH:mm` rendering), `web/src/useBookings.ts` (the composable owning day, rooms, bookings, loading/error state, on-demand `refresh()` and per-room grouping, with a stale-response guard), `web/src/components/DayPicker.vue` (native date input defaulting to today in UTC plus a `Today (UTC)` control), `BookingList.vue` (one row per booking: `HH:mm–HH:mm UTC` and the booker name), `RoomCard.vue` (one `<section>` per room with a distinct empty state), and `App.vue` rewritten as the composition root (UTC note, day control, plain loading/error-with-retry, room sections). Tests: new `time`, `useBookings`, `DayPicker`, `BookingList` and `RoomCard` suites plus a rewritten `App.test.ts`; the boilerplate health-status assertions are gone. 45 frontend tests across 7 files.
Why: the schedule is the primary screen — users find a free slot by seeing what is taken — and every label has to be explicitly UTC because the API rejects local-time ambiguity everywhere else.
Verification: `npm run typecheck`, 45 Vitest tests, `biome ci`, `vite build`; `dotnet build` 0 warnings, 152 backend tests, `dotnet format --verify-no-changes`. Live smoke against a running API with a throwaway SQLite file: the real components rendered Room A with two adjacent `HH:mm UTC` rows and Room C's empty state, a day change replaced every row with the new day's, a failed day request rendered `role="alert"` with no room sections, and cancelling a booking through the real client followed by a refresh removed its row. Built `/`, `/assets/index.js` and `/assets/index.css` serve 200. Mutation checks: merge-instead-of-replace, local-hour formatting, local-date `todayUtc`, a removed stale-load guard, a no-op `refresh` and a failure rendered as ready each fail specific tests. Independent review: round 1 and round 2 both 6/6 ACs PASS with 0 blocking findings.
Risks/follow-ups: RIVA-13 must call the composable's `refresh()` after a successful and a failed cancel so a cancelled row disappears; RIVA-22 owns the loading treatment, responsive layout and toast/live-region polish. `getHealth` in `web/src/api.ts` is now unused client surface kept from RIVA-10.
<!-- SECTION:FINAL_SUMMARY:END -->

---
id: RIVA-12
title: Add the booking form with validation and conflict messaging
status: Done
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T06:13:00Z'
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
- [x] #1 The form MUST collect a booker name, a room chosen from a native select, and start and end times entered as HH:mm and composed with the selected UTC day into startAt and endAt.
- [x] #2 The form MUST reject an end that is not after the start before sending any request, and MUST reject a name longer than 140 characters.
- [x] #3 Submitting MUST be disabled while a request is in flight and repeated clicks MUST NOT issue a second request.
- [x] #4 A 400 response MUST show each field error next to its field, MUST preserve the entered values, and MUST announce the errors through an aria-live region.
- [x] #5 A 409 response MUST show a conflict message naming the room and the blocking interval, distinct from generic failures.
- [x] #6 A successful create MUST clear the form and show the new booking in the refreshed schedule.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Extend `web/src/time.ts` with `composeUtcInstant(day, hhmm)`: composes the selected `yyyy-MM-dd` day and the `HH:mm` a time input yields into an ISO-8601 `Z` instant, returning null for a malformed part so the form reports the field instead of sending a bad instant. Tests in `web/src/time.test.ts` (UTC-only, no local conversion, `HH:mm:00` accepted, malformed rejected).
2. Add `web/src/components/BookingForm.vue`: name input, native room `<select>` defaulting to the first room, `type="time"` start/end inputs, UTC day echoed in the form text. Client validation rejects blank/over-140 names, a missing room and an end that is not after the start before any request; submit is disabled while in flight and handler-guarded against double submit. A 400 maps `ApiError.fieldErrors` (camelCase and framework `$.` keys) next to each field, keeps the typed values and announces them through an always-mounted `aria-live` region; a 409 renders a distinct conflict block naming `booking.roomName` and the blocking interval via `formatUtcTime`; other failures get a separate generic block. Success clears the form and emits `created`. Tailwind utilities only, per-glyph Heroicons, labelled inputs, visible focus.
3. Wire into `web/src/App.vue` (form above the schedule, `@created="refresh"`), keeping the form mounted across loading/ready so a refresh never drops typed input.
4. Component tests in `web/src/components/BookingForm.test.ts` for AC1-AC6 (request body composition, both client rejections with zero requests, in-flight disable plus double-click no-op, 400 field placement/preservation/announcement, 409 conflict text distinct from generic failure, success clearing) and an `App.test.ts` case proving the created booking appears in the refreshed schedule and that the form follows the selected day.
5. Verify: `npm run typecheck`, `npm test`, `npm run format:check`, `npm run build`; `dotnet build/test`, `dotnet format --verify-no-changes`; live smoke against `dotnet run` on a throwaway SQLite file (create, 400, 409, success refresh).
6. Fresh subagent review, fix findings, finalize the ticket, land one commit.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implementation (base aa84b21):
- `web/src/time.ts`: added `composeUtcInstant(day, hhmm)` — composes a `yyyy-MM-dd` day and an `HH:mm` clock time into an ISO-8601 `Z` instant (`2026-03-03` + `09:05` -> `2026-03-03T09:05:00Z`), accepts the equivalent `HH:mm:00`, and returns null for anything else rather than truncating a finer time. No local-time conversion and no date library; the day and the clock time are both taken as given.
- `web/src/components/BookingForm.vue`: name input, native room `<select>` that lists the server rooms and defaults to the first (re-defaults when the room list is replaced), `type="time"` start/end inputs, and the day being booked echoed as "Times are HH:mm on <day> (UTC)". Client validation covers only what the form can know and the API would predictably reject: blank/over-140 trimmed name, an unchosen room, a missing time and an end that is not after the start. The 140 limit and end>start rule are the only server rules duplicated; the UTC-day containment rule is deliberately left to the server and surfaces its message. Submit is disabled while in flight and `submit()` returns early when `submitting` is already true, so a double click, a repeated Enter and a second dispatched submit event are all no-ops.
- Failure routing: a 400 maps `ApiError.fieldErrors` onto the four fields (accepting both camelCase and framework `$.field` keys), renders each message inside that field container, keeps every typed value, and announces the messages through an always-mounted `aria-live="assertive"` region; a 400 whose body names no field the form renders falls back to a readable failure block instead of looking like a success. A 409 with a `booking` payload renders a distinct amber `role="alert"` conflict block whose text names the blocking room and interval (`formatUtcTime`), separate from the red generic-failure block used for 404/503/network errors. Nothing switches on the `code` extension.
- Success clears the form back to its initial state (blank name and times, first room selected) and emits `created`; `App.vue` wires `@created="refresh"`, so the schedule is re-read from the server instead of inserting the new booking optimistically. The form is mounted above the schedule (not inside the loading/ready switch) so a refresh never unmounts it and drops typed input.
- Accessibility: every control has a `for`/`id` pair, `required` attributes (form is `novalidate`, so our messages and the live region own the announcement instead of browser bubbles), `aria-invalid` plus `aria-describedby` pointing at the field error, and the shared focus-visible outline used elsewhere.
- Tests: `web/src/components/BookingForm.test.ts` (16 cases: composed body, room list/default, day echo, both client rejections with zero requests, 140/141 boundary, in-flight disable plus repeat no-ops, 400 placement/preservation/announcement, `$.` key path, 400 without field errors, 409 conflict distinctness, generic failure, network failure, success clearing/`created`), `web/src/time.test.ts` (`composeUtcInstant` composition, `HH:mm:00`, minute granularity refused, malformed parts) and one `web/src/App.test.ts` case that changes the day, creates through the form and asserts both the composed POST body and the new row in the refreshed schedule.
Evidence: mutation checks — removing the double-submit guard, the disabled binding, the end>start check, the 140 check, the conflict branch, the success `clear()`, the field-error mapping, `aria-live`, or the 400 value preservation each fails a specific test; removing `@created="refresh"` fails the App refresh case. Live smoke (throwaway Vitest file, deleted): the real `App.vue` mounted against `dotnet run` on 127.0.0.1:5099 with a throwaway SQLite file created a booking through the form (row `2026-11-27 12:00:00`-`13:00:00` in the database, rendered as `12:00–13:00 UTC` after the refresh with the form cleared), got the real 409 rendered as "That time is already taken. Room A is already booked from 10:00 to 11:00 UTC." with no generic failure block, and got the real 400 for a control-character name rendered next to the name field, announced through the live region, with the typed end time preserved. `GET /`, `/assets/index.js` and `/assets/index.css` served 200 from the running app.
Gates: `npm run typecheck`, 67 Vitest tests across 8 files, `npm run format:check`, `npm run build`; `dotnet build` 0 warnings, 152 backend tests, `dotnet format --verify-no-changes`.

Review round 1 (fresh subagent, live backend on 127.0.0.1:5111 with a throwaway SQLite file): 6/6 ACs PASS, 0 blocking findings, 10/10 of its own mutation checks caught (double-submit guard, disabled binding, end>start, 140 limit, 409 branch, success clear, aria-live, `@created="refresh"`, 400 value preservation, field-error routing, plus a `v-if` live region). It independently re-ran every gate: typecheck, 67 Vitest tests, `biome ci`, `vite build`, `dotnet build` 0 warnings, 152 backend tests, `dotnet format --verify-no-changes`; and `GET /`, `/assets/index.js`, `/assets/index.css` 200.
Nits applied after that review: the new `App.test.ts` case only returns the created row for the day actually requested, so it now proves the refresh re-read the *selected* day rather than any day — verified by pointing the stub at the previous day, which fails the case.
Note correction: the earlier evidence sentence says only the 140 limit and end>start are duplicated from the server rulebook. The accurate statement is that the client duplicates every field rule it can decide locally from the form — blank or over-140 name, a missing time, end>start — and leaves the control-character rule and the UTC-day containment rule to the server, whose message it surfaces next to `endAt`/`bookerName`. Messages are worded like the API's so a user never sees two phrasings of one rule.
Deliberately left: inline field errors are cleared by the next submit rather than on edit, and the success banner persists until the next submit (RIVA-22 polish); a 409 whose body carries no `booking` member falls back to the server's `detail`, which names the interval but not the room (unreachable today — the controller always sends `booking`); `dayPattern` checks the `yyyy-MM-dd` shape rather than calendar validity (only reachable through a native date input).
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Changed: added the booking form and wired it into the schedule. `web/src/components/BookingForm.vue` collects the booker name, a room from a native `<select>` (server rooms, first one selected, re-defaulted when the list is replaced) and `HH:mm` start/end inputs, and echoes the day being booked; `web/src/time.ts` gained `composeUtcInstant(day, hhmm)` which turns the selected UTC day plus the entered clock time into an ISO-8601 `Z` instant with no local-time conversion and refuses anything finer than a minute. Client validation covers blank/over-140 names, a missing room or time, and an end that is not after the start, all before a request leaves the page; the UTC-day containment rule stays on the server and its message is surfaced. Submit is disabled while in flight and the handler returns early on a second submit, so repeated clicks cannot book twice. A 400 maps the API's camelCase (or `$.`-prefixed) field errors onto the field that owns them, keeps every typed value, and announces them through an always-mounted `aria-live="assertive"` region; a 409 renders a separate amber conflict block naming the blocking room and interval from the `booking` payload; other failures get their own generic block. Success clears the form back to its initial state and emits `created`, which `App.vue` wires to the composable's `refresh()` so the new booking arrives from the server instead of an optimistic insert. Tests: 16 new `BookingForm` cases, `composeUtcInstant` cases in `time.test.ts`, and an `App.test.ts` case that changes the day, creates through the form, and asserts both the composed POST body and the row in the refreshed schedule.
Why: the form is where the two failure classes become visible — invalid input versus a slot someone already holds — so both have to be actionable, and a double submit must never become two attempts.
Verification: `npm run typecheck`, 67 Vitest tests across 8 files, `npm run format:check`, `npm run build`; `dotnet build` 0 warnings, 152 backend tests, `dotnet format --verify-no-changes`. Live smoke against `dotnet run` on a throwaway SQLite file: a form create landed in the database and rendered as `12:00–13:00 UTC` after the refresh with the form cleared, a real 409 rendered "That time is already taken. Room A is already booked from 10:00 to 11:00 UTC." with no generic failure block, and a real 400 for a control-character name rendered next to the name field, was announced through the live region, and kept the typed values; `/`, `/assets/index.js` and `/assets/index.css` served 200. Mutation checks confirm the tests fail when the double-submit guard, the disabled binding, the end>start check, the 140 limit, the 409 branch, the success clear, the aria-live region, the field-error routing, the 400 value preservation or the `@created="refresh"` wiring regresses. Independent review: 6/6 ACs PASS, 0 blocking findings.
Risks/follow-ups: RIVA-13 adds cancel controls and must reuse the composable's `refresh()`; RIVA-14 owns the one required cross-cutting frontend interaction test; RIVA-22 owns clearing field errors as the user edits, the success banner lifetime, the initial "No rooms available" frame, and responsive layout.
Out of scope and left alone: no cancel controls, no optimistic insert, no new API surface — the backend is unchanged.
<!-- SECTION:FINAL_SUMMARY:END -->

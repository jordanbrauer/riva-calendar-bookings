---
id: RIVA-10
title: Add a typed frontend API client with ProblemDetails handling
status: Done
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T05:47:00Z'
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
- [x] #1 The client MUST expose typed functions for listing rooms, listing a day of bookings, creating a booking, and cancelling a booking.
- [x] #2 Failures MUST reject with a typed error carrying the HTTP status, a human-readable message, and field-level errors parsed from an RFC 7807 body.
- [x] #3 The client MUST expose the server's snake_case error code so callers can distinguish a conflict from an already-cancelled booking without matching on message text.
- [x] #4 A non-JSON or empty error body MUST degrade to a generic readable message.
- [x] #5 The client MUST pass UTC instants through unchanged and MUST NOT format or localise times.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Extend `web/src/api.ts`: one shared `request<T>` that throws a typed `ApiError` parsed from an RFC 7807 body (status, human-readable message, `fieldErrors`, snake_case `code`, nested blocking booking), handles 204, and sends JSON bodies.
2. Expose typed functions and wire types against the real contract: `listRooms()`, `listBookings(date)`, `createBooking(input)`, `cancelBooking(id)`, keeping `getHealth()`.
3. Add `web/src/api.test.ts` (Vitest + stubbed fetch) proving every AC: URLs/methods/bodies, typed error with status/message/field errors, `validation_failed` vs `conflict`/`already_cancelled` codes, framework 400 without a code, non-JSON and empty bodies degrading to a readable message, and UTC instants passing through byte-for-byte unchanged.
4. Run `npm run typecheck`, `npm test`, `npm run format:check`, `npm run build`, plus `dotnet build/test` and `dotnet format --verify-no-changes`.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Note from RIVA-6 (base 85c84f3): POST /api/bookings answers 400 ValidationProblemDetails with camelCase keys (bookerName, roomId, startAt, endAt) plus a code extension validation_failed, and 404 ProblemDetails with code room_not_found. Do not assume code is always present: bodies rejected by framework model binding (e.g. "bookerName": 123, or an empty body) carry framework keys such as request / $.bookerName and no code extension. RIVA-7/RIVA-9 will add booking_conflict / already_cancelled codes to the same extension member.

Implemented in `web/src/api.ts`, extending the existing seam rather than adding a second one. Added wire types `Room`, `Booking`, `BookingConflict`, `CreateBookingInput`, `FieldErrors`; typed error `ApiError extends Error` carrying `status`, `code` (server snake_case extension, `undefined` when absent), `fieldErrors`, `conflict` (the nested blocking booking of a 409) and a message resolved as `detail` -> `title` -> `"<METHOD> <path> failed with <status>"`. One shared `send()` rejects with `ApiError` on any non-2xx; `request<T>()` parses JSON; `cancelBooking` uses `send()` and never reads the 204 body. Functions: `listRooms()`, `listBookings(date)`, `createBooking(input)`, `cancelBooking(id)`; `getHealth()` retained. No Date/Intl usage: instants stay strings end to end.
Evidence: `web/src/api.test.ts` adds 12 Vitest tests over a stubbed fetch (14 total with App.test.ts), one per AC plus the framework-400-no-code and 204 paths. Mutation-checked: deleting the `code` mapping fails 3 tests, routing create instants through `new Date(...).toISOString()` fails 1 test. Live smoke: ran the API on 5080 against a throwaway SQLite file and confirmed the real wire bodies match the fixtures (rooms, day list, 201, `validation_failed` 400, code-less model-binding 400, `booking_conflict` + nested `booking`, `already_cancelled`, `booking_not_found`, 204, empty non-JSON 404); a throwaway Vitest run drove the real client against that live API and parsed every body as expected (deleted afterwards, not committed).
Gates: `npm run typecheck`, `npm test` (14 passed), `npm run format:check`, `npm run build`, `dotnet build Riva.slnx` (0 warnings), `dotnet test Riva.slnx` (152 passed), `dotnet format --verify-no-changes`.
Reviews: fresh subagent round 1 -> 5/5 ACs PASS, 0 blocking findings; round 2 on the test-only delta -> 5/5 PASS, 0 blocking. Deferred (RIVA-12 scope): a validation 400 message is the framework title, so the form must render `fieldErrors` rather than `message`.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Changed: extended `web/src/api.ts` into the single typed seam to the API — wire types for rooms, bookings and conflicts; `ApiError` carrying HTTP status, readable message, RFC 7807 field errors, the server snake_case `code` and the blocking booking of a conflict; `listRooms`, `listBookings(date)`, `createBooking(input)`, `cancelBooking(id)`; 204 handled without body parsing; UTC instants passed through as strings. Added `web/src/api.test.ts` (12 Vitest tests over a stubbed fetch).
Why: every view needs one seam so a shifting contract costs one file, and the UI must distinguish bad input from a booking conflict without string-matching prose.
Verification: typecheck, 14 frontend tests, biome ci, vite build; dotnet build (0 warnings), 152 backend tests, dotnet format clean. Live smoke against a running API confirmed the real bodies match the fixtures; mutation checks confirmed the tests fail if `code` or instant pass-through regress. Independent review: 5/5 ACs PASS, 0 blocking findings, twice.
Risks/follow-ups: none blocking and no new ticket needed. The validation-400 message is the framework title, so RIVA-12 must render `fieldErrors` for per-field text (already on its AC list).
<!-- SECTION:FINAL_SUMMARY:END -->

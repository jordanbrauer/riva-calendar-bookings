---
id: RIVA-7
title: Reject overlapping bookings with 409
status: Done
assignee:
  - '@jordanbrauer'
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T03:30:00Z'
labels:
  - backend
milestone: m-1
dependencies:
  - RIVA-6
priority: high
ordinal: 7000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
This is the central product rule: an active booking must never overlap another in the same room, and the user must be told which booking blocks them. Adjacent intervals stay legal, so the comparison predicate must be half-open.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 A booking overlapping an active booking in the same room MUST return 409 and MUST NOT persist a row.
- [x] #2 The 409 response MUST be RFC 7807 ProblemDetails carrying the snake_case code booking_conflict plus the blocking booking's identity, room, startAt and endAt.
- [x] #3 A booking starting exactly when another ends MUST be accepted with 201.
- [x] #4 Two bookings at the same instant in different rooms MUST both be accepted.
- [x] #5 A booking whose only overlap is with a cancelled booking MUST be accepted.
- [x] #6 Overlap MUST be evaluated over half-open intervals so sharing a boundary is not a conflict.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Add src/Riva.Api/Contracts/BookingConflictDetails.cs: a record (Id, RoomId, RoomName, StartAt, EndAt) for the blocking booking, so the 409 carries its identity, room and interval as typed fields instead of prose, and instants keep DateTimeKind.Utc for the ISO-8601 Z suffix.
2. In BookingsController.Create, after the existing 400/404 paths and before building the entity, query the room's active bookings (CancelledAt == null) with the half-open overlap predicate existing.StartAt < requested.EndAt && requested.StartAt < existing.EndAt, ordered by StartAt then Id (a deterministic choice when direct inserts left more than one blocker), projected with the room name. A hit returns 409 ProblemDetails (application/problem+json) with the code extension booking_conflict and a booking extension holding BookingConflictDetails, and the row is never added. Equal start instants are covered by the same predicate, which is what the RIVA-6 handoff asks for; no unique-violation catch and no transaction (concurrency is RIVA-8).
3. Add tests/Riva.Api.Tests/Controllers/BookingConflictEndpointTests.cs on the per-class RivaApiFixture, each test owning its own day: AC1 partial/containing/contained/identical/equal-start overlaps 409 and zero rows in the window; AC2 the problem envelope (status, code booking_conflict, booking.id/roomId/roomName/startAt/endAt naming the stored blocker, not the rejected request) and the deterministic earliest blocker; AC3 a booking starting exactly when another ends is 201 in both directions; AC4 the same instant in two different rooms is 201 twice; AC5 a cancelled row (inserted directly with CancelledAt set, since RIVA-9 owns the endpoint) does not block and a booking spanning it is 201; AC6 tick-level half-open boundary - end one tick after the blocker's start is 409 while end exactly at it is 201 - plus adjacency to an existing booking from both sides.
4. Verify: dotnet build Riva.slnx (0 warnings), dotnet test Riva.slnx, dotnet format Riva.slnx --verify-no-changes --no-restore, cd web && npm run typecheck && npm test && npm run format:check && npm run build, plus a live smoke (curl overlapping/adjacent/cancelled-slot cases against a throwaway database with sqlite3 row inspection).
5. Independent review of the diff against the ACs, fix findings, finalize the ticket, then one commit.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Note from RIVA-6 (base 85c84f3): creation now validates before the database, but a second ACTIVE booking with an identical start instant in the same room still falls through to the RIVA-2 partial unique index and answers 500 (SQLite Error 19: UNIQUE constraint failed: Bookings.RoomId, Bookings.StartAt) instead of 409. Only the 409/overlap path is missing; the overlap predicate you add should cover the equal-start case too, or catch the unique violation and map it to the same booking_conflict body. RIVA-6 test evidence lives in tests/Riva.Api.Tests/Controllers/CreateBookingEndpointTests.cs (valid 201 shapes, ValidationProblemDetails with code validation_failed, 404 with code room_not_found).

Implementation progress (base commit b7262c2).

What changed:
- src/Riva.Api/Contracts/BookingConflictDetails.cs (new): record (Id, RoomId, RoomName, StartAt, EndAt) — the blocking booking as typed data, not prose. Instants stay DateTimeKind.Utc, so System.Text.Json writes them with the Z suffix.
- src/Riva.Api/Controllers/BookingsController.cs: POST /api/bookings now runs FindBlockingBookingAsync after the 400/404 paths and before the entity is built or added. The predicate is the half-open overlap test — booking.RoomId == requested.RoomId && booking.CancelledAt == null && booking.StartAt < requested.EndAt && requested.StartAt < booking.EndAt — ordered by StartAt then Id and projected with the room name. A hit returns 409 ProblemDetails (application/problem+json) with the code extension booking_conflict and a booking extension holding BookingConflictDetails; the row is never added. No transaction, no busy-retry, no unique-violation catch: concurrency serialisation is RIVA-8.
- tests/Riva.Api.Tests/Controllers/BookingConflictEndpointTests.cs (new), 15 cases on the per-class RivaApiFixture, each owning its own day.

Decisions:
1. The blocking booking is a nested booking member of the problem extensions (id, roomId, roomName, startAt, endAt) rather than five flat extensions: it reuses the field names every other booking payload carries, so RIVA-10/RIVA-12 can type it from one shape, and detail remains the human-readable sentence. No bookerName, because the settled contract names identity, room and interval.
2. The overlap predicate covers the equal-start case, which is what the RIVA-6 handoff asks for — no unique-violation catch is needed for the sequential path. Under concurrency the index can still lose a race; that is RIVA-8 and this ticket claims no concurrency safety.
3. When more than one row blocks (reachable only by writing rows around the endpoint, since the endpoint itself forbids overlapping actives), the earliest StartAt then lowest Id is reported, so one request always names the same booking.
4. Placement after the room lookup keeps RIVA-6 AC6 intact: an unknown room is still 404 with room_not_found, never a conflict.
5. New tests write state the endpoint refuses to create (cancelled rows) or a second already-overlapping active row directly through EF Core, as the ticket allows for cancelled rows.

Evidence so far (final tree):
- dotnet build Riva.slnx: 0 warnings / 0 errors. dotnet format Riva.slnx --verify-no-changes --no-restore: clean. dotnet test Riva.slnx: 121 passed (106 pre-existing + 15 new). Web: typecheck clean, 2 vitest passed, biome ci clean, npm run build green. No *.db file in the repository.
- Tests cover: six intersection shapes against an existing 10:00-11:00 booking 409 with exactly the one accepted row stored (including identical interval and an equal start instant, the RIVA-6 500); the 409 envelope (status 409, non-empty type/title, code booking_conflict, booking field set exactly [endAt, id, roomId, roomName, startAt]) naming the stored blocker id/room name and the blocker interval rather than the rejected 10:30-11:30; adjacency accepted in both directions (new starts when existing ends, new ends when existing starts); the same instant accepted in rooms 1 and 2; a cancelled row (inside or spanned) not blocking; the boundary judged to the tick (end one tick past the blocker start 409, exactly at it 201); and the earliest of two blockers reported.
- Live smoke (dotnet run, ConnectionStrings__Bookings="Data Source=/tmp/riva-riva7.db", deleted afterwards): room 1 10:00-11:00 201; 10:30-11:30 409 with code booking_conflict and booking {id 1, roomId 1, roomName Room A, startAt 10:00Z, endAt 11:00Z}; adjacent 11:00-12:00 201 and 09:00-10:00 201; the same instant in room 2 201; an equal start in room 1 409 (not the old 500); sqlite3 showed exactly four rows for six POSTs. After stamping CancelledAt on row 1 with sqlite3, a 10:15-10:45 request in room 1 returned 201. On another day a 09:30-10:00:00.0000001 request overlapping a 10:00-11:00 blocker returned 409 while 09:30-10:00 returned 201.
- Mutations (each restored afterwards): making both comparisons inclusive fails 3 tests (both adjacency rows and the tick-0 boundary); dropping the CancelledAt filter fails 2; dropping the RoomId filter fails 1 (the different-rooms case); removing the conflict branch entirely fails 9, and the equal-start row fails with InternalServerError — the exact RIVA-6 handoff reproduced.

Independent review (one round, fresh general-purpose subagent, base commit b7262c2, no self-review): 6/6 ACs PASS, verdict GO, 0 blocking findings. It re-ran every gate itself (build 0 warnings, 121 passed, dotnet format clean, web typecheck/2 vitest/biome ci), mutation-tested the predicate (inclusive comparisons fail 3, dropping the CancelledAt filter 2, dropping the RoomId filter 1, removing the conflict branch 9 with the equal-start row failing as InternalServerError, reversing the blocker ordering 1), and drove a live app on a throwaway database: 201/409/404/400 matrix as expected, the 409 naming the blocker, a cancelled row releasing its slot, a tick-level boundary, and a repeatable earliest-blocker choice; sqlite3 row counts matched the accepted requests exactly, and it confirmed the working tree was restored unchanged.

Carried-forward non-blocking observations (deliberately not changed after the review, so the committed diff is exactly the reviewed diff):
- The 409 detail sentence formats instants with whole-second precision, so a blocker whose end carries fractional ticks is quoted truncated in prose while booking.startAt/endAt stay exact. The structured fields are the contract; RIVA-12 renders HH:mm anyway. Fix belongs with whoever needs a quotable sentence.
- The booking member omits bookerName on purpose (the settled contract names identity, room and interval); if the UI ever wants to name the blocker, that is RIVA-10/RIVA-12 work.
- "reachable only by writing rows around this endpoint" stays true after RIVA-8, which serialises the check-and-insert rather than permitting overlapping actives, so no rewording was needed.
- The conflict lookup has no day window; correct because bookings are bounded to one UTC day, and the existing partial unique index (RoomId, StartAt) WHERE CancelledAt IS NULL serves the RoomId prefix.
- Validation winning over the conflict check is structural (the check only receives a ValidatedBooking), not pinned by its own test; the reviewer verified it live (end == start on a busy slot is 400 validation_failed, not 409).
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
POST /api/bookings now refuses time a room already holds, so the overlap rule is enforced by the API as a 409 instead of by the database as a 500.

Changed:
- `src/Riva.Api/Contracts/BookingConflictDetails.cs` (new) — record (Id, RoomId, RoomName, StartAt, EndAt): the blocking booking as typed data, so the client shows which slot is taken without re-reading the day. Instants stay DateTimeKind.Utc, so they serialise with the Z suffix.
- `src/Riva.Api/Controllers/BookingsController.cs` — creation now runs `FindBlockingBookingAsync` after the existing 400/404 paths and before the entity is built or added: active rows only (`CancelledAt == null`) in the same room whose `StartAt < requested.EndAt && requested.StartAt < EndAt` (half-open), ordered by StartAt then Id, projected with the room name. A hit returns 409 `ProblemDetails` (`application/problem+json`) carrying `code: booking_conflict` and a nested `booking` member with the blocker identity, room, `startAt`, `endAt`; the row is never added. No transaction, no busy retry, no unique-violation catch — concurrency serialisation stays RIVA-8, and nothing here claims concurrency safety.
- `tests/Riva.Api.Tests/Controllers/BookingConflictEndpointTests.cs` (new) — 15 cases on the per-class fixture, each owning its own day: six intersection shapes (tail, head, contained, containing, identical, equal start) all 409 with exactly the accepted row stored; the 409 envelope (status, non-empty type/title, code, exact `booking` field set) naming the stored blocker and its interval rather than the rejected request; adjacency accepted in both directions; the same instant accepted in two rooms; a cancelled row (inside or spanned) not blocking; the boundary judged to the tick (one tick past the blocker start is 409, exactly at it is 201); and the earliest of two blockers reported.

Why: the assessment makes "active bookings must never overlap" the central rule and requires the user be told which booking blocks them, while adjacent intervals stay legal. The half-open predicate also covers an equal start instant, which previously fell through to the RIVA-2 partial unique index and answered 500 — the handoff RIVA-6 recorded.

Verification (final tree): `dotnet build Riva.slnx` 0 warnings / 0 errors; `dotnet test Riva.slnx` 121 passed (106 pre-existing + 15 new); `dotnet format Riva.slnx --verify-no-changes --no-restore` clean; web typecheck clean, 2 vitest passed, `biome ci` clean, `npm run build` green; no `*.db` in the repository. Live smoke on a throwaway database: overlapping/identical/equal-start requests 409 with the blocker body, adjacent-before and adjacent-after 201, same instant in room 2 201, a slot overlapping only a cancelled row 201 after stamping `CancelledAt`, a tick-level overlap 409 while the exact boundary was 201, and sqlite3 showed one row per 201 and nothing for any rejection. Mutations (each restored): inclusive comparisons fail 3 tests, dropping the cancelled filter 2, dropping the room filter 1, removing the conflict branch 9 — with the equal-start row failing as a 500, reproducing the pre-ticket bug — and reversing the blocker ordering 1.

Review: one fresh-subagent round (base commit b7262c2), 6/6 ACs PASS, 0 blocking findings, GO; it re-ran the gates, mutation-tested the predicate, and independently drove the live matrix including the cancelled-slot and tick-boundary cases.

Risks/follow-ups (non-blocking, in the notes): the 409 detail sentence quotes instants at whole-second precision (the structured fields are exact); `booking` deliberately omits `bookerName`; concurrency is RIVA-8 and this ticket makes no claim about it.
<!-- SECTION:FINAL_SUMMARY:END -->

---
id: RIVA-9
title: Allow cancelling a booking and release its slot
status: Done
assignee:
  - '@general-purpose'
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T04:17:00Z'
labels:
  - backend
milestone: m-1
dependencies:
  - RIVA-7
ordinal: 9000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Cancellation is how a slot becomes bookable again, so it must be reflected in the overlap predicate while preserving what was booked. The failure path matters because a silent no-op would leave users believing a slot is still held.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 DELETE /api/bookings/{id} on an active booking MUST return 204 and MUST mark it cancelled without deleting the row.
- [x] #2 A cancelled booking MUST NOT appear in the day listing and MUST NOT block new bookings.
- [x] #3 Cancelling an unknown identity MUST return 404 and MUST NOT change any row.
- [x] #4 Cancelling an already-cancelled booking MUST return 409 with the snake_case code already_cancelled and MUST NOT change any row.
- [x] #5 A cancelled booking's slot MUST be bookable again and MUST persist a new active row.
- [x] #6 Cancellation MUST NOT alter the original start, end, room, or booker name.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Settle the schema interaction and record it: cancellation is terminal (soft-cancel stamps CancelledAt, no endpoint ever clears it), so the RIVA-2 partial unique index (RoomId, StartAt) WHERE CancelledAt IS NULL simply loses the row when it is cancelled. A new active row may then reuse the same start instant, which is legal because the cancelled row is outside the index. The UNIQUE 2067 hazard RIVA-2 recorded applies only to re-activating a cancelled row (SET CancelledAt = NULL), which nothing in this API does; a test re-books a cancelled slot with an identical start instant to pin that down.
2. Add DELETE /api/bookings/{id:int} to BookingsController: stamp CancelledAt with one conditional UPDATE (Where(Id == id && CancelledAt == null).ExecuteUpdateAsync). One affected row -> 204 No Content; zero -> re-read the identity and answer 404 ProblemDetails with code booking_not_found, or 409 ProblemDetails with code already_cancelled. The conditional UPDATE makes the write atomic, so an already-cancelled (or racing) request cannot overwrite the stored timestamp, and it touches no other column, so start, end, room and booker name survive by construction. Reuse the SQLITE_BUSY mapping (503 database_busy) so a cancel never escapes as a 500.
3. tests/Riva.Api.Tests/Controllers/CancelBookingEndpointTests.cs on the per-class fixture, each test owning its own day: AC1 204 with an empty body and the row still present with CancelledAt set; AC2 the booking disappears from GET /api/bookings?date=... and stops blocking a new overlapping POST; AC3 an unknown id is 404 (code booking_not_found) with the total row count unchanged, plus a non-numeric id still being 404; AC4 a second DELETE is 409 already_cancelled and leaves every column (including CancelledAt) byte-identical with the row count unchanged; AC5 the cancelled slot accepts a new booking (identical interval, contained interval, and the same start instant as the cancelled row) and persists a new active row beside the cancelled one; AC6 cancellation preserves startAt, endAt, roomId and bookerName. Plus a barrier-released pair of DELETEs (one 204, one 409, one stamp) and a held-write-lock case answering 503 database_busy with the row still active.
4. Update the controller class documentation for the new verb, then run dotnet build Riva.slnx (0 warnings), dotnet test Riva.slnx, dotnet format Riva.slnx --verify-no-changes --no-restore, and cd web && npm run typecheck && npm test && npm run format:check && npm run build.
5. Live smoke on a throwaway database: create, cancel, list, re-book, double-cancel, unknown id, with sqlite3 row inspection.
6. Independent subagent review of the diff, fix findings, finalize the ticket, one commit.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implementation progress (base commit 4436dba).

What changed:
- src/Riva.Api/Controllers/BookingsController.cs: new [HttpDelete("{id:int}")] Cancel. The whole state change is one conditional UPDATE — context.Bookings.Where(b => b.Id == id && b.CancelledAt == null).ExecuteUpdateAsync(setters => setters.SetProperty(b => b.CancelledAt, DateTime.UtcNow)). One affected row returns 204 No Content with an empty body; zero rows re-reads the identity and answers 404 ProblemDetails with code booking_not_found or 409 ProblemDetails with code already_cancelled. The same SQLITE_BUSY/SQLITE_LOCKED guard creation uses (503 database_busy + Retry-After: 1) wraps the write, so a cancel can never escape as a 500. Two new private responders (AlreadyCancelled, BookingNotFound) build the RFC 7807 bodies; the class summary now covers the verb and the Location comment in Create no longer says cancellation is future work.
- tests/Riva.Api.Tests/Controllers/CancelBookingEndpointTests.cs (new, 12 cases counting the theory rows) on the per-class RivaApiFixture, each test owning its own day.

Decisions:
1. Schema interaction (the RIVA-2 carry-forward). Cancellation is terminal: this endpoint only ever sets CancelledAt and no endpoint clears it. So the partial unique index IX_Bookings_RoomId_StartAt_Active (RoomId, StartAt) WHERE "CancelledAt" IS NULL simply drops the row when it is cancelled, and a new active booking may legally reuse that exact start instant. The SQLite UNIQUE 2067 hazard RIVA-2 recorded belongs to re-activating a cancelled row (SET CancelledAt = NULL), a path this API does not have; keeping the index unchanged is therefore correct and no migration is needed. A test re-books a cancelled slot at the same start instant and the live smoke shows rows 1 (cancelled, 10:00) and 3 (active, 10:00) coexisting. Rejected alternatives: relaxing the index (would allow two active same-start rows), or hard-deleting the row (loses what was booked, violates AC1/AC6).
2. One conditional UPDATE instead of load-check-save. It makes the check and the write the same atomic statement: an already-cancelled row matches nothing, so its stored timestamp can never be overwritten, and two cancellations of one booking sent together resolve to one 204 and one 409 without a transaction. It also names no other column, so start, end, room and booker name are preserved by construction rather than by copying values back.
3. Codes for the failure paths. The settled conventions fixed only already_cancelled; the 404 uses booking_not_found, mirroring the existing room_not_found, and the 409 for an already-cancelled booking carries no booking member (the settled contract only names the code). A non-numeric identity is not a valid route ({id:int}), so routing answers 404 with an empty body; it is still a 404 that changes nothing, and a test pins it.
4. The controller-level docs and comments state that cancellation is the release mechanism (the listing and the overlap predicate both ignore cancelled rows); no predicate changed, because RIVA-5/RIVA-7 already wrote the CancelledAt == null filters this ticket depends on.

Evidence so far (final tree):
- dotnet build Riva.slnx: 0 warnings / 0 errors. dotnet test Riva.slnx: 147 passed (135 pre-existing + 12 new). dotnet format Riva.slnx --verify-no-changes --no-restore: clean. Web: typecheck clean, 2 vitest passed, biome ci clean, npm run build green (wwwroot/assets/index.js 65.54 kB). No *.db file in the repository.
- Live smoke on a throwaway database (dotnet run, ConnectionStrings__Bookings="Data Source=/tmp/riva-riva9.db", deleted afterwards): POST room 1 2026-12-05 10:00-11:00 201 (id 1); day listing [1]; DELETE /api/bookings/1 204 with 0 response bytes; day listing []; DELETE again 409 code already_cancelled; re-book 10:30-11:30 201 (id 2); re-book the cancelled row's exact start instant 10:00-10:15 201 (id 3, the partial-index case); DELETE 999999 404 code booking_not_found; DELETE not-a-number 404; sqlite3 showed three rows with row 1 keeping room 1, "Ada Lovelace", 10:00-11:00 and gaining CancelledAt 2026-11-27 04:13:52.828979 in the converter's fixed-width TEXT, rows 2 and 3 active, and the index DDL still UNIQUE ... WHERE "CancelledAt" IS NULL.
- Mutations (each restored, controller byte-identical afterwards): dropping the CancelledAt guard on the UPDATE fails 2 tests (AC4 + the racing pair); stamping EndAt instead of CancelledAt fails 9; answering 204 for an already-cancelled booking fails 2; removing the busy guard fails the 503 test with a 500; removing the listing's CancelledAt filter fails 3 (AC2 listing here and the two pre-existing listing tests).

Independent review (one round, fresh general-purpose subagent, base commit 4436dba, no self-review): 6/6 ACs PASS, verdict GO, 0 blocking findings. It re-ran every gate itself (build 0 warnings, 147/147 passed, dotnet format clean, web typecheck/2 vitest/biome ci/build), repeated the suite 4x and the new class 5x without a flake, produced its own live evidence for every AC on a throwaway database (204 with 0 bytes and the row kept; emptied day listing and the previously refused interval accepted; 404 for 999999 and for a non-numeric id with a whole-table sha1 unchanged across both refusals; second DELETE 409 already_cancelled with the same table sha; re-booking the cancelled start instant 201 with the index DDL unchanged; before/after dumps identical in room, booker, interval and CreatedAt), and mutation-tested the implementation (hard delete 9 failures, dropping the UPDATE's CancelledAt guard 2, 204 for already-cancelled 2, stamping a different column 9, dropping the listing filter 3, dropping the overlap-predicate filter 6, removing the busy guard 1), restoring the controller byte-for-byte. It confirmed scope (3 paths: controller docs plus the new action, the new test file, this ticket) and that the create path's only edit is a comment.

Carried-forward non-blocking observations (deliberately not changed after the review, so the committed diff is exactly the reviewed diff):
- The AnyAsync that distinguishes 404 from 409 sits outside the busy guard, so a busy read would be a 500. Unreachable for WAL readers and consistent with the existing GET paths; uniformity only.
- A non-numeric identity is answered by routing with an empty-body 404 (no problem+json, no code), a deliberate consequence of {id:int}; documented above and pinned by a status-only test.
- The racing test's Barrier has no timeout, so a fault before SignalAndWait would hang rather than fail. Test-harness robustness only.
- The 503 test spins a second WebApplicationFactory (~1 s) to shorten the timeouts; correct and isolated, just the most expensive case in the class.
- No case cancels a booking whose interval is already in the past; the spec is silent and cancellation is intentionally time-agnostic.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
DELETE /api/bookings/{id} cancels a booking without deleting it, so the slot becomes bookable again while the record of what was booked survives.

Changed:
- `src/Riva.Api/Controllers/BookingsController.cs` — new `[HttpDelete("{id:int}")] Cancel`. The whole state change is one conditional UPDATE, `Where(b => b.Id == id && b.CancelledAt == null).ExecuteUpdateAsync(SetProperty(b => b.CancelledAt, DateTime.UtcNow))`: one affected row returns 204 with an empty body; zero rows re-reads the identity and answers 404 `ProblemDetails` (`booking_not_found`) or 409 `ProblemDetails` (`already_cancelled`). The atomic statement means an already-cancelled row is never rewritten, so its stored timestamp cannot be overwritten and two cancellations sent together yield one 204 and one 409. No other column is named, so start, end, room and booker name survive by construction. The same SQLITE_BUSY/SQLITE_LOCKED guard creation uses (503 `database_busy` + `Retry-After: 1`) wraps the write. The class summary documents the verb and the soft-cancel semantics; two private responders build the RFC 7807 bodies.
- `tests/Riva.Api.Tests/Controllers/CancelBookingEndpointTests.cs` (new, 12 cases) — AC1 204 + empty body + the row kept with a UTC `CancelledAt` near the request time; AC2 the booking leaves the day listing while the row remains, and the interval refused before the cancellation is accepted after it with exactly one active row; AC3 unknown id 404 `booking_not_found` with the whole table identical before/after, plus a non-numeric id still 404; AC4 the second DELETE is 409 `already_cancelled` and every column, including `CancelledAt`, is unchanged; AC5 re-booking the cancelled interval, a contained interval and the same start instant each persist a new active row beside the cancelled one; AC6 start, end, room, booker name and `CreatedAt` unchanged to the tick; plus a barrier-released pair of DELETEs (one 204, one 409, one stamp) and a held-write-lock case answering 503 `database_busy` with the row still active.

Decision on the schema (the RIVA-2 carry-forward): cancellation is terminal — nothing in this API clears `CancelledAt` — so the partial unique index `(RoomId, StartAt) WHERE "CancelledAt" IS NULL` simply drops the row when it is cancelled and a new active booking may reuse that exact start instant. The SQLite UNIQUE 2067 hazard belongs to re-activating a cancelled duplicate, a path that does not exist here, so the index and the migration stay untouched; the same-start-instant re-booking case is pinned by a test and by the live smoke.

Why: the assessment requires a cancellation action that makes time available again while preserving the booking, and requires failures to be explicit. A soft cancel plus the existing `CancelledAt == null` filters in the listing and the overlap predicate releases the slot without touching either predicate, and the 404/409 refusals keep a client from believing it freed time it did not.

Verification (final tree): `dotnet build Riva.slnx` 0 warnings / 0 errors; `dotnet test Riva.slnx` 147 passed (135 pre-existing + 12 new); `dotnet format Riva.slnx --verify-no-changes --no-restore` clean; web typecheck clean, 2 vitest passed, `biome ci` clean, `npm run build` green; no `*.db` in the repository. Live smoke on a throwaway database: 201, day listing, 204 with 0 bytes, empty listing, 409 already_cancelled, 201 for the previously overlapping interval, 201 for the cancelled row's exact start instant, 404 booking_not_found, 404 for a non-numeric id, and sqlite3 showing the cancelled row with all original columns plus a fixed-width TEXT CancelledAt. Mutations (each restored): hard delete 9 failures, dropping the UPDATE guard 2, stamping another column 9, 204 for already-cancelled 2, removing the busy guard 1, removing the listing filter 3.

Review: one fresh-subagent round (base commit 4436dba), 6/6 ACs PASS, 0 blocking findings, GO; it re-ran the gates, drove its own live evidence for every AC with a whole-table sha comparison for the refusals, and mutation-tested every guard.

Risks/follow-ups (non-blocking, in the notes): the 404/409 lookup runs outside the busy guard (unreachable for WAL readers); `{id:int}` makes a non-numeric identity an empty-body routing 404 rather than a coded problem; the racing test's Barrier has no timeout; the 503 test costs ~1 s; cancelling a past booking is allowed because the spec is silent and cancellation is time-agnostic.
<!-- SECTION:FINAL_SUMMARY:END -->

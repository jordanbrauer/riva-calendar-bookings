---
id: RIVA-5
title: Expose read endpoints for rooms and a day of bookings
status: Done
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T03:09:00Z'
labels:
  - backend
milestone: m-1
dependencies:
  - RIVA-4
ordinal: 5000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The UI must show three rooms and their bookings for a selected day, and the definition of that day window is a backend concern the client cannot invent. Returning all rooms' bookings for one UTC day lets the schedule render from a single request.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 GET /api/rooms MUST return 200 listing every room's identity and name.
- [x] #2 GET /api/bookings with a date query parameter MUST return 200 with one flat array of every active booking whose start falls inside that UTC day, each carrying its room identity and room name.
- [x] #3 Booking payloads MUST expose startAt and endAt as ISO-8601 UTC instants with a Z suffix.
- [x] #4 A missing or unparseable date MUST return 400 with a field-level error and MUST NOT return an unfiltered booking list.
- [x] #5 Cancelled bookings MUST NOT appear in the day listing.
- [x] #6 Results MUST be ordered deterministically by room and then start time.
- [x] #7 Responses MUST be application/json and MUST NOT serialise EF navigation cycles.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Add response contracts in src/Riva.Api/Contracts: RoomResponse (id, name) and BookingResponse (id, roomId, roomName, bookerName, startAt, endAt). Project in the query so no EF entity — and therefore no Room navigation — is ever serialised, and instants keep DateTimeKind.Utc so System.Text.Json writes the ISO-8601 Z suffix.
2. Add RoomsController: GET /api/rooms returns 200 application/json with every room ordered by identity (AC1, AC7).
3. Add BookingsController: GET /api/bookings?date=YYYY-MM-DD parses the parameter strictly as a DateOnly with an invariant yyyy-MM-dd format; missing or unparseable adds a ModelState error keyed "date" and returns ValidationProblemDetails 400 before any query (AC4). A valid date selects active (CancelledAt == null) bookings whose StartAt is in [dayStart, dayStart + 1 day) UTC, ordered by RoomId, StartAt, Id, projected to BookingResponse with the room name (AC2, AC3, AC5, AC6).
4. Add tests/Riva.Api.Tests/Controllers/RoomsEndpointTests.cs and BookingsEndpointTests.cs on RivaApiFixture (no new harness): seeded rooms with id+name; day boundaries 00:00:00.9999999/23:59:59.9999999/next midnight/previous day; booking starting before the day is excluded; cancelled excluded; deterministic room-then-start order across two rooms; missing date, garbage date, 2026-02-30, 03/02/2026 all 400 with errors.date and no bookings in the body; startAt/endAt regex with Z; content type application/json; JSON property set exactly equals the DTO (no nested room).
5. Verify: dotnet build Riva.slnx, dotnet test Riva.slnx, dotnet format --verify-no-changes --no-restore, web typecheck/test/format:check/build, plus a live dotnet run smoke of /api/rooms and /api/bookings?date=... .
6. Independent review of the diff against the ACs, fix findings, finalize the ticket, then one commit.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implementation progress (base commit a5b384a).

What exists now:
- src/Riva.Api/Contracts/RoomResponse.cs (Id, Name) and BookingResponse.cs (Id, RoomId, RoomName, BookerName, StartAt, EndAt): records, so a response is projected field by field and no EF entity — and therefore no Room navigation — can be serialised. StartAt/EndAt stay DateTime with Kind Utc, which System.Text.Json writes as ISO-8601 with Z.
- src/Riva.Api/Controllers/RoomsController.cs: GET /api/rooms, AsNoTracking, ordered by Id, projected to RoomResponse.
- src/Riva.Api/Controllers/BookingsController.cs: GET /api/bookings?date=YYYY-MM-DD. The parameter is parsed with DateOnly.TryParseExact + InvariantCulture + DateTimeStyles.None, so only yyyy-MM-dd is accepted and the request culture cannot reinterpret 03/02/2026. Missing/blank/unparseable adds a ModelState error keyed "date" and returns ValidationProblem(ModelState) (ValidationProblemDetails, 400) before any query runs. A valid date selects CancelledAt == null and StartAt in [dayStart, dayStart + 1 day) (start-based membership), orders by RoomId then StartAt then Id, and projects BookingResponse with the room name.

Key decisions:
1. Ordering is RoomId, StartAt, Id: "by room" is the room identity the listing and /api/rooms share, and the Id tie-break makes the order total even though the partial unique index already forbids duplicate active starts per room.
2. A booking belongs to the day its StartAt falls in, so a booking that starts before midnight and ends after it is listed once, on the day it starts (AC2 says "whose start falls inside that UTC day").
3. BookingResponse carries id and bookerName in addition to the AC-named roomId/roomName/startAt/endAt: the schedule has to show the booker (RIVA-11 AC1) and cancellation has to name the booking (RIVA-9/RIVA-13), and this is the shape RIVA-6 will return too. No nested room object, no createdAt/cancelledAt.
4. Errors stay RFC 7807: the 400 is ValidationProblemDetails with the key "date" (camelCase, matching the query parameter), so no snake_case code extension is needed here (that arrives with RIVA-6/RIVA-7 conflicts).
5. No README/frontend/OpenAPI change: documentation is RIVA-16, the typed client is RIVA-10, rendering is RIVA-11, the OpenAPI document is RIVA-20.

Evidence so far (final tree):
- dotnet build Riva.slnx --no-incremental: 0 warnings / 0 errors. dotnet format Riva.slnx --verify-no-changes --no-restore: clean. dotnet test Riva.slnx: 64 passed (47 pre-existing + 17 new), green on three consecutive runs. Web: typecheck clean, 2 vitest passed, biome ci clean, npm run build green. No *.db file in the repository after the suite.
- Tests: tests/Riva.Api.Tests/Controllers/RoomsEndpointTests.cs (2 facts: the three seeded rooms with ids 1-3 in Id order, application/json, and the payload field set exactly [id, name]) and BookingsEndpointTests.cs (15 cases: day membership at 00:00:00 and dayEnd-1 tick, start at dayEnd excluded, previous-day start excluded, a booking starting in the day and running into the next one included, cancelled excluded, roomId/roomName/bookerName carried, whole-second and sub-second instants matched against ^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,7})?Z$, missing date 400 + errors.date + the seeded booker name absent from the body, seven unparseable dates 400 (empty, not-a-date, 2026-13-01, 2026-02-30, 03/02/2026, 2026-3-2, 2026-03-02T00:00:00Z), room-then-start ordering across rooms 1-3, empty day returns [], and the JSON field set exactly [bookerName, endAt, id, roomId, roomName, startAt] with no "room" property). Each test asks for its own spaced-apart day because the class shares one migrated database and the exclusion tests write rows on the neighbouring days.
- Live smoke (dotnet run with ConnectionStrings__Bookings=/tmp/riva-riva5.db, deleted afterwards): /api/rooms 200 application/json [{"id":1,"name":"Room A"},{"id":2,"name":"Room B"},{"id":3,"name":"Room C"}]; /api/bookings?date=2030-03-02 200 with Grace Hopper 08:30, Ada Lovelace 10:00 and Alan Turing 10:00 in room-then-start order, each instant Z-suffixed, the cancelled row and both neighbouring-day rows absent; ?date=2030-03-01 returned only the booking that starts on that day even though it ends on the 2nd; no date and ?date=nope each returned 400 application/problem+json with errors.date and no booking data.
- Mutations (each restored afterwards): dropping the CancelledAt filter fails 2 tests, dropping the RoomId OrderBy fails 2, making the day window inclusive of dayEnd fails 1, disabling the date parse fails 8, adding a field to BookingResponse fails 1 (the JSON field-set assertion). No test passes for the wrong reason.

Corrections and the round-1 fix (this block supersedes three stale lines above):
- The round-1 reviewer found a real bug: date=9999-12-31 is parseable, so `dayStart.AddDays(1)` threw ArgumentOutOfRangeException and the endpoint returned 500. Fixed in BookingsController: the exclusive day end is clamped to DateTime.MaxValue when the requested day is DateOnly.MaxValue (a day with no next midnight needs no upper bound, since no stored start can be later), and a theory now covers 0001-01-01 and 9999-12-31. Reverting only the clamp fails `Extreme_dates_are_listed_rather_than_failing(date: "9999-12-31")` with 500 while 0001-01-01 still passes, so the case pins the fix. Live after the fix: ?date=9999-12-31 and ?date=0001-01-01 both 200 application/json.
- The suite is 66 tests, not the 64 stated earlier (47 pre-existing + 19 new: 2 rooms endpoint tests and 17 booking endpoint cases, the 17 including the two extreme-date theory rows).
- Mutation counts corrected: dropping the CancelledAt filter fails 2 tests; dropping the RoomId OrderBy fails 1 (Day_listing_is_ordered_by_room_then_start — the membership test sorts ids, so it cannot catch ordering); making the day window inclusive of dayEnd fails 1; disabling the date parse fails 8; adding a field to BookingResponse fails 1; removing the MaxValue clamp fails 1.

Independent review (two rounds, a fresh general-purpose subagent each round because the round-1 agent id was not returned, so it could not be resumed; base commit a5b384a, no self-review):
- Round 1: 7/7 ACs PASS, 0 blocking findings, GO. It re-ran every gate independently (64 passed then), drove a live app on a throwaway database with sqlite3-inserted rows, and mutation-tested the cancelled filter, ordering, day boundary, strict parse and DTO field set. Its one non-blocking bug (the 9999-12-31 500) was fixed and a test added.
- Round 2 (on the fixed tree): 7/7 ACs PASS, 0 blocking findings, GO. It independently confirmed the clamp fix live (both extreme dates 200, the last day listing the booking stored on it, no exception in the app log) and proved the new theory row fails without the clamp. It also checked for scope creep (no HttpPost/Put/Patch/Delete anywhere), test isolation (per-class fixture plus day spacing), and that raw sqlite3-written rows behave identically at the day boundaries.

Carried-forward non-blocking observations (deliberately not changed after the two-round cap, so the committed diff is exactly the twice-reviewed diff):
- The MaxValue clamp is pinned as present but not as correct: the extreme-date theory asserts 200 with an empty array, and no test stores a booking on 9999-12-31, so a change that silently emptied the last day would stay green (the code is correct — verified live). Fix belongs with the coverage audit (RIVA-15): seed a booking on the last representable day and assert it is returned.
- AC6 is proven against ordering by room identity; ordering by room name also passes today because the three seeded names sort in id order, so a future rename could make "by room" ambiguous in the tests.
- Duplicate `date` query values take the first silently (untested, defensible); the validation message echoes the raw parameter value; `AsNoTracking()` is redundant on a pure projection.
- Extreme_dates shares the class database and hard-codes an empty expectation, which stays honest only while no test writes to 0001-01-01 or 9999-12-31.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Added the two read endpoints the schedule renders from, and nothing beyond them.

Changed:
- `src/Riva.Api/Contracts/RoomResponse.cs` (Id, Name) and `BookingResponse.cs` (Id, RoomId, RoomName, BookerName, StartAt, EndAt) — records the queries project into, so no EF entity (and therefore no Room navigation or cycle) can reach the serialiser, and the instants keep `DateTimeKind.Utc` so System.Text.Json writes the ISO-8601 `Z` suffix.
- `src/Riva.Api/Controllers/RoomsController.cs` — `GET /api/rooms`: 200 `application/json`, every room projected and ordered by identity.
- `src/Riva.Api/Controllers/BookingsController.cs` — `GET /api/bookings?date=YYYY-MM-DD`: strictly `DateOnly.TryParseExact` in the invariant culture, so only `yyyy-MM-dd` is accepted and the host culture cannot reinterpret `03/02/2026`; missing, blank or unparseable input adds a ModelState error keyed `date` and returns `ValidationProblemDetails` 400 before any query runs; a valid date returns one flat array of `CancelledAt == null` bookings whose `StartAt` lies in `[dayStart, dayStart + 1 day)` UTC (day-of-start membership), ordered by `RoomId`, `StartAt`, `Id`, each carrying its room identity and name. The last representable day clamps its exclusive end to `DateTime.MaxValue` because it has no next midnight.
- `tests/Riva.Api.Tests/Controllers/RoomsEndpointTests.cs` (2 facts) and `BookingsEndpointTests.cs` (17 cases) on the existing `RivaApiFixture`: seeded rooms with ids/names and the exact payload field set; day membership at `00:00:00`, the last tick of the day, the next midnight and a previous-day start; a booking that starts in the day and runs into the next one; cancelled rows excluded; `roomId`/`roomName`/`bookerName` carried; whole-second and sub-second instants matched against an ISO-8601-with-Z pattern; missing/blank and seven unparseable dates returning 400 with `errors.date` and no booking data in the body; both extreme dates; room-then-start ordering; an empty day returning `[]`; and the exact JSON field set with no `room` property. Each test owns a day spaced apart because the class shares one migrated database and the exclusion tests write rows on the neighbouring days.

Why: the client cannot invent the day window, and returning one flat array for a UTC day lets the schedule render from a single request while keeping cancelled bookings invisible. Projecting into records rather than serialising entities is what keeps the contract flat and free of EF navigation cycles.

Verification (final tree): `dotnet build Riva.slnx --no-incremental` 0 warnings / 0 errors; `dotnet test Riva.slnx` 66 passed (47 pre-existing + 19 new, green on repeated runs); `dotnet format Riva.slnx --verify-no-changes --no-restore` clean; `web` typecheck clean, 2 vitest passed, `biome ci` clean, `npm run build` green; no `*.db` file anywhere in the repository. Live smoke on a throwaway database: `/api/rooms` 200 with rooms 1-3; `/api/bookings?date=2030-03-02` 200 in room-then-start order with Z-suffixed instants and the cancelled and neighbouring-day rows absent; `?date=2030-03-01` returned only the booking that starts that day though it ends on the 2nd; `?date=9999-12-31` and `?date=0001-01-01` 200; missing and `nope` dates 400 `application/problem+json` with `errors.date` and no booking data. Mutations: dropping the cancelled filter fails 2 tests, dropping the room ordering 1, making the day end inclusive 1, disabling the date parse 8, adding a DTO field 1, removing the MaxValue clamp 1.

Review: two fresh-subagent rounds (base commit a5b384a). Round 1: 7/7 ACs PASS, 0 blocking findings, GO; its one non-blocking bug (`date=9999-12-31` returned 500) was fixed with a test that fails without the clamp. Round 2 on the fixed tree: 7/7 ACs PASS, 0 blocking findings, GO, with an independent live re-check of every AC and mutation tests for each behaviour.

Risks/follow-ups (non-blocking, recorded in the notes): the MaxValue clamp is pinned as present but not as correct (no test stores a booking on the last day — belongs to RIVA-15); ordering by room name would also satisfy AC6 today because the seeded names sort in id order; duplicate `date` values take the first silently; the validation message echoes the raw parameter.
<!-- SECTION:FINAL_SUMMARY:END -->

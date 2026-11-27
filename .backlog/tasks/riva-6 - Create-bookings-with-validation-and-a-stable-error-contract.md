---
id: RIVA-6
title: Create bookings with validation and a stable error contract
status: Done
assignee:
  - '@jordanbrauer'
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T03:25:00Z'
labels:
  - backend
milestone: m-1
dependencies:
  - RIVA-5
ordinal: 6000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Clear validation errors is an explicit requirement, and the SPA, the tests, and the reviewer all need one machine-readable contract for failures. Without a fixed contract the frontend ends up string-matching prose.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 A valid request MUST return 201 with the created booking including its identity and a Location header.
- [x] #2 An end at or before the start MUST return 400 with a field-level error identifying endAt.
- [x] #3 A booking that ends after the end of the UTC day in which it starts MUST return 400, while a booking ending exactly at midnight MUST be accepted.
- [x] #4 A booker name that is blank after trimming, or longer than 140 characters, MUST return 400.
- [x] #5 A booker name containing control characters MUST return 400.
- [x] #6 An unknown room MUST return 404.
- [x] #7 A request with several invalid fields MUST report all violations in a single RFC 7807 validation body whose keys are camelCase property names.
- [x] #8 Input times carrying a UTC offset MUST be normalised to UTC before validation and storage.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Add Contracts/CreateBookingRequest.cs (bookerName, roomId, startAt, endAt as nullable wire fields) and Validation/CreateBookingValidator.cs, which parses ISO-8601 instants that carry a UTC offset and normalises them to UTC before any rule runs (AC8), then reports every violation in one camelCase-keyed map: end strictly after start (AC2), end on or before the end of the UTC day the start falls in, clamped at DateOnly.MaxValue like RIVA-5 (AC3), booker name non-blank after trim and at most 140 UTF-16 units (AC4), no control characters (AC5), and required fields (AC7).
2. Add POST /api/bookings to BookingsController: validation first so no invalid payload reaches SQLite (the schema CHECK constraints would otherwise turn a 400 into a 500), 400 ValidationProblemDetails with code validation_failed on violations, 404 ProblemDetails with code room_not_found for an unknown room (AC6), otherwise insert exactly one Booking and return 201 with the BookingResponse body and Location: /api/bookings/{id} (AC1, AC7).
3. Add tests/Riva.Api.Tests/Controllers/CreateBookingEndpointTests.cs on the per-class RivaApiFixture: 201 + identity + Location + exact JSON field set + the persisted UTC row; end == start and end < start; end exactly at midnight accepted vs past it rejected; blank/whitespace names and 141 units rejected while 140 is accepted (including the measuring rule for astral characters); control characters rejected; unknown room 404 with the snake_case code; several violations in one camelCase body plus all four missing fields; offset normalisation proven for storage and for the day rule; zone-less and unparseable instants; validation before the room lookup; and nothing persisted on every rejection (AC1-AC8).
4. Verify: dotnet build Riva.slnx (0 warnings), dotnet test Riva.slnx, dotnet format Riva.slnx --verify-no-changes --no-restore, web typecheck/test/format:check/build, plus a live smoke (curl POST cases against a throwaway database and sqlite3 inspection of the stored row).
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implementation progress (base commit 85c84f3).

What changed:
- src/Riva.Api/Contracts/CreateBookingRequest.cs (new): bookerName/roomId/startAt/endAt, all nullable so an absent field is a reportable violation. Instants are wire strings parsed by the API rather than DateTimeOffset, because a framework parse failure aborts the whole body at the first bad value (AC7 wants every violation at once) and because the offset must be explicit — a zone-less time is rejected instead of being read under the host zone, which is the handoff RIVA-1 recorded.
- src/Riva.Api/Validation/CreateBookingValidator.cs (new): normalises each instant to UTC first (DateTimeOffset.UtcDateTime) and then applies every rule, collecting all violations under camelCase wire keys: required fields, ISO-8601 with Z or +hh:mm and at most seven fractional digits, end strictly after start, end on or before the midnight closing the UTC day the start falls in (DateOnly.MaxValue clamped like RIVA-5), booker name non-blank after Trim, no control characters (char.IsControl, the one rule with no schema constraint), and at most 140 UTF-16 code units. Returns the trimmed name and UTC instants so the entity is built from values the schema accepts.
- src/Riva.Api/Controllers/BookingsController.cs: POST /api/bookings validates before any query, answers 400 through ProblemDetailsFactory.CreateValidationProblemDetails (so type/title/traceId match the RIVA-5 400) with the code extension validation_failed, answers 404 ProblemDetails with code room_not_found for an unknown room, and otherwise inserts one row and returns 201 with the BookingResponse body and Location: /api/bookings/{id}. No overlap detection, no cancel/update route (RIVA-7/RIVA-9).

Decisions: name length is counted in UTF-16 code units (string.Length) deliberately, which is never looser than the schema length() counting code points, so the API can never accept a name the INSERT rejects; the submitted value is checked for control characters before trimming, and stored trimmed; validation always wins over the room lookup, so an unusable payload naming a missing room is a 400 and never reaches the database.

Evidence so far (final tree):
- dotnet build Riva.slnx --no-incremental 0 warnings/0 errors; dotnet test Riva.slnx 103 passed (66 pre-existing + 37 new cases); dotnet format Riva.slnx --verify-no-changes --no-restore clean; web typecheck clean, 2 vitest passed, biome ci clean, npm run build green; no *.db file in the repository.
- New tests: tests/Riva.Api.Tests/Controllers/CreateBookingEndpointTests.cs, 37 cases on the per-class fixture, each owning its own day: 201 with identity, exact JSON field set, Location and the persisted UTC row; end == start and end < start 400 keyed endAt; end exactly at the next midnight 201 at start 00:00 and 23:00 while 00:01/01:30 past it are 400; blank names (empty, spaces, tab, U+00A0, U+3000) 400; 140 accepted / 141 rejected; 70 astral characters (140 units) accepted and 71 rejected, pinning the measuring rule; trimming; six control characters 400; roomId 0 and 9999 404 with code room_not_found; several violations in one camelCase body; {} reporting all four required fields; validation winning over the room lookup; +02:00/-05:00 stored as 10:00Z/13:00Z; an offset-bearing booking rejected because its UTC day differs from its wall-clock day and another accepted for the mirror reason; six unusable start instants; a zone-less end. Every rejection asserts 400 (never 500), which is the proof the API validates before SQLite sees the payload.
- Live smoke (dotnet run, ConnectionStrings__Bookings=/tmp/riva-riva6.db, deleted afterwards): POST with +02:00/-05:00 returned 201 Location /api/bookings/1 and {"startAt":"2031-05-04T10:00:00Z","endAt":"2031-05-04T13:00:00Z"}; sqlite3 showed the row stored as 2031-05-04 10:00:00 / 13:00:00; end == start, past-midnight end, blank name, 141 characters, control character and zone-less instant each returned 400 application/problem+json with the camelCase key and code validation_failed; end exactly at midnight returned 201; unknown room returned 404 application/problem+json with code room_not_found.
- Mutations (each restored afterwards): dropping the control-character rule fails 6; dropping the day rule fails 3; dropping the length rule fails 2; replacing the blank rule with a null check fails 6 and the blank cases then surface as SQLite CHECK 500s instead of 400, which is the trap this ticket exists for; using the wall clock instead of the UTC normalised value fails 3; allowing end == start fails 1; answering 200 without Location fails 8; dropping the validation code extension fails 28; falling through to INSERT for an unknown room fails 2 (SQLite FK 500).

Round-2 corrections (this block describes the committed code where it disagrees with the progress note above):
- The validator is not one file: to honour AGENTS.md "one type per file" it is now src/Riva.Api/Validation/ValidatedBooking.cs, BookingValidation.cs and CreateBookingValidator.cs (one public type each), with the behaviour unchanged.
- The suite is 106 tests: 66 pre-existing plus 40 cases in CreateBookingEndpointTests, not the 37 stated earlier. The extra cases are Booking_ending_at_the_last_instant_of_its_utc_day_is_accepted (end 23:59:59.9999999Z, which also proves seven fractional digits parse) and two more unusable-start rows, 9999-12-31T23:00:00-05:00 and 0001-01-01T00:00:00+05:00 (offsets whose UTC instant is out of range; DateTimeOffset.TryParse returns false for them rather than throwing, so they are a 400 and not a 500).
- The instant error message is now "must be an ISO-8601 instant carrying a UTC offset that is representable in UTC", because the out-of-range rows above are well-formed ISO-8601 and the old wording blamed the format.
- AssertNothingStoredAsync now counts rows in [day-1, day+2) instead of only the expected UTC day, so a mis-normalised instant cannot hide outside the window. The class days are ten apart, so no other test lands inside it.
- The round-1 mutation counts in the progress note were re-measured by the reviewer: replacing UtcDateTime with the wall clock fails 4 tests, not 3. Every other count held.

Independent review (two rounds, a fresh general-purpose subagent each round because the agent id is not returned across spawns, base commit 85c84f3):
- Round 1: 8/8 ACs PASS, 0 blocking findings. It re-ran every gate, drove a live app on a throwaway database (8 accepted rows for 8 201s, zero rows for ~15 rejections, offsets stored as offset-free UTC TEXT), and mutation-tested the day rule (3 failures), control characters (6), UTC normalisation (4), the length limit (1), 201/Location (8), end == start (1), the blank rule (6, whose failures are SQLite CHECK 500s, i.e. the trap) and the unknown-room guard (2 FK 500s). It found the stale three-types-in-one-file convention breach, the out-of-range message wording and the narrow nothing-stored window, all fixed above.
- Round 2 (on the fixed tree): 8/8 ACs PASS, 0 blocking findings, all seven round-1 items Fixed or acceptable-carried. It confirmed the file split introduced no behaviour change, that the widened window still isolates the class, that the new tests bite, and independently repeated the mutations (including the blank-rule 500 demonstration). Its two new non-blocking items are carried below after the two-round cap, so the commit is exactly the reviewed diff.

Carried-forward non-blocking observations (the commit is exactly the twice-reviewed diff):
- The DateOnly.MaxValue clamp is pinned as present but not as correct: no test posts a booking on 9999-12-31, so disabling the clamp leaves 106/106 green even though the endpoint would then throw on AddDays(1). Verified correct live (start 9999-12-31T22:00Z to 23:59:59.9999999Z returns 201). Natural home: RIVA-15 coverage audit.
- The "representable in UTC" wording is exercised only by status and key, not by asserting the message.
- Deliberate decisions recorded for review: the 140-character limit applies to the trimmed name (a 141-character submission whose extra character is trailing whitespace is stored as 140); the accepted wire format is exactly what the API emits, so lowercase z is rejected; length is counted in UTF-16 code units, never looser than the schema's code-point length().
- Out of this ticket's scope, handed off by note: a second active booking with an identical start instant in the same room still answers 500 from the RIVA-2 unique index instead of 409 (RIVA-7); and framework model-binding failures (wrong-typed JSON) answer 400 with keys like request / $.bookerName and no code extension (RIVA-10 must not assume code is always present).
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Added booking creation with the whole validation contract, so a bad request is answered by the API as a 400 with field errors instead of by SQLite as a 500.

Changed:
- `src/Riva.Api/Contracts/CreateBookingRequest.cs` — bookerName, roomId, startAt, endAt, all nullable so an absent field is a reportable violation. Instants are wire strings parsed by the validator: a framework parse failure would abort the body at the first bad value (AC7 wants every violation at once), and an explicit parser can reject a zone-less time instead of reading it under the host zone, which is the handoff RIVA-1 recorded.
- `src/Riva.Api/Validation/` — `CreateBookingValidator` normalises each instant with `DateTimeOffset.UtcDateTime` before applying any rule, then collects every violation under camelCase wire keys: required fields, ISO-8601 with `Z`/`+hh:mm` and at most seven fractional digits, end strictly after start, end on or before the midnight closing the UTC day the start falls in (with the `DateOnly.MaxValue` clamp RIVA-5 uses), booker name non-blank after trim, no control characters (`char.IsControl`, the one rule with no schema constraint), and at most 140 UTF-16 code units. It returns the trimmed name and UTC instants (`ValidatedBooking`) or the errors (`BookingValidation`), so the entity is built from values the schema accepts.
- `src/Riva.Api/Controllers/BookingsController.cs` — `POST /api/bookings` validates before any query; violations become `ProblemDetailsFactory.CreateValidationProblemDetails` (same envelope as the RIVA-5 400) with `code: validation_failed`; an unknown room becomes 404 `ProblemDetails` with `code: room_not_found`; otherwise one row is inserted and the answer is 201 with the `BookingResponse` body and `Location: /api/bookings/{id}`. No overlap detection, no cancel/update route (RIVA-7/RIVA-9).
- `tests/Riva.Api.Tests/Controllers/CreateBookingEndpointTests.cs` — 40 cases on the per-class fixture, each owning its own day: 201 with identity, exact JSON field set, Location and the persisted UTC row; end == start and end < start 400 keyed endAt; end exactly at the next midnight accepted at start 00:00 and 23:00 and at the day's last tick while 00:01/01:30 past it are 400; blank names (empty, spaces, tab, U+00A0, U+3000) 400; 140 accepted / 141 rejected; 70 astral characters (140 units) accepted and 71 rejected, pinning the measuring rule; trimming; six control characters 400; roomId 0 and 9999 404 with room_not_found; several violations in one camelCase body; {} reporting all four required fields; validation winning over the room lookup; +02:00/-05:00 stored as 10:00Z/13:00Z; one offset-bearing booking rejected because its UTC day differs from its wall-clock day and the mirror accepted; eight unusable start instants (zone-less, non-ISO, impossible dates, out-of-UTC-range offsets); a zone-less end. Every rejection asserts 400, never 500.

Decisions: the 140-character limit is counted in UTF-16 code units on the trimmed value (never looser than the schema's code-point `length()`, so the API cannot accept a name the INSERT rejects); the accepted wire format is exactly what the API emits, so lowercase `z` is rejected; control characters are checked on the submitted value before trimming; validation always precedes the room lookup.

Verification: `dotnet build Riva.slnx --no-incremental` 0 warnings/0 errors; `dotnet test Riva.slnx` 106 passed (66 pre-existing + 40 new, green on repeated runs); `dotnet format Riva.slnx --verify-no-changes --no-restore` clean; web typecheck clean, 2 vitest passed, `biome ci` clean, `npm run build` green; no `*.db` in the repository. Live smoke on a throwaway database: the offset request returned 201 with Location /api/bookings/1 and `10:00Z`/`13:00Z` in the body and `2031-05-04 10:00:00`/`13:00:00` in SQLite; end == start, past-midnight end, blank name, 141 characters, a control character and a zone-less instant each returned 400 `application/problem+json` with the camelCase key and `code: validation_failed`; a midnight end returned 201; an unknown room returned 404 with `code: room_not_found`. Mutations (each restored): the day rule 3 failures, control characters 6, UTC normalisation 4, length limit 1, 201/Location 9, end == start 1, unknown-room guard 2 FK 500s, and replacing the blank rule with a null check 6 whose failures are SQLite CHECK 500s — the trap that motivated the ticket.

Review: two fresh-subagent rounds (base commit 85c84f3), round 1 8/8 ACs PASS with 0 blocking findings and round 2 8/8 ACs PASS with 0 blocking findings on the fixed tree; both rounds re-ran every gate, drove a live app on a throwaway database, inspected rows with sqlite3 and mutation-tested the rules themselves. Round-1 items fixed before round 2: the validator split into three files (AGENTS.md one-type-per-file), the out-of-UTC-range instants given an accurate message and two test rows, and the nothing-stored helper widened to a three-day window.

Risks/follow-ups (non-blocking, recorded in the notes): the `DateOnly.MaxValue` clamp is correct but unpinned (add a 9999-12-31 booking test in RIVA-15); due to scope, an identical start instant in the same room still answers 500 from the RIVA-2 unique index instead of 409 (noted on RIVA-7); framework model-binding failures answer 400 with keys like `request`/`$.bookerName` and no `code` (noted on RIVA-10); the `representable in UTC` message is not asserted.
<!-- SECTION:FINAL_SUMMARY:END -->

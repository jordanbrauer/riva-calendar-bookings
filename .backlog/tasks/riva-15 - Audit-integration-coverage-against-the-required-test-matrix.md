---
id: RIVA-15
title: Audit integration coverage against the required test matrix
status: Done
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T13:22:00Z'
labels:
  - tests
milestone: m-3
dependencies:
  - RIVA-8
  - RIVA-9
  - RIVA-14
ordinal: 15000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The assessment enumerates cases that must be proven by tests, and they do not map one-to-one onto endpoints. This task closes the gap between each endpoint having some test and the required matrix being demonstrably covered.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 Every API action (list rooms, list a day of bookings, create, cancel) MUST have at least one integration test exercising the real HTTP pipeline.
- [x] #2 Overlapping, adjacent, and previously-cancelled-slot bookings MUST each be verified by querying persisted rows.
- [x] #3 Invalid times, day-boundary violations, unknown rooms, and malformed dates MUST each have a failing-path test.
- [x] #4 The concurrent-request test MUST exist and MUST assert both status codes and the single persisted row.
- [x] #5 The full suite MUST run with no manual setup and MUST NOT depend on the development database.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Baseline the green suite (dotnet build/test, web typecheck/test/format/build) and record the current test inventory.
2. Build the coverage matrix mapping booking-assessment.md "Testing requirements" and AC1-AC5 to the existing integration tests; record duplicates and weak assertions.
3. Mutation-check the suspicious assertions (adjacent bookings, overlapping rejection, cancelled-slot release, day-listing window, cancel idempotence) by perturbing src/Riva.Api and confirming a test fails; a surviving mutation is a real gap.
4. Add only the tests the matrix and mutations show are missing, in the existing per-class RivaApiFixture style, asserting on persisted rows through EF Core.
5. Re-run the gates (build, test, dotnet format, web typecheck/test/format/build) plus a live smoke over a temp database; confirm no development database file is created.
6. Independent subagent review of the diff against the verbatim ACs; fix failures; re-review.
7. Finalize the ticket with the matrix and evidence, then land one commit.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Audit method: read every test class, mapped booking-assessment.md "Testing requirements" and AC1-AC5 onto the tests that exist, then mutation-checked the load-bearing assertions (15 single-source mutations in src/Riva.Api, full suite run for each, source reverted).

Coverage matrix (requirement to test):
- list rooms (AC1): RoomsEndpointTests.Get_rooms_returns_every_room_with_its_identity_and_name, Get_rooms_publishes_only_the_contract_fields, Get_rooms_orders_the_rooms_by_their_identity_not_their_name (new).
- list a day of bookings (AC1): BookingsEndpointTests (10 tests: day window, cancelled rows, ordering, contract shape, dates).
- create (AC1): CreateBookingEndpointTests (14), BookingConflictEndpointTests (10), ConcurrentBookingEndpointTests (7).
- cancel (AC1): CancelBookingEndpointTests (11).
- persisted rows for overlapping bookings (AC2): BookingConflictEndpointTests.Overlapping_booking_answers_409_and_persists_nothing (asserts the single persisted row's identity, room and interval), Boundary_is_judged_to_the_tick, Conflict_body_names_the_blocking_bookings_identity_room_and_interval.
- persisted rows for adjacent bookings (AC2): BookingConflictEndpointTests.Booking_sharing_a_boundary_with_an_active_booking_is_accepted (both intervals read back through EF Core), Boundary_is_judged_to_the_tick.
- persisted rows for a previously cancelled slot (AC2): CancelBookingEndpointTests.Cancelled_slot_is_bookable_again_and_persists_a_new_active_row, Cancelled_booking_stops_blocking_the_room, BookingConflictEndpointTests.Overlap_with_a_cancelled_booking_only_is_accepted.
- invalid times (AC3): CreateBookingEndpointTests.End_at_or_before_the_start_answers_400_keyed_to_endAt (plus nothing stored), Validation_wins_over_the_conflict_check (new: 400 not 409 on a busy slot).
- day-boundary violations (AC3): Booking_ending_after_the_utc_day_of_its_start_answers_400_keyed_to_endAt, Booking_ending_exactly_at_the_next_midnight_is_accepted, Booking_on_the_last_representable_utc_day_is_accepted (new), BookingsEndpointTests.The_last_representable_date_lists_the_booking_stored_on_it (new).
- unknown rooms (AC3): CreateBookingEndpointTests.Unknown_room_answers_404_problem_details_with_the_room_not_found_code.
- malformed dates (AC3): BookingsEndpointTests.Unparseable_date_returns_400_with_a_field_level_error (7 inputs) and Missing_date_returns_400_with_a_field_level_error_and_no_bookings.
- concurrent pair, both status codes and the single row (AC4): ConcurrentBookingEndpointTests.Concurrent_identical_requests_create_one_booking (201 + 409 asserted, one persisted row), Concurrent_overlapping_requests_create_one_booking (3 shapes x 8 attempts), A_burst_of_overlapping_requests_answers_only_201_and_409.
- no manual setup, development database untouched (AC5): RivaApiFixture (temp file per class, schema from the production migrations at startup), RivaApiFixtureTests.Starting_a_fixture_creates_and_migrates_a_database_file_of_its_own, The_application_contexts_point_at_the_fixture_database, Disposing_a_fixture_deletes_the_database_file_and_its_sidecars; DatabaseConfigurationTests.Shipped_configuration_points_at_the_gitignored_database_file.
- frontend interaction test (assessment): web/src/interaction.test.ts (RIVA-14, unchanged).

Gaps closed. Each one was a carry-forward recorded by the ticket that landed the code, or an assertion that did not prove the behaviour:
1. RIVA-2 carry-forward: the blank-name theory sampled 10 of the 25 Unicode White_Space code points, so dropping U+1680, U+205F or the U+2000-U+200A run from WhitespaceCharacterCodes stayed green. The theory is now driven by MemberData over the whole property and a new fact pins that list to char.IsWhiteSpace.
2. RIVA-5 carry-forward: no row was ever stored on DateOnly.MaxValue, so a clamp that silently emptied the last day stayed green. New The_last_representable_date_lists_the_booking_stored_on_it; the old extreme-date theory dropped its 9999-12-31 empty assertion because the class shares one database.
3. RIVA-6 carry-forward: nothing posted a booking on 9999-12-31, so removing the validator's MaxValue clamp stayed green. New Booking_on_the_last_representable_utc_day_is_accepted (201 plus the persisted row, to the second).
4. RIVA-7 carry-forward: validation winning over the overlap check was structural only. New Validation_wins_over_the_conflict_check (400 validation_failed keyed to endAt, blocker row untouched).
5. RIVA-5 carry-forward: ordering the rooms by name would have satisfied the listing test, because the three seeded names sort in id order. New Get_rooms_orders_the_rooms_by_their_identity_not_their_name (adds "Aardvark" for one test and deletes it again).
6. AC2 was thin on the adjacent and same-instant cases: they only counted rows. They now read the intervals back through EF Core, and the overlap rejection asserts the surviving row is the blocker rather than a count.

Mutation evidence (each applied alone to src/Riva.Api, full suite run, source reverted):
- killed by tests that already existed: adjacency treated as a conflict (overlap predicate <=), overlap check ignoring CancelledAt, day listing ignoring CancelledAt, listing window inclusive of the next midnight, listing window excluding its own midnight, listing losing the start tiebreak, cancel re-stamping a cancelled row, cancel reporting success for every id, end equal to start accepted by validation, end at the next midnight rejected, control-character booker name accepted, UTC day rule widened to two days, room lookup widened to every room.
- killed only by the tests added here: last-day clamp removed from the day listing, last-day clamp removed from the validator, whitespace constraint missing U+1680 (with the migration, designer and snapshot), rooms ordered by name, end equal to start accepted by validation (also fails Validation_wins_over_the_conflict_check).
- survivors, both explained rather than holes: changing IsolationLevel.Serializable to ReadCommitted leaves the suite green because Microsoft.Data.Sqlite treats every level except ReadUncommitted as non-deferred (BEGIN IMMEDIATE), verified with a throwaway probe, so that mutation is a no-op; removing OrderBy(RoomId) from the rooms listing left it green because the seeded rowids already arrive in id order, which the new ordering test now pins against a name-sorting room.

Recorded, not fixed (no behaviour, endpoint, contract or schema change in this ticket):
- Duplicate coverage is deliberate and was not extended: BookingConstraintsTests proves the schema constraints directly while the endpoint tests prove the API validates before SQLite sees a row. Both are needed because an unvalidated violation would surface as a 500.
- The 201 Location is /api/bookings/{id}, a route that only supports DELETE (OpenAPI pins delete-only). RIVA-6 and RIVA-20 settled that on purpose ("the URI that cancels it"), so a GET-by-id stays a product decision for the owner.
- A leftover dotnet run instance on :5080 and its gitignored src/Riva.Api/riva.db were already in the working tree. The live smoke ran on :5099 against /tmp/riva15-smoke.db (deleted afterwards); the stray process was ended during cleanup and is not restarted.

Review round 1 (fresh general-purpose subagent) verdict: 5/5 ACs pass, but do not commit as-is. Two blocking findings, both acted on; no production code was changed.

BLOCKING FINDING 1 (product defect, recorded not fixed — the ticket's scope forbids application changes): src/Riva.Api/Controllers/BookingsController.cs:99 clamps the day-listing window to DateTime.MaxValue, whose Kind is Unspecified, so UtcDateTimeConverter converts that query bound with ToUniversalTime() against the host zone. On a host at UTC+2 or later the clamped window ends hours before midnight, so the tail of the last representable UTC day is accepted on create but never listed — an inconsistency in an API whose contract is "UTC throughout".
Evidence, reproduced live on a UTC+5:30 host (TZ=Asia/Kolkata, App on :5099 against /tmp/riva15-defect.db):
  POST /api/bookings {"startAt":"9999-12-31T22:00:00Z","endAt":"9999-12-31T23:59:59Z"} -> 201, row persisted (sqlite3: 9999-12-31 22:00:00 / 23:59:59)
  GET /api/bookings?date=9999-12-31 -> 200 []
Also: TZ=UTC passes the day-listing tests, TZ=Asia/Kolkata fails them. The sibling clamp in src/Riva.Api/Validation/CreateBookingValidator.cs (line ~172) is a tick comparison with no converter and is zone-independent — verified under Australia/Sydney.
Suggested one-line product fix, for the owner to approve (NOT applied here): in BookingsController.GetDay, clamp with DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc). This is not fixed and no follow-up ticket was created, per the ticket's scope; the owner decides whether to schedule it.

BLOCKING FINDING 2 (fixed here, test code): the new last-day listing test stored its row at 22:00 UTC, so it inherited defect 1 and failed on hosts at UTC+2 or later — the suite was green only on some machines. The row now sits at 00:00-01:00 UTC on 9999-12-31, which is inside the clamped window in every host zone while still failing if the clamp is removed (verified: removing the clamp fails the test, and the suite is 174/174 under TZ=UTC, Asia/Kolkata, Australia/Sydney, America/Los_Angeles and Pacific/Kiritimati (UTC+14)). The defect above is recorded instead of pinned by a red test.

Corrections to the notes above (the counts were off): BookingsEndpointTests is 11 test methods / 17 cases, CreateBookingEndpointTests 19/41, BookingConflictEndpointTests 9/16, ConcurrentBookingEndpointTests 6/8, CancelBookingEndpointTests 10/12, RoomsEndpointTests 3/3. The mutation audit applied 15 mutations; "end equal to start accepted" is killed by both an existing test and Validation_wins_over_the_conflict_check, so it appears in both lists.

Review round 2 (a fresh reviewer, because round 1's reviewer id could not be resumed): 5/5 ACs PASS, 0 blocking findings, commit recommended. It independently re-ran every gate (build 0 warnings, 174/174, dotnet format clean, web typecheck 113/113 and Biome clean), confirmed git diff against 5626638 touches no src/ file, reproduced the clamp mutation kill (only The_last_representable_date_lists_the_booking_stored_on_it fails), ran the suite green under TZ=UTC, Asia/Kolkata, Australia/Sydney, Pacific/Kiritimati and America/Los_Angeles, and reproduced the recorded defect end to end on its own server. It also confirmed the dev-database file's mtime does not move across the runs.

Corrections it asked for, applied: BookingConflictEndpointTests is 8 test methods / 16 cases and CreateBookingEndpointTests is 20 / 41 (the round-2 correction note above said 9/16 and 19/41); the comment on the last-day listing test now says a clamp that stopped short of the row would answer an empty list, because tail truncation inside that day is the recorded product defect and cannot be pinned portably. The rooms-ordering survivor is unchanged and still a survivor: the new test kills OrderBy(Name), not a missing ORDER BY, which SQLite's rowid order happens to make indistinguishable.

Final gates after those edits: dotnet build Riva.slnx 0 warnings 0 errors; dotnet test Riva.slnx 174 passed; TZ=Australia/Sydney dotnet test 174 passed; dotnet format Riva.slnx --verify-no-changes exit 0; cd web npm run typecheck clean, npm test 113 passed (13 files), npm run format:check clean; npm run build clean and its gitignored output removed again; live smoke on :5099 against /tmp/riva15-smoke.db served /, /api/health, /assets/index.js with 200, created and listed the last-day booking, rejected a U+1680 booker name and end == start with 400 validation_failed, accepted adjacent bookings (201, 201) and refused the overlapping third with 409, and cancelled with 204.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Changed: tests only (no application code, endpoint, contract or schema touched). Six gaps in the required test matrix were closed, each one either a carry-forward a previous ticket recorded for this audit or an assertion that did not prove its own claim.
- tests/Riva.Api.Tests/Data/BookingConstraintsTests.cs: the blank-booker-name theory is driven by MemberData over the whole Unicode White_Space property (25 code points) instead of a 10-point sample, and a new fact pins that list to char.IsWhiteSpace, closing RIVA-2's "drop U+1680/U+205F/U+2000-U+200A and the suite stays green" carry-forward.
- tests/Riva.Api.Tests/Controllers/BookingsEndpointTests.cs: new The_last_representable_date_lists_the_booking_stored_on_it stores a row on 9999-12-31 and asserts it is listed, closing RIVA-5's "the MaxValue clamp is pinned as present, not as correct" carry-forward; the old extreme-date theory keeps only the earliest day because the class shares one database.
- tests/Riva.Api.Tests/Controllers/CreateBookingEndpointTests.cs: new Booking_on_the_last_representable_utc_day_is_accepted posts 9999-12-31 and asserts the persisted row, closing RIVA-6's carry-forward.
- tests/Riva.Api.Tests/Controllers/BookingConflictEndpointTests.cs: new Validation_wins_over_the_conflict_check closes RIVA-7's "validation beating the conflict check is structural, not pinned"; adjacent bookings, the overlap refusal and the same-instant-two-rooms case now read the persisted rows back through EF Core (identity, room, interval, CancelledAt) instead of counting them.
- tests/Riva.Api.Tests/Controllers/RoomsEndpointTests.cs: new Get_rooms_orders_the_rooms_by_their_identity_not_their_name proves the listing is ordered by identity rather than name, which the three seeded names could not distinguish.

Why: the assessment enumerates what the tests must demonstrate, and "each endpoint has some test" is weaker than "each required case is demonstrably covered". The audit built the matrix, mutation-checked the load-bearing assertions, and added only the tests that closed real holes (no duplicated coverage).

Verification: dotnet build Riva.slnx 0 warnings / 0 errors; dotnet test Riva.slnx 174 passed (was 152), and still 174 under TZ=UTC, Asia/Kolkata, Australia/Sydney, America/Los_Angeles and Pacific/Kiritimati; dotnet format Riva.slnx --verify-no-changes clean; cd web && npm run typecheck, npm test (113, 13 files), npm run format:check and npm run build all clean (gitignored build output removed); live smoke on a free port against a /tmp database served /, /api/health and /assets/index.js with 200, created and listed the last-day booking, rejected a U+1680 booker name and end == start with 400 validation_failed, accepted adjacent bookings and refused the overlapping third with 409, and cancelled with 204. Mutation audit: 15 single-source mutations, 13 killed by tests that already existed and 5 kills attributable to the tests added here (two survivors explained: ReadCommitted is a no-op in Microsoft.Data.Sqlite, and a missing ORDER BY is indistinguishable from the seeded rowid order). Independent review: two rounds by fresh subagents, each with concrete commands; round 1 raised two blocking findings (both acted on), round 2 returned 5/5 ACs PASS with 0 blocking findings.

Risks/follow-ups (recorded, not fixed, no follow-up ticket created):
- Product defect found and recorded with a live reproduction: src/Riva.Api/Controllers/BookingsController.cs:99 clamps the day listing to DateTime.MaxValue, whose Kind is Unspecified, so the value is converted against the host zone; on hosts at UTC+2 or later a booking in the tail of 9999-12-31 is accepted (201, row stored) but never listed. Owner decision needed; the one-line fix is DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc), which this ticket's test-only scope forbade.
- The 201 Location is /api/bookings/{id}, a route that only supports DELETE (settled by RIVA-6/RIVA-20), so a GET-by-id remains a product decision.
- A leftover dotnet run instance on :5080 with its gitignored src/Riva.Api/riva.db predated this work; it was ended during cleanup and is not restarted. The suite never touches that file (mtime unchanged across every run).
<!-- SECTION:FINAL_SUMMARY:END -->

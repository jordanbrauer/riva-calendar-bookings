---
id: RIVA-24
title: Fix the host-zone clamp on the last representable booking day
status: Done
assignee: []
created_date: '2026-11-27T13:34:00Z'
updated_date: '2026-11-27T13:42:00Z'
labels:
  - backend
  - tests
milestone: m-3
dependencies:
  - RIVA-5
type: bug
ordinal: 24000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Found while auditing coverage for RIVA-15 and reproduced independently: the day listing computes its upper bound as DateTime.MaxValue when the requested day is DateOnly.MaxValue. That value carries DateTimeKind.Unspecified, so the UTC value converter rewrites it against the host zone, and on hosts east of UTC the listing silently drops bookings that start late on 9999-12-31. It is a year-9999 edge case, which is exactly why it survived every other ticket: no ordinary day exercises the clamp.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 The day listing MUST return a booking that starts late on 9999-12-31 regardless of the host time zone.
- [x] #2 The listing's upper bound MUST be a UTC instant, or MUST NOT be a value whose kind can be reinterpreted by the UTC converter.
- [x] #3 A regression test MUST fail if the upper bound is passed to the converter as a host-local or unspecified-kind value.
- [x] #4 Behaviour for every other day, including the ordinary day-window boundary tests, MUST remain unchanged.
- [x] #5 The full backend suite MUST pass, including under a non-UTC host time zone.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Extract the listing day window from GetDay into one internal static helper (UtcDayWindow(DateOnly)) that returns the UTC start and exclusive end, with the last representable day's bound built as DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc) so the UTC value converter receives a UTC instant (AC2).
2. Add InternalsVisibleTo("Riva.Api.Tests") so the bound can be asserted directly, independent of the host time zone (AC3).
3. Add a unit test on the helper: DateOnly.MaxValue yields a Utc-kind bound covering the whole day, ordinary days still yield the Utc next midnight (AC2, AC4); this test fails on any host if the bound regresses to Unspecified.
4. Rewrite the existing last-day integration test to list a booking at 9999-12-31T23:00Z-23:30Z, the reproduced repro, and drop the comment that documents the defect (AC1).
5. Run the gates under TZ=UTC, TZ=Pacific/Kiritimati and TZ=America/New_York, and confirm the new tests fail against the unfixed clamp (AC5).
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Reproduced on the unfixed code: with TZ=Pacific/Kiritimati the live app answered 201 for POST /api/bookings 9999-12-31T23:00Z-23:30Z and stored the row, while GET /api/bookings?date=9999-12-31 answered []; the same database listed the row under TZ=UTC. Mechanism: DateTime.MaxValue is DateTimeKind.Unspecified, so UtcDateTimeConverter maps it through ToUniversalTime, which subtracts the +14 host offset and ends the window at 9999-12-31T09:59:59.9999999Z.

Fix: GetDay now takes its window from a new internal static UtcDayWindow(DateOnly) helper that states both ends as UTC instants and builds the last day's exclusive bound as DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc), so the converter passes it through untouched. The exclusive bound costs nothing: a start at DateTime.MaxValue could not carry a later end, so no valid booking can be excluded.

Seam: Riva.Api.csproj now declares InternalsVisibleTo("Riva.Api.Tests") so the bound's kind can be asserted directly. This is what satisfies AC3 on a UTC host: the converted value is identical whether or not the bound is unspecified when the host zone is UTC, so only a kind assertion (or a non-UTC host) can fail. The integration test alone would be green on UTC for the broken clamp.

Tests: new BookingDayWindowTests (4 unit tests: last-day bound kind/ticks, bound survives the real UTC converter, 23:00 instant inside the window, ordinary day still next midnight) and the existing last-day integration test now books 23:00Z-23:30Z instead of the start of the day, matching the repro.

Mutation check: reverting the clamp to a bare DateTime.MaxValue fails The_last_representable_day_ends_at_a_utc_instant under TZ=UTC (1 failure) and under TZ=Pacific/Kiritimati fails that test, the converter test and the last-day endpoint test (3 failures). Restored the fix afterwards.

Gates: dotnet build Riva.slnx 0 warnings; dotnet test Riva.slnx 178/178 passed under TZ=UTC, TZ=Pacific/Kiritimati, TZ=America/New_York and TZ=Pacific/Honolulu; dotnet format --verify-no-changes clean; web typecheck/113 tests/format:check/build green.

Out of scope, recorded not fixed: CreateBookingValidator.ValidateInterval holds the same bare DateTime.MaxValue sentinel for the last day, but it compares that bound in memory against an already-UTC start/end (tick comparison, no value converter and no host-zone rewrite), so it is correct as written.

Review round 1 (fresh subagent): ACCEPT, AC1-AC5 all PASS, 0 blocking findings. Two non-blocking suggestions were adopted in a test-only delta: a comment pinning the kind assertion as a contract, and a DateOnly.MinValue fact for the ordinary path. Review round 2 (fresh subagent, delta only): ACCEPT, 0 blocking findings; mutation of the clamp still fails the kind test under TZ=UTC (1 failure) and three tests under TZ=Pacific/Kiritimati.

Final counts after the delta: 179 backend tests (was 174 before this ticket: 4 new unit tests in BookingDayWindowTests plus the strengthened last-day endpoint test), all 179 green under TZ=UTC, TZ=Pacific/Kiritimati, TZ=America/New_York and TZ=Asia/Kathmandu; frontend 113 tests green.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Changed: BookingsController.GetDay now takes its day window from a new internal static helper, UtcDayWindow(DateOnly), which states both ends of the half-open window as UTC instants and builds the last representable day's exclusive bound as DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc). Why: a bare DateTime.MaxValue is DateTimeKind.Unspecified, so UtcDateTimeConverter mapped it through ToUniversalTime, subtracting the host zone offset; on hosts east of UTC the window ended hours before the day did and late 9999-12-31 bookings silently vanished from the listing. Riva.Api.csproj gains InternalsVisibleTo("Riva.Api.Tests") as the test seam, because on a UTC host the converted bound is identical either way and only the instant's kind can catch a regression. Tests: BookingDayWindowTests covers the last day's bound kind and ticks, the bound's survival through the real converter, a 23:00 UTC instant inside the window, an ordinary day's next-midnight bound, and DateOnly.MinValue as an ordinary day; the existing last-day endpoint test now books 23:00Z-23:30Z, which is the reproduced defect. Verification: dotnet build 0 warnings; 179/179 backend tests under TZ=UTC, Pacific/Kiritimati, America/New_York and Asia/Kathmandu; dotnet format --verify-no-changes clean; frontend typecheck, 113 tests, biome format:check and build green. Reverting the clamp fails the kind test on a UTC host and three tests under Kiritimati. Risks: none known; the exclusive bound excludes only a start at DateTime.MaxValue, which no valid booking can hold because its end must be later. Follow-up, recorded not done: CreateBookingValidator.ValidateInterval keeps the same bare DateTime.MaxValue sentinel, but compares it in memory by ticks with no converter, so it is correct as written.
<!-- SECTION:FINAL_SUMMARY:END -->

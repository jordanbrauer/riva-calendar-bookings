---
id: RIVA-2
title: Enforce booking invariants in the SQLite schema
status: Done
assignee:
  - '@jordanbrauer'
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T01:59:00Z'
labels:
  - database
milestone: m-0
dependencies:
  - RIVA-1
ordinal: 2000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
SQLite has no range exclusion constraint, so the invariants it can express must be enforced by the database rather than trusted to controller code. Without that, a bug or a second code path can persist rows that violate the product rules.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 The schema MUST reject a booking whose end is not strictly after its start.
- [x] #2 The schema MUST reject a booking whose booker name is empty, whitespace only, or longer than 140 characters.
- [x] #3 The schema MUST reject a second active booking in the same room starting at the same instant.
- [x] #4 The schema MUST permit bookings at the same instant in different rooms.
- [x] #5 Direct SQL inserts that violate these rules MUST fail with a constraint error instead of being stored.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Declare the invariants in BookingDbContext.OnModelCreating (src/Riva.Api/Data/BookingDbContext.cs) with named CHECK constraints and a partial unique index, because migrations do not exist yet: the EF model is the schema source of truth that EnsureCreated emits today and that RIVA-3's InitialCreate migration will reproduce. Constraints: CK_Bookings_EndAt_After_StartAt ("EndAt" > "StartAt", valid because the RIVA-1 converter writes fixed-width offset-free UTC TEXT), CK_Bookings_BookerName_NotBlank (length(trim("BookerName", space/tab/CR/LF)) > 0) and CK_Bookings_BookerName_MaxLength (length("BookerName") <= 140 matching the existing HasMaxLength(140)). Index: unique filtered IX_Bookings_RoomId_StartAt_Active on (RoomId, StartAt) WHERE "CancelledAt" IS NULL, so a second *active* booking at the same instant in the same room is rejected while cancelled rows and other rooms are unaffected (overlap enforcement stays in RIVA-7/RIVA-8; SQLite cannot express it).
2. Add tests/Riva.Api.Tests/Data/BookingConstraintsTests.cs over a real SQLite connection (":memory:" + EnsureCreated, same harness as RIVA-1) covering every AC twice where it matters: through EF SaveChanges and through raw SqliteCommand text so the database rejects the row on its own. AC1: end == start and end < start rejected with SQLITE_CONSTRAINT CHECK. AC2: empty, spaces-only, tab-only and 141-character booker names rejected; 140 characters accepted (boundary). AC3: a second active booking with the same RoomId+StartAt rejected by the filtered unique index (raw SQL and EF), including a different end instant. AC4: identical StartAt in two different rooms accepted. AC5: every raw insert asserts SqliteException SqliteErrorCode 19 / extended 275 or 2067, the named constraint in the message, and that the row count is unchanged afterwards. Extra regression tests: cancelling a booking (setting CancelledAt) frees its start instant for a new booking, and a test that reads sqlite_master to prove the index is UNIQUE and partial.
3. Verify: dotnet build Riva.slnx (0 warnings), dotnet test Riva.slnx (16 existing + new), cd web && npm run typecheck && npm test && npm run build, plus a throwaway sqlite3 dump of the generated schema so the AC evidence is the DDL SQLite actually holds.

4. Correction to step 1: the NotBlank check ended up naming the full Unicode White_Space set via a single char(...) list (see notes), not the four ASCII characters originally planned; test count finished at 23 cases in BookingConstraintsTests rather than the number implied by step 2.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implemented the schema-level invariants in src/Riva.Api/Data/BookingDbContext.cs (base commit defe706).

Decision on migrations: RIVA-3 owns the InitialCreate migration, so the EF model is the schema source of truth here — EnsureCreated emits exactly the DDL a migration would, and RIVA-3 AC5 already requires the generated migration SQL to carry these check constraints and indexes. Tests therefore assert against the DDL a real SQLite engine holds, and RIVA-3 will scaffold from this same model.

Schema now emits (verified by dumping sqlite_master):
  CONSTRAINT "CK_Bookings_EndAt_After_StartAt" CHECK ("EndAt" > "StartAt")
  CONSTRAINT "CK_Bookings_BookerName_NotBlank" CHECK (length(trim("BookerName", char(9) || char(10) || char(13) || char(32))) > 0)
  CONSTRAINT "CK_Bookings_BookerName_MaxLength" CHECK (length("BookerName") <= 140)
  CREATE UNIQUE INDEX "IX_Bookings_RoomId_StartAt_Active" ON "Bookings" ("RoomId", "StartAt") WHERE "CancelledAt" IS NULL

The end>start check compares the converter's fixed-width, offset-free UTC TEXT, so SQLite's lexical comparison is chronological there. trim() is given the ASCII whitespace set explicitly because one-argument trim() only strips spaces. The partial unique index is scoped to active rows so cancelling frees the start instant, and includes RoomId so different rooms stay independent; overlaps (not just equal starts) remain RIVA-7/RIVA-8 work because SQLite cannot express an exclusion constraint.

Tests added: tests/Riva.Api.Tests/Data/BookingConstraintsTests.cs, 17 cases through both EF SaveChanges and raw SqliteCommand inserts (so the failure is the database's, not the change tracker's), asserting SQLITE_CONSTRAINT base code 19, extended CHECK 275 / UNIQUE 2067, the named constraint in the message, that the row count is unchanged afterwards, a 140-character acceptance boundary, cancelled duplicates allowed, and a sqlite_master assertion that the index is UNIQUE and partial.

Mutation check (each mutation restored afterwards): dropping the EndAt check fails 4 tests, dropping NotBlank fails 6, dropping MaxLength fails 3, dropping the index filter fails 3, dropping the index fails 3, reducing trim to spaces only fails the tab/CRLF cases. No test passes for the wrong reason.

Gates: dotnet build Riva.slnx --no-incremental 0 warnings/0 errors, dotnet test Riva.slnx 33 passed (16 pre-existing + 17 new), web typecheck clean, web tests 2 passed, web build green.

Review round 1 (fresh general-purpose subagent, base commit defe706) returned AC2 FAIL: the NotBlank check only trimmed char(9)/10/13/32, so a name made of vertical tab (U+000B), form feed (U+000C) or a non-ASCII space (U+0085, U+00A0, U+1680, U+2000-U+200A, U+2028, U+2029, U+202F, U+205F, U+3000) was still persisted — all of which char.IsWhiteSpace rejects, so AC2 "whitespace only" was not met as written.

Fix: the check now names the full Unicode White_Space set through SQLite char(...) (WhitespaceCharacterCodes constant in BookingDbContext), verified by probe to reject U+000B, U+000C, U+0085, U+00A0, U+1680, U+2007, U+2028, U+202F, U+3000 and U+205F, and to still accept normal names. Added those cases to the EF theory and raw-SQL cases for U+000B/U+00A0.

Also tightened three non-blocking test findings: raw-insert assertions now require the specific named constraint instead of a generic "constraint failed"; the duplicate-start tests assert the exact column list in "UNIQUE constraint failed: Bookings.RoomId, Bookings.StartAt" (SQLite does not name the index in that message, so an index-name assertion would have been wrong); and the sqlite_master dump is keyed by object name rather than type so a future second index on Bookings cannot shadow the assertion.

Post-fix gates: dotnet build --no-incremental 0 warnings/0 errors, dotnet test 39 passed (16 pre-existing + 23 new cases), web typecheck/test/build green, live smoke on :5080 /api/health 200, / 200, /assets/index.js 200 with no *.db created. Mutation re-check: plain space-only trim now fails 9 tests, removing the blank check fails 12, removing the index filter fails 3.

Correction to the notes above (stale snippet): the shipped blank-name constraint is CHECK (length(trim("BookerName", char(9, 10, 11, 12, 13, 32, 133, 160, 5760, 8192, 8193, 8194, 8195, 8196, 8197, 8198, 8199, 8200, 8201, 8202, 8232, 8233, 8239, 8287, 12288))) > 0) — the 25 Unicode White_Space code points, not the four ASCII characters described earlier. BookingConstraintsTests now holds 23 cases (16 pre-existing + 23 = 39 total).

Review round 2 (fresh general-purpose subagent, base commit defe706, after the AC2 fix): 5/5 ACs PASS, 0 blocking findings, all six round-1 items Fixed or Moot. It independently scanned the whole BMP and confirmed the named set equals char.IsWhiteSpace exactly (0 symmetric difference), rejected all 25 code points via raw SQL, mutation-tested every constraint and index variant, and verified in a temp copy that `dotnet ef migrations add InitialCreate` + `database update` produces byte-identical DDL to EnsureCreated — so RIVA-3 can scaffold from this model unchanged.

Carried-forward non-blocking items after the two-round review cap (not changed, so the committed diff is exactly the reviewed diff):
- The whitespace theory samples 10 of the 25 code points; deleting U+1680, U+205F or the U+2000-U+200A run from WhitespaceCharacterCodes leaves the suite green. Suggested fix for RIVA-15 (coverage audit): drive [MemberData] from the code-point list so the test cannot drift from the constraint.
- length() counts code points while HasMaxLength(140) counts UTF-16 units, so 140 astral characters pass the DB check (the DB is only looser than the API). RIVA-6 should pick one measuring rule deliberately.
- The end>start check and the unique index compare canonical TEXT lexically: sound for every write through UtcDateTimeConverter (verified across tick boundaries), but a raw writer using a non-canonical format (e.g. "2026-03-02 10:00:00.0" or an unpadded hour) could bypass or trip them. Inherent to SQLite TEXT storage; any future seed or script must use the provider format.
- UPDATE that re-activates a cancelled duplicate start (SET CancelledAt = NULL) fails with UNIQUE 2067, which RIVA-9 should expect.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Declared the booking invariants SQLite can express in the schema itself, so a bug or a second code path cannot persist a row the product rules forbid.

Changed:
- `src/Riva.Api/Data/BookingDbContext.cs` — three named CHECK constraints on Bookings: `CK_Bookings_EndAt_After_StartAt` ("EndAt" > "StartAt", valid because the RIVA-1 converter writes fixed-width offset-free UTC TEXT, so lexical comparison is chronological), `CK_Bookings_BookerName_NotBlank` (length(trim(name, <25 Unicode White_Space code points>)) > 0, since SQLite has no whitespace predicate) and `CK_Bookings_BookerName_MaxLength` (length <= 140, mirroring the existing HasMaxLength which SQLite does not enforce). Plus a unique filtered index `IX_Bookings_RoomId_StartAt_Active` on (RoomId, StartAt) WHERE "CancelledAt" IS NULL, so a second active booking at the same start instant in one room is impossible while other rooms and cancelled rows stay free.
- `tests/Riva.Api.Tests/Data/BookingConstraintsTests.cs` — 23 cases over a real SQLite connection through both EF SaveChanges and raw SqliteCommand inserts, asserting SQLITE_CONSTRAINT 19 with extended 275/2067, the named constraint in the message, and an unchanged row count; acceptance boundaries (end = start + 1 tick, exactly 140 chars); AC4 as a genuine permission; cancelled duplicates allowed and cancelling freeing the instant; and a sqlite_master assertion that the index is UNIQUE and partial.

Decision: RIVA-3 owns InitialCreate, so the EF model is the schema source of truth here; EnsureCreated emits exactly the DDL a migration would, and a temp-copy check confirmed `dotnet ef migrations add InitialCreate` + `database update` reproduces byte-identical DDL. Overlaps beyond an identical start instant are not expressible in SQLite and stay with RIVA-7/RIVA-8.

Verification: dotnet build Riva.slnx --no-incremental 0 warnings/0 errors; dotnet test Riva.slnx 39 passed (16 pre-existing + 23 new); web typecheck clean, 2 vitest passed, npm run build green; live smoke /api/health 200, / 200, /assets/index.js 200 with no *.db created; each constraint/index mutated away fails its intended tests only.

Review: two independent subagent rounds (fresh general-purpose each round). Round 1 found AC2 FAIL (blank check missed vertical tab, form feed and non-ASCII spaces) and was fixed; round 2 returned 5/5 ACs PASS, 0 blocking findings.

Risks/follow-ups (non-blocking, recorded in notes): the whitespace theory samples 10 of 25 code points (drive it from the list in RIVA-15); length() counts code points vs HasMaxLength UTF-16 units, so RIVA-6 should pick one rule; the TEXT checks assume the converter's canonical format, so future seeds must use it; re-activating a cancelled duplicate start raises UNIQUE 2067, which RIVA-9 should expect.
<!-- SECTION:FINAL_SUMMARY:END -->

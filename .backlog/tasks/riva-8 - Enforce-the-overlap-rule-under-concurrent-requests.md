---
id: RIVA-8
title: Enforce the overlap rule under concurrent requests
status: Done
assignee:
  - '@jordanbrauer'
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T03:55:00Z'
labels:
  - backend
  - tests
milestone: m-1
dependencies:
  - RIVA-7
priority: high
ordinal: 8000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Two requests arriving together must not both survive a check-then-insert race; that is the assessment's headline scenario and the one place where a naive implementation passes every other test. The mechanism is settled: perform the overlap check and the insert inside one BeginTransaction(IsolationLevel.Serializable), which Microsoft.Data.Sqlite implements as BEGIN IMMEDIATE, and let the losing request resolve to a 409. Rejected after measurement: a single-statement INSERT ... WHERE NOT EXISTS guard (equally correct but bypasses EF and needs a second query for conflict details), an in-process keyed lock (correct only within one process), and deferred transactions (verified to raise SQLITE_BUSY_SNAPSHOT under contention). Build on these verified facts: PRAGMA busy_timeout is always 0 on Microsoft.Data.Sqlite connections and the Default Timeout keyword maps to CommandTimeout instead, so per-connection PRAGMAs need a connection interceptor; a blocked writer waits out the timeout and then throws SQLiteException with SqliteErrorCode 5. Production analogue: a PostgreSQL EXCLUDE constraint over a tstzrange, or SELECT ... FOR UPDATE on the room row.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 Two overlapping create requests issued concurrently MUST yield exactly one 201 and one 409.
- [x] #2 Exactly one active booking row MUST exist for that interval once the concurrent pair completes.
- [x] #3 Concurrent requests MUST NOT surface database busy or constraint failures as 500 responses.
- [x] #4 The losing request MUST receive a conflict response, whichever order the two requests are processed in.
- [x] #5 An integration test MUST issue both requests in parallel over HTTP and assert the status codes and the persisted row count.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Add src/Riva.Api/Data/SqliteBusyTimeoutInterceptor.cs: a DbConnectionInterceptor that runs PRAGMA busy_timeout on every connection the application opens (sync and async). Resolve the value in DatabaseConfiguration from Database:BusyTimeoutMilliseconds, default 5000, with invalid/negative falling back to the default, and register it on the DbContext options in Program.cs. Without it a blocked writer throws SQLITE_BUSY (code 5) immediately, because Microsoft.Data.Sqlite opens every connection with busy_timeout=0 and Default Timeout only maps to CommandTimeout. (AC3)
2. In BookingsController.Create, keep validation and the room lookup outside the lock, then run the overlap check and the INSERT inside one BeginTransactionAsync(IsolationLevel.Serializable) - Microsoft.Data.Sqlite implements that as BEGIN IMMEDIATE, so the check reads under the write lock and no second check-then-insert window exists. Commit only after SaveChanges; a blocking row rolls back and returns the existing 409 body. (AC1, AC2, AC4)
3. Map a surviving SQLITE_BUSY/SQLITE_LOCKED (5/6, thrown directly by BEGIN IMMEDIATE or wrapped in DbUpdateException by SaveChanges) to 503 ProblemDetails with code database_busy and Retry-After, never a 500. No constraint-violation catch: serialising check and insert is what removes that path, and catching it would hide a bug. (AC3)
4. tests/Riva.Api.Tests/Controllers/ConcurrentBookingEndpointTests.cs (new class, own RivaApiFixture): Barrier-released pairs of POSTs over HTTP, repeated across many slots, asserting exactly one 201 and one 409 plus exactly one stored row (AC1, AC2, AC5); the same for two different overlapping interval shapes so the winner - and therefore the loser - varies, asserting the loser body is booking_conflict (AC4); a 16-way burst asserting every status is 201 or 409 and one row survives (AC3); a request whose BEGIN IMMEDIATE is blocked by an externally held write lock waits and still answers 201, which only passes because the interceptor set a busy timeout (AC3); and a request that outlasts a deliberately short busy timeout answers 503 database_busy with no row, not a 500 (AC3).
5. Add a RivaApiFixture factory that hosts the same database with extra configuration overrides, so the short-timeout case needs no production test seam.
6. Verify: dotnet build (0 warnings), dotnet test, dotnet format --verify-no-changes --no-restore, web typecheck/test/format:check/build; repeat the parallel class to argue non-flakiness; mutation-check the transaction isolation, the interceptor and the busy catch; independent review; finalize; one commit.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Precondition verified after RIVA-1: a bare Data Source connection runs with journal_mode=delete and busy_timeout=0 (foreign_keys is ON by default). BEGIN IMMEDIATE only serialises as intended under WAL with a busy wait, so this ticket must add a connection interceptor or equivalent for journal_mode=WAL and busy_timeout, or document why the mechanism holds without it. Verified with a scratch Microsoft.Data.Sqlite 10.0.15 connection.

Implementation progress (base commit 0bca375).

What changed:
- src/Riva.Api/Data/SqliteBusyTimeoutInterceptor.cs (new): a DbConnectionInterceptor that runs `PRAGMA busy_timeout = N` on every connection the application opens (sync and async), because the setting is per connection and neither the connection string nor SqliteDbContextOptionsBuilder can carry it. Value comes from Database:BusyTimeoutMilliseconds.
- src/Riva.Api/Data/DatabaseConfiguration.cs: BusyTimeoutMillisecondsKey, DefaultBusyTimeoutMilliseconds (5000) and ResolveBusyTimeoutMilliseconds — missing, unparsable or negative falls back to the default; 0 is honoured because it is SQLite's own default (no wait).
- src/Riva.Api/Program.cs: registers the interceptor on the DbContext options.
- src/Riva.Api/Controllers/BookingsController.cs: Create keeps validation and the room lookup outside the lock (an unknown room is still 404 room_not_found without a write transaction), then runs the overlap check and the INSERT inside one BeginTransactionAsync(IsolationLevel.Serializable), committing only after SaveChangesAsync. The 409 path returns with the transaction disposed (rolled back). A surviving SQLITE_BUSY/SQLITE_LOCKED (5 or 6, thrown directly by BEGIN IMMEDIATE or wrapped in DbUpdateException by an insert) is mapped to 503 ProblemDetails (application/problem+json) with code `database_busy` and Retry-After: 1 instead of a 500. No constraint-violation catch: holding the write lock across check and insert is what removes that path, and catching it would hide a bug.
- tests/Riva.Api.Tests/Controllers/ConcurrentBookingEndpointTests.cs (new, 8 tests) on the per-class fixture: barrier-released pairs over HTTP repeated over 8 slots/day per case (identical intervals; and three overlapping shapes including an equal start instant), each asserting exactly [201, 409], exactly one active row for that room+day, and that the 409 names the created booking's id; a 16-way burst asserting 1x201 + 15x409 and one row; a create issued while another connection holds BEGIN IMMEDIATE, asserting the request is still in flight after 400 ms (so it queued) and then 201 + one row; a request whose wait expires, asserting 503 + code + Retry-After and no row; and a read-back of PRAGMA busy_timeout from a connection the application itself opened (250 when configured).
- tests/Riva.Api.Tests/RivaApiFixture.cs: extracted CreateApplication(settings) so a test can host the same database file with extra configuration overrides; CreateClient() and the constructor use it.
- tests/Riva.Api.Tests/Data/DatabaseConfigurationTests.cs: six cases for ResolveBusyTimeoutMilliseconds (missing, 2500, 0, -1, "soon", "").

Measured facts that correct the ticket premise (recorded rather than glossed):
- On Microsoft.Data.Sqlite 10.0.15 on this host, a blocked BEGIN IMMEDIATE on a connection with busy_timeout=0 does NOT throw immediately: SqliteCommand retries SQLITE_BUSY until the command timeout and then throws SqliteErrorCode 5 — measured 30.05 s with the default 30 s command timeout. With busy_timeout=150 ms and command timeout 1 s it threw after ~1.1 s; with busy_timeout=5000 ms and command timeout 1 s it threw after ~5.1 s, i.e. a SQLite-level wait is not interrupted by the driver's deadline. So the wait is bounded by max(busy_timeout, command timeout) and the busy timeout is the per-attempt wait inside SQLite. The ACs are unaffected (a racing loser waits milliseconds and answers 409), but the ticket's "throws immediately" premise is not what this version does.
- EF Core's BeginTransactionAsync(IsolationLevel) — and the parameterless default — starts BEGIN IMMEDIATE in this version; only the SqliteConnection overload with `deferred: true` opts into a deferred transaction. Verified directly: with a transaction open on one connection, Serializable, ReadCommitted and Unspecified all held the write lock (a second connection's BEGIN IMMEDIATE failed with code 5). So mutating Serializable to ReadCommitted changes nothing (the enum value is deliberate documentation of intent); mutating it to `deferred: true` is the meaningful mutation.
- Consequence, documented not hidden: the interceptor is not what makes a losing request wait (the driver's retry loop would also wait). It makes SQLite perform the wait inside the lock attempt instead of the driver's sleep-and-retry loop, and it is the only per-connection way to configure that, which is what this ticket asked for. The 503 test lowers both timeouts, because the default pair would sit out the 30 s command timeout.
- Residual risk to weigh: an external writer holding the lock can keep a create request waiting up to the connection's command timeout (30 s default) before the 503. That bounds latency, not correctness; tightening it means lowering the command timeout, which this ticket deliberately did not change (no AC asks for it).

Evidence (final tree):
- dotnet build Riva.slnx: 0 warnings / 0 errors. dotnet test Riva.slnx: 135 passed (121 pre-existing + 14 new). dotnet format Riva.slnx --verify-no-changes --no-restore: clean. Web: typecheck clean, 2 vitest passed, `biome ci` clean, npm run build green. No *.db in the repository after the suite or the smoke.
- Repetition for the racing tests: the concurrency class run 10 times in a row (plus 3 more after the final edit): 8/8 passed every time; each run issues 24 barrier-released pairs plus a 16-way burst, i.e. ~40 racing requests per run.
- Orderings: logging the winner of the (10:00-11:00 vs 10:30-11:30) pair over its 8 attempts showed both requests winning — winners at 10:00 and at 10:30 across attempts — so the loser received the conflict whichever request the scheduler processed first (AC4). The assertion itself is the invariant, not the observed distribution, so it cannot flake.
- Mutations (each restored afterwards, controller byte-identical to the committed version):
  * deferred transaction (`BeginTransaction(IsolationLevel.Serializable, deferred: true)`): 5 of 8 concurrency tests fail — pairs come back [201, 503] (SQLITE_BUSY_SNAPSHOT surfaced by the busy mapping) and the burst has 8 conflicts instead of 15. Proves the requests really overlap and that serialising the check with the insert is what turns the race into 201+409.
  * no transaction at all: 5 of 8 fail — overlapping different intervals both return 201 (two rows), identical/equal-start pairs return [201, 500] from the partial unique index. That is exactly the pre-ticket bug.
  * interceptor registration removed: 1 of 8 fails (the PRAGMA read-back); the rest still pass, consistent with the measured driver retry loop.
  * busy catch removed (`when (... && false)`): the expired-wait test fails with Expected ServiceUnavailable / Actual InternalServerError.
- Live Kestrel smoke (throwaway DB at /tmp, ConnectionStrings__Bookings override, deleted afterwards): two simultaneous curl POSTs for room 1 2026-12-01T10:00-11:00 returned 409 and 201, the 409 body named the stored booking (id 1, Room A, 10:00Z-11:00Z), and sqlite3 showed exactly one row; 12 simultaneous POSTs for one room-2 slot returned 1x201 and 11x409 with exactly one row.

Independent review (two rounds, a fresh general-purpose subagent each round, base commit 0bca375; never self-reviewed).

Round 1 (verdict GO, 5/5 ACs PASS, 0 blocking findings). It re-ran every gate itself (build 0 warnings, 135/135 passed, dotnet format clean, web typecheck/2 vitest/biome ci/build), ran the concurrency class 8 times (8/8 each), mutation-tested the implementation (deferred transaction 5/8 fail with [201,503] pairs and 8/15 burst conflicts; no transaction 5/8 fail with [201,201] and [201,500]; interceptor removed 1/8 fails on the PRAGMA read-back; busy catch removed 1/8 fails 500-vs-503; Serializable->ReadCommitted 8/8 pass, confirming that enum change is not a meaningful mutation on this provider), and drove its own live Kestrel smoke (10 concurrent pairs all 201+409, both winners observed, sqlite3 one active row per pair and one after a 12-way burst), then confirmed the working tree was restored byte-for-byte and no *.db artifacts remained.

Two non-blocking observations were fixed rather than carried, so round 2 reviewed a fixed tree:
1. The expired-wait test now sets Pooling=false on its second host's connection string, so that host leaves no pooled handle behind for the fixture's file deletion (a Windows teardown hazard). Pooled behaviour stays covered by the fixture's own client.
2. Program.cs now records why journal_mode needs nothing here (EF Core creates and migrates the file in WAL; the fixture refuses to run otherwise), which is the "or document why the mechanism holds without it" half of the ticket's RIVA-1 precondition note.

Round 2 (verdict GO, no blocking findings): verified both fixes are the only changes, that Pooling=false weakens nothing (same assertions; the pooled path is still exercised elsewhere) and that the WAL statement is accurate, then re-ran the gates (build 0 warnings, 135/135, dotnet format clean) and the concurrency class 4 more times (8/8 each).

Deliberately not changed after the reviews (so the committed diff is the reviewed diff):
- The busy timeout is pinned by the PRAGMA read-back test alone; Microsoft.Data.Sqlite's own retry loop also makes a blocked request wait, so removing the interceptor does not fail the racing tests. Recorded above, not hidden.
- The room lookup and the GET paths sit outside the busy catch; WAL readers never take the write lock, so that is unreachable in practice.
- Migrate() on a pre-existing non-WAL file would not switch journal mode; the fixture guard covers the test path and this ticket does not own deployment concerns.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
The overlap rule now survives simultaneous requests: creation serialises its check and its insert, so a racing pair always resolves to one 201 and one 409, and a busy database answers 503 instead of 500.

Changed:
- `src/Riva.Api/Controllers/BookingsController.cs` — POST /api/bookings keeps validation and the room lookup outside the lock (an unknown room is still 404 `room_not_found` without a write transaction), then runs the overlap check and the INSERT inside one `BeginTransactionAsync(IsolationLevel.Serializable)` and commits only after `SaveChangesAsync`; the 409 path returns with the transaction disposed, i.e. rolled back. A surviving `SQLITE_BUSY`/`SQLITE_LOCKED` (5/6, thrown directly by `BEGIN IMMEDIATE` or wrapped in `DbUpdateException`) is mapped to 503 `ProblemDetails` (`application/problem+json`) with code `database_busy` and `Retry-After: 1` instead of a 500. No constraint-violation catch: holding the write lock across check and insert is what removes that path.
- `src/Riva.Api/Data/SqliteBusyTimeoutInterceptor.cs` (new), `Data/DatabaseConfiguration.cs`, `Program.cs` — every connection the application opens runs `PRAGMA busy_timeout`, resolved from `Database:BusyTimeoutMilliseconds` (default 5000; missing, unparsable or negative falls back, 0 honoured). It has to be a `DbConnectionInterceptor`: the setting is per connection and neither the connection string nor `SqliteDbContextOptionsBuilder` carries it. `journal_mode` needs nothing here — EF Core creates and migrates the file in WAL, and the fixture refuses to run otherwise.
- `tests/Riva.Api.Tests/Controllers/ConcurrentBookingEndpointTests.cs` (new, 8 tests) — two POSTs released together through a `Barrier` and sent over HTTP, repeated across 8 slots per case (identical intervals plus three overlapping shapes including an equal start instant), each asserting sorted `[201, 409]`, exactly one active row for that room and day, and a 409 body naming the booking that was created; a 16-way burst asserting 1×201 + 15×409 and one row; a create issued while another connection holds `BEGIN IMMEDIATE` that is still in flight after 400 ms and then creates; a request whose wait expires, asserting 503 `database_busy` + `Retry-After` and no row; and a read-back of `PRAGMA busy_timeout` from a connection the application itself opened.
- `tests/Riva.Api.Tests/RivaApiFixture.cs` + `Data/DatabaseConfigurationTests.cs` — `CreateApplication(settings)` hosts the same database file with extra configuration overrides (the constructor and `CreateClient` reuse it), plus six cases for the timeout resolver.

Why: the assessment's headline rule is that active bookings must never overlap even when both requests arrive together, and RIVA-7's sequential check leaves exactly that window open.

Verification (final tree): `dotnet build Riva.slnx` 0 warnings / 0 errors; `dotnet test Riva.slnx` 135 passed (121 pre-existing + 14 new); `dotnet format Riva.slnx --verify-no-changes --no-restore` clean; web typecheck clean, 2 vitest passed, `biome ci` clean, `npm run build` green; no `*.db` in the repository. The concurrency class was run 13 times, 8/8 every run (~40 racing requests per run). Mutations (each restored): deferred transaction fails 5/8 — pairs come back `[201, 503]` and the burst has 8 conflicts instead of 15; no transaction fails 5/8 — two 201s or `[201, 500]`; interceptor removed fails the PRAGMA read-back; busy catch removed turns the expired wait into a 500. Live Kestrel smoke: two simultaneous curl POSTs returned 409 + 201 with exactly one row (the 409 naming it), and 12 simultaneous POSTs for one slot returned 1×201 + 11×409 with one row. Reviewer: two rounds, 5/5 ACs PASS, GO, 0 blocking findings.

Risks/follow-ups: an external writer holding SQLite's write lock can keep a create waiting up to the connection's command timeout (30 s default) before the 503 — a latency bound, not a correctness one; tightening it means lowering the command timeout, which no AC asks for. Measured on Microsoft.Data.Sqlite 10.0.15, a blocked `BEGIN IMMEDIATE` with `busy_timeout=0` does not throw immediately (the driver retries for the command timeout, ~30 s), so the interceptor tunes the wait inside SQLite rather than being the only thing that makes a loser wait; that is why the busy timeout is pinned by the PRAGMA read-back test rather than by the racing tests.
<!-- SECTION:FINAL_SUMMARY:END -->

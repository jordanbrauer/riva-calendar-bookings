---
id: RIVA-4
title: Give integration tests an isolated migrated database
status: Done
assignee:
  - '@jordanbrauer'
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T02:52:00Z'
labels:
  - tests
  - backend
milestone: m-0
dependencies:
  - RIVA-3
ordinal: 4000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Concurrency and constraint behaviour is invisible with an in-memory provider, and a shared file makes test classes interfere with each other's row counts. A real temp-file database migrated with the production migrations keeps assertions honest while staying isolated. Verified constraints on the design: distinct xUnit test classes run in parallel by default, and the solution's pooled connections keep -wal and -shm files alive until SqliteConnection.ClearAllPools is called, so disposal must clear pools before deleting the files.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 Each integration test class MUST run against its own temp-file SQLite database created from the real migrations.
- [x] #2 Tests MUST be able to assert on persisted rows through a DbContext scoped to that same database.
- [x] #3 Disposing the fixture MUST delete the database file and its -wal and -shm sidecars.
- [x] #4 Running the suite MUST NOT create or modify the development database.
- [x] #5 The fixture MUST verify its connection runs with journal_mode=wal and foreign keys enabled.
- [x] #6 No test MUST depend on execution order or on data written by another test.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Verify the premises before designing: confirm what EF Core 10.0.15 leaves behind for a migrated file (journal_mode, busy_timeout, sidecars) and that Microsoft.Data.Sqlite still opens connections with foreign_keys=on.
2. Add tests/Riva.Api.Tests/RivaApiFixture.cs: a per-class fixture that owns a temp directory + database file, hosts the real Program through WebApplicationFactory with only ConnectionStrings:Bookings overridden to that file (so the production startup migration creates and seeds it), exposes HttpClient plus DbContexts over the same file, verifies journal_mode=wal and foreign_keys=1 on start, and on dispose clears SqliteConnection pools before deleting the database file and its -wal/-shm sidecars (AC1, AC2, AC3, AC5).
3. Remove the temporary RIVA-3 seam: delete TestApplicationFactory, DatabaseConfiguration.ApplyMigrationsOnStartup + its key, the appsettings Database section, and the startup flag in Program.cs so startup always migrates. Point HealthEndpointTests at the fixture and rewrite DatabaseConfigurationTests so no test builds a host without overriding the connection string (AC4).
4. Fold InitialCreateMigrationTests into the fixture: fixture self-tests (fresh host migrates a nonexistent file, distinct file per fixture, disposal deletes db + sidecars, WAL/foreign_keys), plus a fixture-based MigratedDatabaseTests keeping the RIVA-3 coverage (three seeded rooms/no bookings, re-applying migrations does not duplicate, generated script and sqlite_master carry the checks/indexes) (AC1, AC3, AC5).
5. Move BookingDbContextTests and BookingConstraintsTests off :memory:/EnsureCreated onto the fixture, delete both ExecuteDelete() workarounds, and make them order-independent inside the shared class database: unique room names per test, assertions scoped to the rows the test created, and counts scoped to its own room (AC2, AC6).
6. Correct the README Database section that documents the removed flag.
7. Verify: dotnet build (0 warnings), dotnet test, dotnet format --verify-no-changes --no-restore, web typecheck/test/format:check/build; no *.db anywhere after the suite; live dotnet run smoke of a fresh file and a restart; per-class and single-test filtered runs to prove order independence.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Gap identified after RIVA-1: Microsoft.Data.Sqlite opens every connection with journal_mode=delete and busy_timeout=0; only foreign_keys defaults to ON. Nothing currently sets WAL for the application, so this fixture must set journal_mode=WAL (and a busy timeout) on its own connections and assert them, and the application's connection needs the same setting before RIVA-8 can rely on it.

Note from RIVA-3 (implementation): startup migrations now exist, gated behind the configuration key `Database:ApplyMigrationsOnStartup` (default true, shipped true in appsettings.json). That key is a TEMPORARY seam so the WebApplicationFactory-based tests do not migrate: `tests/Riva.Api.Tests/TestApplicationFactory.cs` sets it to false and HealthEndpointTests/DatabaseConfigurationTests use that factory. This ticket should remove the seam once the isolated migrated fixture exists — delete the config key, `DatabaseConfiguration.ApplyMigrationsOnStartup`, the appsettings entry and `TestApplicationFactory`, and point those test classes at the fixture. Related observations to fold in: (1) `tests/Riva.Api.Tests/Data/InitialCreateMigrationTests.cs` already spins the real Program against per-test temp-file databases (only ConnectionStrings:Bookings overridden, migrations left on), which the fixture should absorb and replace; (2) the WAL half of the gap above looks stale on EF Core 10.0.15 — a database created by `dotnet ef database update` or by `dotnet run` reports PRAGMA journal_mode = "wal" (with -wal/-shm sidecars), i.e. the SQLite provider switches the file to WAL when it creates it, so AC5 may already hold for a migrated file; PRAGMA busy_timeout is still 0, so that half stands. Verify both before designing AC5.

Two more items from RIVA-3's review rounds: when the fixture replaces `EnsureCreated`, delete the `context.Rooms.ExecuteDelete();` lines in `BookingDbContextTests` and `BookingConstraintsTests` (they exist only because `HasData` seeds the three rooms into those in-memory databases). Also note that `Database.Migrate()` creates a `__EFMigrationsLock` table at runtime, so a migrated database contains it in `sqlite_master` even though no migration SQL creates it — any byte-for-byte schema comparison has to tolerate that.

Implementation progress (base commit 400628d).

What changed:
- tests/Riva.Api.Tests/RivaApiFixture.cs (new): per-class fixture. Owns $TMPDIR/riva-api-tests/{guid}/bookings.db, hosts the real Program through WebApplicationFactory with only ConnectionStrings:Bookings overridden to that file (pooling left on), so the production startup migration creates + seeds it. InitializeAsync starts the host, requires the file to exist, and throws unless PRAGMA journal_mode=wal and PRAGMA foreign_keys=1. DisposeAsync shuts the host down, SqliteConnection.ClearAllPools(), deletes the db plus -wal/-shm, then removes the directory non-recursively so a missed file fails teardown instead of vanishing. Exposes CreateClient(), Services, CreateDbContext(), ConnectionString, DatabasePath, ReadConnectionSettingsAsync().
- Seam removed: tests/Riva.Api.Tests/TestApplicationFactory.cs deleted; DatabaseConfiguration.ApplyMigrationsOnStartup/ApplyMigrationsOnStartupKey deleted; the Database section is gone from appsettings.json; Program.cs now always Migrate()s at startup (comment no longer mentions a test opt-out). HealthEndpointTests uses the fixture; DatabaseConfigurationTests is now pure (shipped appsettings.json read from AppContext.BaseDirectory + resolver cases) because any host a test builds must override the connection string.
- InitialCreateMigrationTests deleted, folded into: RivaApiFixtureTests (fresh fixture creates+migrates a nonexistent file with the InitialCreate history row, exactly the three seeded rooms and zero bookings; the application's DI DbContext resolves the fixture connection string; two fixtures own distinct files; disposal deletes db + -wal + -shm; WAL + foreign_keys) and Data/MigratedDatabaseTests (HasData seed/no booking seed from IDesignTimeModel; re-applying Migrate() twice leaves one row per seeded room and one history row; generated script; migrated sqlite_master, tolerating __EFMigrationsLock).
- BookingDbContextTests/BookingConstraintsTests moved off :memory:/EnsureCreated onto the fixture; both ExecuteDelete() workarounds deleted; each test creates a uniquely named room and scopes its assertions/counts to that room (the migration already provides Room A/B/C), so the class-shared database stays order-independent. The 'foreign key enforcement is on' field test moved to the AC5 fixture test.
- README: removed the sentence documenting the deleted ApplyMigrationsOnStartup flag; Test section now states each class runs against its own temp-file database.

Premises verified before designing: a database migrated by `dotnet ef database update` reports PRAGMA journal_mode=wal and busy_timeout=0 (busy_timeout remains RIVA-8's); the three rooms are seeded. So AC5 needs verification, not a WAL switch, and nothing here touches the application's own connection settings.

Evidence so far:
- dotnet build Riva.slnx 0 warnings/0 errors; dotnet test Riva.slnx 46 passed; dotnet format --verify-no-changes --no-restore clean; web typecheck, npm test (2), npm run build, npm run format:check green.
- No *.db anywhere after a suite run; no $TMPDIR/riva-api-tests leftovers (disposal ran).
- Mutation: removing the fixture's connection-string override fails 42/46 and creates a riva.db in the test output directory -> AC4's mechanism is load-bearing. Removing database.Migrate() from Program fails every fixture-backed test (InitializeAsync reports the missing file) -> AC1 bites. Removing the explicit db/-wal/-shm deletion fails teardown with 'Directory not empty' -> AC3 bites.
- Known platform limit: removing SqliteConnection.ClearAllPools() still passes on this macOS host (POSIX unlinks open files); it is what makes the delete correct where an open handle blocks deletion. Recorded rather than faked.
- Order independence: every test class passes filtered on its own; two single tests pass alone; the parallel full run is green. No test asserts on the whole Rooms/Bookings table except a fixture-fresh database.
- Live smoke after the seam removal: fresh `dotnet run` created src/Riva.Api/riva.db, health 200 {"status":"ok"}, three rooms, 0 bookings, journal_mode=wal; restart logged 'Applied 0 pending database migration(s)' and still three rooms/one history row; file deleted afterwards. This is the one RIVA-3 check no longer in the suite (restart), see notes.

Correction after the round-2 review (supersedes three statements in the progress note above; the code is described by this block, not by the stale lines):
- Disposal clears only THIS fixture's pool: `SqliteConnection.ClearPool(new SqliteConnection(ConnectionString))`, not `ClearAllPools()`. ClearAllPools is process-wide and the fixture classes run in parallel, so wiping every pool could checkpoint another class's -wal/-shm away mid-test.
- The suite is 47 tests: the restart coverage is back as `MigratedDatabaseTests.Restarting_the_application_does_not_duplicate_the_seeded_rooms`, which starts a second `WebApplicationFactory<Program>` over the same file (`CreateApplicationOver`). RIVA-3's restart check is therefore still in the suite, not only in the live smoke, and the connection-string-override mutation now fails 43/47.
- Removing only the -wal/-shm entries is not detectable on this host: the pool clear closes the handles and SQLite unlinks both sidecars itself. What is load-bearing is the pool clear plus the explicit deletions of db/-wal/-shm; the non-recursive `Directory.Delete` turns any leftover file into a teardown failure. Verified: removing the whole deletion loop fails everything with 'Directory not empty'; reverting to ClearAllPools, or dropping pool clearing entirely, stays green here (POSIX unlinks open files) and is what keeps disposal correct where an open handle blocks deletion.

Review record (two rounds, a fresh general-purpose subagent each round, base commit 400628d):
- Round 1: 6/6 ACs PASS, 0 blocking findings, GO. Two observations were fixed rather than carried: the process-wide ClearAllPools race (now scoped) and the dropped restart test (now restored). It also confirmed the seam is gone repo-wide (no ApplyMigrationsOnStartup/TestApplicationFactory hits) and mutation-tested the suite (Migrate() removal 42/46 fail, override removal, sidecar-deletion removal, WAL-guard flip, constant room names 7 failures).
- Round 2 (on the fixed tree): 6/6 ACs PASS, GO, no blocking code findings; its single blocking finding was that these notes still described the pre-fix code, corrected here. It independently re-ran every gate (47/47 three times plus once from a wiped tests bin/obj), proved the restored restart test bites (mutating startup seeding to insert a room fails the second host with UNIQUE constraint failed: Rooms.Name), proved the scoped ClearPool leaves another connection string's sidecars alone in an out-of-band probe, and confirmed no *.db file appears in the repository.

Non-blocking observations carried forward unchanged (the commit is exactly the reviewed diff):
- `MigratedDatabaseTests.CreateApplicationOver` duplicates the connection-string override; if it drifts from the fixture, AC4 would regress silently. Asserting that the restarted host's DbContext resolves the fixture's connection string would close that path.
- The restart test asserts the whole Rooms table equals the three seeded rows; true while no test in that class inserts rooms. Scoping to the seeded names would future-proof it.
- The empty parent directory $TMPDIR/riva-api-tests is left behind by design; deleting it would race across parallel classes, and a failed InitializeAsync can leave one empty per-class directory behind.
- The restart test runs a second Migrate() against a WAL file while the first host is alive; with busy_timeout=0 (deliberately RIVA-8's problem) a concurrent writer could make that startup throw SQLITE_BUSY. Nothing writes at that moment.
- `DatabaseConfigurationTests` reads appsettings.json from AppContext.BaseDirectory and relies on the API project's content copy reaching the test output (verified from a wiped bin/obj; a missing copy fails loudly).
- AGENTS.md still says no DbContext or domain model exists yet; that staleness predates RIVA-1..3 and is out of this ticket's scope.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Every integration test class now runs against its own migrated temp-file SQLite database, which is what later tickets need to make concurrency and constraint assertions honest.

Changed:
- tests/Riva.Api.Tests/RivaApiFixture.cs (new) — per-class fixture owning $TMPDIR/riva-api-tests/{guid}/bookings.db. It hosts the real Program through WebApplicationFactory with only ConnectionStrings:Bookings overridden to that file (pooling left on), so the production startup migration creates and seeds it; InitializeAsync requires the file and throws unless journal_mode=wal and foreign_keys=1; DisposeAsync shuts the host down, clears this fixture's pool, deletes the db plus -wal/-shm and then removes the directory non-recursively so a missed file fails teardown. Exposes CreateClient, Services, CreateDbContext, ConnectionString, DatabasePath and ReadConnectionSettingsAsync.
- src/Riva.Api/Program.cs, Data/DatabaseConfiguration.cs, appsettings.json — the temporary RIVA-3 seam is gone: startup always applies migrations, ApplyMigrationsOnStartup/its key and the shipped Database section were deleted.
- tests/Riva.Api.Tests/TestApplicationFactory.cs deleted; HealthEndpointTests uses the fixture; DatabaseConfigurationTests is now pure (shipped appsettings.json plus the resolver cases) because any host a test builds has to override the connection string.
- InitialCreateMigrationTests deleted and folded into RivaApiFixtureTests (fresh fixture migrates a nonexistent file with the InitialCreate history row, three seeded rooms, zero bookings; the application's DI DbContext resolves the fixture connection string; two fixtures own distinct files; disposal deletes db + -wal + -shm; WAL/foreign keys) and Data/MigratedDatabaseTests (HasData seed from IDesignTimeModel, re-applying migrations and a second application start do not duplicate the rooms, generated script and migrated sqlite_master carry the checks/indexes).
- BookingDbContextTests/BookingConstraintsTests moved off :memory:/EnsureCreated onto the fixture, both ExecuteDelete() workarounds deleted, and every test now uses a uniquely named room with assertions and counts scoped to what it created, so the class-shared database is order-independent.
- README.md — dropped the sentence documenting the deleted flag and recorded that each class runs against its own throwaway database.

Why: an in-memory or shared-file database hides constraint and concurrency behaviour, and a shared file lets test classes corrupt each other's row counts. Migrated per-class files keep the assertions about the real schema while staying isolated.

Verification (base commit 400628d): dotnet build Riva.slnx 0 warnings/0 errors; dotnet test Riva.slnx 47 passed (repeated, and once from a wiped tests bin/obj); dotnet format Riva.slnx --verify-no-changes --no-restore clean; web npm run typecheck clean, npm test 2 passed, npm run format:check clean, npm run build green. No *.db anywhere in the repository after the suite and no temp leftovers. Order independence: every class passes filtered on its own, single tests pass alone, and the parallel full run is green. Mutations: removing the connection-string override fails 43/47 and creates a riva.db (AC4 bites), removing database.Migrate() fails every fixture-backed test (AC1 bites), removing the file deletions fails teardown with "Directory not empty", flipping the WAL guard's expectation fails the AC5 test, constant room names fail 7 AC6 tests, and making startup seeding non-idempotent fails the restored restart test. Live smoke after the seam removal: fresh dotnet run created src/Riva.Api/riva.db with three rooms, zero bookings and journal_mode=wal (/api/health 200), a restart logged "Applied 0 pending database migration(s)" and still left three rooms with one history row, then the file was deleted. WAL premise re-verified: EF Core 10.0.15 creates the migrated file in WAL mode; busy_timeout remains 0 and is left to RIVA-8.

Review: two fresh-subagent rounds. Round 1: 6/6 ACs PASS, 0 blocking, GO; it suggested scoping the pool clear and restoring the restart test, both done. Round 2 on the fixed tree: 6/6 ACs PASS, GO, no blocking code findings (its one blocking finding was stale wording in these ticket notes, corrected). Both rounds ran every gate and mutation-tested the suite independently.

Risks/follow-ups: nothing in the suite guards against the fixture's connection-string override and the restart test's copy drifting apart (an assertion on the restarted host's DbContext would); the empty $TMPDIR/riva-api-tests parent is left behind by design; a second startup migrates a WAL file while the first host is alive, which busy_timeout=0 (RIVA-8) makes theoretically racy if a writer were active.
<!-- SECTION:FINAL_SUMMARY:END -->

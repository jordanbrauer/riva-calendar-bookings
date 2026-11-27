---
id: RIVA-4
title: Give integration tests an isolated migrated database
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T02:33:00Z'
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
- [ ] #1 Each integration test class MUST run against its own temp-file SQLite database created from the real migrations.
- [ ] #2 Tests MUST be able to assert on persisted rows through a DbContext scoped to that same database.
- [ ] #3 Disposing the fixture MUST delete the database file and its -wal and -shm sidecars.
- [ ] #4 Running the suite MUST NOT create or modify the development database.
- [ ] #5 The fixture MUST verify its connection runs with journal_mode=wal and foreign keys enabled.
- [ ] #6 No test MUST depend on execution order or on data written by another test.
<!-- AC:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Gap identified after RIVA-1: Microsoft.Data.Sqlite opens every connection with journal_mode=delete and busy_timeout=0; only foreign_keys defaults to ON. Nothing currently sets WAL for the application, so this fixture must set journal_mode=WAL (and a busy timeout) on its own connections and assert them, and the application's connection needs the same setting before RIVA-8 can rely on it.

Note from RIVA-3 (implementation): startup migrations now exist, gated behind the configuration key `Database:ApplyMigrationsOnStartup` (default true, shipped true in appsettings.json). That key is a TEMPORARY seam so the WebApplicationFactory-based tests do not migrate: `tests/Riva.Api.Tests/TestApplicationFactory.cs` sets it to false and HealthEndpointTests/DatabaseConfigurationTests use that factory. This ticket should remove the seam once the isolated migrated fixture exists — delete the config key, `DatabaseConfiguration.ApplyMigrationsOnStartup`, the appsettings entry and `TestApplicationFactory`, and point those test classes at the fixture. Related observations to fold in: (1) `tests/Riva.Api.Tests/Data/InitialCreateMigrationTests.cs` already spins the real Program against per-test temp-file databases (only ConnectionStrings:Bookings overridden, migrations left on), which the fixture should absorb and replace; (2) the WAL half of the gap above looks stale on EF Core 10.0.15 — a database created by `dotnet ef database update` or by `dotnet run` reports PRAGMA journal_mode = "wal" (with -wal/-shm sidecars), i.e. the SQLite provider switches the file to WAL when it creates it, so AC5 may already hold for a migrated file; PRAGMA busy_timeout is still 0, so that half stands. Verify both before designing AC5.

Two more items from RIVA-3's review rounds: when the fixture replaces `EnsureCreated`, delete the `context.Rooms.ExecuteDelete();` lines in `BookingDbContextTests` and `BookingConstraintsTests` (they exist only because `HasData` seeds the three rooms into those in-memory databases). Also note that `Database.Migrate()` creates a `__EFMigrationsLock` table at runtime, so a migrated database contains it in `sqlite_master` even though no migration SQL creates it — any byte-for-byte schema comparison has to tolerate that.
<!-- SECTION:NOTES:END -->

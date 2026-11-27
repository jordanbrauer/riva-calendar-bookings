---
id: RIVA-3
title: Add the InitialCreate migration and seed three rooms
status: Done
assignee:
  - '@jordanbrauer'
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T02:33:00Z'
labels:
  - database
milestone: m-0
dependencies:
  - RIVA-2
ordinal: 3000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The app must start against an empty database with no manual steps, and reviewers need the three rooms to exist without calling an admin endpoint. Migrations, not EnsureCreated, are the schema source of truth so the constraint work is reproducible in tests.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 The InitialCreate migration MUST apply cleanly to a nonexistent database and MUST be applied automatically when the application starts.
- [x] #2 Exactly three rooms named Room A, Room B and Room C MUST exist after startup, seeded through HasData with stable identities.
- [x] #3 Restarting the application or reapplying migrations MUST NOT duplicate rooms.
- [x] #4 No demo bookings MUST be seeded; only the rooms are sample data.
- [x] #5 The generated migration SQL MUST contain the check constraints and indexes defined by the schema.
- [x] #6 The README MUST describe the seeded rooms and MUST note that applying migrations at startup is a deliberate single-instance tradeoff.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Declare the sample data where EF Core expects it: HasData for exactly three Room rows with explicit, stable identities (Id 1..3, "Room A"/"Room B"/"Room C") in src/Riva.Api/Data/BookingDbContext.cs. No Booking seed data (AC2, AC4). Because EnsureCreated emits HasData too, the two model-level test classes (BookingDbContextTests, BookingConstraintsTests) start from an empty Rooms table in their constructors so their existing row-count assertions stay meaningful.
2. Apply migrations at startup (AC1): DatabaseConfiguration.ApplyMigrationsOnStartup(IConfiguration) reading Database:ApplyMigrationsOnStartup with a default of true, an appsettings.json entry documenting it, and BookingDbContext.Database.Migrate() in Program.cs behind that flag. The flag is the temporary test seam demanded by the WebApplicationFactory-built real Program: without it dotnet test would create/seed a database file (and a stray /tmp db). Default stays true, so a normal dotnet run still migrates automatically. RIVA-4 replaces the seam with an isolated migrated fixture; recorded on RIVA-4.
3. Generate the migration: dotnet ef migrations add InitialCreate --project src/Riva.Api, then read the emitted Up/Down, the snapshot and the InsertData rows to confirm the RIVA-2 checks, the Rooms.Name unique index, the partial unique index IX_Bookings_RoomId_StartAt_Active and the ON DELETE RESTRICT foreign key are all present (AC5).
4. Keep the suite off every database file: an internal TestApplicationFactory that only turns startup migrations off, used by HealthEndpointTests and the two DatabaseConfigurationTests factories; unit tests for the resolver default-true/configured-false behaviour.
5. New tests/Riva.Api.Tests/Data/InitialCreateMigrationTests.cs over a temp-file database (fresh directory per test, pools cleared before delete): startup against a nonexistent file creates and migrates it and records one history row; exactly three rooms with Ids 1,2,3 and the expected names; GetSeedData proves the rooms come from HasData and that Booking has no seed data; a restart and a repeated Migrate() leave exactly three rooms and one history row; no bookings exist after startup; IMigrator.GenerateScript output contains the three check constraints, both unique indexes, the partial index filter and the InsertData rows; the migrated database sqlite_master carries the same checks/indexes/FK (AC1-AC5).
6. README: describe the three seeded rooms and state that applying migrations at startup is a deliberate single-instance tradeoff (with the flag to disable it) (AC6).
7. Verify: dotnet build, dotnet test, dotnet format --verify-no-changes, npm typecheck/test/build + format:check; dotnet ef database update on a throwaway file; dotnet run smoke that creates src/Riva.Api/riva.db seeded with three rooms, restart twice for no duplicates, then delete it; confirm dotnet test leaves no .db anywhere.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implementation (base commit fc60e8b).

What exists now:
- src/Riva.Api/Data/BookingDbContext.cs: `room.HasData(new Room { Id = 1, Name = "Room A" }, { Id = 2, "Room B" }, { Id = 3, "Room C" })`. HasData is the only seed mechanism, identities are explicit, and no Booking is seeded. Because the rows are part of the model, they are emitted as `migrationBuilder.InsertData` in InitialCreate, so they are applied exactly once per database and cannot duplicate.
- src/Riva.Api/Migrations/20261127022226_InitialCreate.cs (+ .Designer.cs, BookingDbContextModelSnapshot.cs): scaffolds Rooms/Bookings with the three RIVA-2 CHECK constraints (including the 25-code-point whitespace trim), `FK_Bookings_Rooms_RoomId ... ON DELETE RESTRICT`, `CREATE UNIQUE INDEX "IX_Rooms_Name"`, `CREATE UNIQUE INDEX "IX_Bookings_RoomId_StartAt_Active" ... WHERE "CancelledAt" IS NULL`, and the three room INSERTs. `dotnet ef migrations has-pending-model-changes` reports no drift. The generated file was passed through `dotnet format` (file-scoped namespace, BOM, redundant `using System`) because RIVA-23's gate applies to checked-in sources; EF is unaffected.
- src/Riva.Api/Program.cs applies `Database.Migrate()` while starting, after `builder.Build()` and before the pipeline runs, logging the pending count ("Applied N pending database migration(s).").
- src/Riva.Api/Data/DatabaseConfiguration.cs + appsettings.json: `Database:ApplyMigrationsOnStartup` (default true, shipped true) resolved by `DatabaseConfiguration.ApplyMigrationsOnStartup`.
- tests/Riva.Api.Tests/Data/InitialCreateMigrationTests.cs: 8 facts over per-test temp-file databases (Pooling=false, pools cleared, directory deleted on dispose) that drive the real `WebApplicationFactory<Program>` with only ConnectionStrings:Bookings overridden, so the production startup path is what is under test.
- tests/Riva.Api.Tests/TestApplicationFactory.cs: the shared host for the pre-existing test classes, which only switches the startup migration off.
- README.md: new "## Database" section (seeded rooms with identities, no demo bookings, single-instance startup-migration tradeoff, the flag to disable it, where the file lands and that it is gitignored).

Key decisions:
1. Seed through HasData rather than a startup seeder, because AC3 (no duplicates) then falls out of migration bookkeeping instead of needing idempotency logic, and AC2's "stable identities" are literal (`Id` 1-3).
2. Startup migration is gated by `Database:ApplyMigrationsOnStartup` (default true). This is a TEMPORARY test seam, not a product feature: `WebApplicationFactory` builds the real `Program`, so an unguarded `Migrate()` would create and seed a database file (and the `/tmp/riva-override.db` of the connection-string override test) during `dotnet test`. `TestApplicationFactory` turns it off for the pre-existing classes; the new migration tests leave it on and use throwaway files, so AC1 is still proven through the real startup path. The seam and its removal are recorded on RIVA-4.
3. No `EF.IsDesignTime` guard was added: verified empirically that `dotnet ef migrations add/script/database update` stop at `builder.Build()` and never reach the migration block (no database file appeared during scaffolding or scripting).
4. The two `EnsureCreated`-based model/constraint fixtures now do `context.Rooms.ExecuteDelete()` after `EnsureCreated`, because HasData seeds rooms into them and their row-count assertions assume an empty table. Mutation-checked: removing those two lines fails 30 of the 33 model/constraint tests, so they are load-bearing, not cosmetic.

Evidence (all observed on the final tree):
- AC1: `dotnet ef database update --project src/Riva.Api --connection "Data Source=/tmp/riva-check.db"` on a nonexistent file -> `Done.`; the resulting file has Rooms/Bookings/__EFMigrationsHistory with one history row. Live `dotnet run --project src/Riva.Api` with no src/Riva.Api/riva.db: file created, log "Applied 1 pending database migration(s).", `/api/health` 200 `{"status":"ok"}`, `/` 200, `/assets/index.js` 200. Test `Startup_migrates_a_database_file_that_does_not_exist_yet`; mutation (delete the `Migrate()` block) fails 5 startup tests.
- AC2: `sqlite3 src/Riva.Api/riva.db "SELECT Id, Name FROM Rooms ORDER BY Id"` -> 1|Room A, 2|Room B, 3|Room C (exactly three rows). Tests `Startup_seeds_exactly_the_three_rooms_with_stable_identities` and `Rooms_come_from_HasData_and_no_booking_is_seeded` (the latter reads `IDesignTimeModel.GetSeedData()`); mutation (seed Id 1 -> 10 across model/migration/snapshot) fails 4 assertions.
- AC3: live restart -> log "No migrations were applied. The database is already up to date." + "Applied 0 pending database migration(s).", still 3 rooms and 1 history row; `dotnet ef database update` run twice on the same file -> same. Tests `Restarting_the_application_does_not_duplicate_rooms`, `Reapplying_migrations_does_not_duplicate_rooms`.
- AC4: `SELECT COUNT(*) FROM Bookings` -> 0 after startup; the generated script contains no `INSERT INTO "Bookings"`; `Booking.GetSeedData()` is empty (`Assert.Empty`). Test `Startup_seeds_no_bookings`.
- AC5: `dotnet ef migrations script --project src/Riva.Api` contains `CK_Bookings_EndAt_After_StartAt` ("EndAt" > "StartAt"), `CK_Bookings_BookerName_NotBlank` with the full Unicode White_Space char(...) list, `CK_Bookings_BookerName_MaxLength`, `FK_Bookings_Rooms_RoomId ... ON DELETE RESTRICT`, `CREATE UNIQUE INDEX "IX_Rooms_Name"`, and `CREATE UNIQUE INDEX "IX_Bookings_RoomId_StartAt_Active" ... WHERE "CancelledAt" IS NULL`. Tests `Generated_migration_script_contains_the_schema_constraints_and_indexes` (IMigrator.GenerateScript) and `Migrated_database_declares_the_checks_and_the_partial_unique_index` (sqlite_master of a migrated file).
- AC6: README "## Database" section: rooms table with identities, "No demo bookings are seeded", and the single-instance tradeoff paragraph (EF does take a migration lock, but a second instance or rolling deploy can still fail at boot rather than wait; run migrations separately or serialise; flag to disable).
- Development database safety: `find . -name "*.db*" -not -path "./node_modules/*"` is empty before and after `dotnet test`; `/tmp/riva-override.db` is never created; the dev db created by the smoke was deleted afterwards.
- Gates: `dotnet build Riva.slnx --no-incremental` 0 warnings / 0 errors; `dotnet test Riva.slnx` 50 passed (39 pre-existing + 8 migration + 3 configuration); `dotnet format Riva.slnx --verify-no-changes --no-restore` clean; `cd web && npm run typecheck` clean, `npm test` 2 passed, `npm run format:check` clean, `npm run build` green.

Review (two rounds, a fresh general-purpose subagent each round — the round-1 agent's id was not returned, so it could not be resumed):
- Round 1: 6/6 ACs PASS, 0 blocking findings. It independently dumped the generated script and migrated schema, ran `has-pending-model-changes`, ran a live start + restart smoke, and mutation-tested the suite (remove HasData -> 7 failures, remove Migrate() -> 5, appsettings flag false -> 5, seed Id mutation -> 4). It confirmed the test suite leaves the development database untouched.
- Round 2 (after the fixes below): 6/6 ACs PASS, 0 blocking findings, GO. It re-ran every gate independently, repeated the mutation that deleting `database.Migrate()` fails 5 startup tests, confirmed the two `ExecuteDelete()` lines are load-bearing (30 failures if removed), and verified no database file appears during `dotnet test`.
- Round-1 items fixed: the startup log no longer claims a total when nothing was applied (it now reports the pending count it just applied: 1 on first start, 0 on restart); the README sentence no longer claims the suite creates no database file at all (it says `dotnet test` never touches the development database); the seam and the WAL observation are recorded on RIVA-4.

Non-blocking observations carried forward (deliberately not changed, so the committed diff is exactly the reviewed diff):
- `InitialCreateMigrationTests.StartApplication` does not pin `Database:ApplyMigrationsOnStartup` to true, so a developer shell exporting `Database__ApplyMigrationsOnStartup=false` would fail the 5 startup-dependent tests (the same hazard RIVA-1 recorded for `ConnectionStrings__Bookings`).
- The temporary seam is production-visible configuration; RIVA-4 removes it along with `TestApplicationFactory`.
- `InitialCreateMigrationTests` deliberately overlaps RIVA-4's fixture scope (recorded on RIVA-4, which should absorb it).
- `Directory.Delete` removes each per-test directory but leaves the empty `$TMPDIR/riva-api-tests` parent behind (cosmetic; deleting a shared parent would race across parallel test classes).
- `Database.Migrate()` creates `__EFMigrationsLock` at runtime, so a migrated database contains a table that no migration SQL declares (recorded on RIVA-4 for any byte-for-byte schema comparison).
- Observed while researching RIVA-4's gap: EF Core 10.0.15 creates a database in WAL mode (`PRAGMA journal_mode` = wal with -wal/-shm sidecars) for both `dotnet ef database update` and `dotnet run`; `PRAGMA busy_timeout` stays 0. Recorded on RIVA-4 to verify before designing its AC5; nothing about WAL was changed here.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Created the schema source of truth (the InitialCreate migration), the three-room sample data, and the automatic startup migration the whole milestone depends on.

Changed:
- `src/Riva.Api/Data/BookingDbContext.cs` — `Room` seed data via HasData: exactly Room A/Room B/Room C with explicit, stable Ids 1-3; no booking seed.
- `src/Riva.Api/Migrations/` — InitialCreate (plus designer and model snapshot) generated from the RIVA-1/RIVA-2 model: Rooms with a unique `Name`, Bookings with `CK_Bookings_EndAt_After_StartAt`, `CK_Bookings_BookerName_NotBlank` (25 Unicode White_Space code points), `CK_Bookings_BookerName_MaxLength`, the `IX_Bookings_RoomId_StartAt_Active` partial unique index and `ON DELETE RESTRICT`, and the three room INSERTs. `has-pending-model-changes` is clean.
- `src/Riva.Api/Program.cs`, `Data/DatabaseConfiguration.cs`, `appsettings.json` — startup applies pending migrations (`Database.Migrate()`), gated by `Database:ApplyMigrationsOnStartup` (default true), and logs how many it applied.
- `tests/Riva.Api.Tests/Data/InitialCreateMigrationTests.cs` — 8 facts driving the real `Program` against per-test temp-file databases: nonexistent file migrated with a history row, exactly three rooms with stable identities, seed proven through `IDesignTimeModel.GetSeedData()`, restart and repeated `Migrate()` not duplicating, no bookings, generated script carrying the checks/indexes/seed, and migrated `sqlite_master` matching.
- `tests/Riva.Api.Tests/TestApplicationFactory.cs` — shared test host that switches startup migrations off, used by HealthEndpointTests/DatabaseConfigurationTests so the suite never creates or migrates a database file. `DatabaseConfigurationTests` also gained three cases for the flag resolver.
- `tests/Riva.Api.Tests/Data/BookingDbContextTests.cs`, `BookingConstraintsTests.cs` — clear the HasData rooms after `EnsureCreated` so their existing row-count assertions stay honest (mutation-checked as load-bearing); doc comments updated for the post-RIVA-3 state.
- `README.md` — `## Database`: seeded rooms and identities, no demo bookings, no duplication on restart, and the deliberate single-instance startup-migration tradeoff with the flag to disable it.
- `.backlog` — RIVA-3 finalized; RIVA-4 received the handoff notes (remove the temporary seam, absorb the migration tests, delete the `ExecuteDelete()` workarounds, and re-verify its WAL premise, which EF Core 10.0.15 already satisfies on database creation).

Why: without a migration, the constraint work existed only in the EF model and every later endpoint and test blocked on a persisted schema. Migrations (not EnsureCreated) are the schema source of truth, and HasData makes the sample rooms reproducible and idempotent by construction.

Verification: `dotnet build Riva.slnx --no-incremental` 0 warnings/0 errors; `dotnet test Riva.slnx` 50 passed (39 pre-existing + 11 new); `dotnet format Riva.slnx --verify-no-changes --no-restore` clean; `npm run typecheck`, `npm test` (2 passed), `npm run format:check`, `npm run build` all green. Provider-level: `dotnet ef database update` on a nonexistent file applies cleanly and seeds exactly three rooms with zero bookings; the generated script contains every check constraint, both unique indexes (one partial) and the seed rows; live `dotnet run` created and seeded `src/Riva.Api/riva.db` with `/api/health` 200, a restart applied 0 migrations and left exactly three rooms, and the file was deleted afterwards. `dotnet test` creates no database file anywhere.

Review: two fresh-subagent rounds — round 1 6/6 ACs PASS/0 blocking; round 2 (after fixing the log message and a README imprecision and recording the seam on RIVA-4) 6/6 ACs PASS/0 blocking, GO, with mutation checks showing the startup, seed and dev-database-safety tests fail when the corresponding behaviour is removed.

Risks/follow-ups: the `Database:ApplyMigrationsOnStartup` flag is a temporary test seam that RIVA-4 must delete together with `TestApplicationFactory`; `InitialCreateMigrationTests` overlaps RIVA-4's fixture scope by design and should be absorbed; the startup tests do not pin the flag against an exported `Database__ApplyMigrationsOnStartup=false`; `Migrate()` adds `__EFMigrationsLock` at runtime, which any byte-for-byte schema comparison must tolerate.
<!-- SECTION:FINAL_SUMMARY:END -->

---
id: RIVA-1
title: Model rooms and bookings with EF Core
status: Done
assignee:
  - '@jordanbrauer'
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T01:45:00Z'
labels:
  - database
  - backend
milestone: m-0
dependencies: []
ordinal: 1000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Nothing durable exists yet: the API only exposes /api/health and appsettings has no connection string, so every later endpoint and test blocks on a persisted schema. The shape chosen here fixes how time, cancellation, and room relationships are represented for the rest of the project. Instants are stored as DateTime in the provider's TEXT format with a value converter that stamps DateTimeKind.Utc on materialisation, because SQLite returns Kind Unspecified and offset-bearing values are not lexically comparable across differing offsets.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 A Room entity MUST persist an identity and a unique display name.
- [x] #2 A Booking entity MUST persist its room reference, booker name, start, end, creation timestamp, and an optional cancellation timestamp.
- [x] #3 Start and end values MUST round-trip from SQLite as UTC and MUST NOT store local times or offsets.
- [x] #4 A booking MUST have a required foreign key to its room, and deleting a room that has bookings MUST NOT be permitted.
- [x] #5 The SQLite connection string MUST come from configuration and MUST default to a gitignored database file path.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Add domain entities: Room (identity + unique display name) and Booking (required room FK, BookerName, StartAt, EndAt, CreatedAt, nullable CancelledAt) in src/Riva.Api/Models.
2. Add UtcDateTimeConverter (DateTime -> SQLite TEXT, stamps DateTimeKind.Utc on materialisation and normalises non-UTC kinds on write) and BookingDbContext in src/Riva.Api/Data: unique index on Room.Name, required Room FK with DeleteBehavior.Restrict, 140-char booker name limit per RIVA-2.
3. Wire configuration: DatabaseConfiguration resolver (ConnectionStrings:Bookings, default "Data Source=riva.db" which .gitignore covers via *.db) and AddDbContext<BookingDbContext> with UseSqlite in Program.cs; add the connection string to appsettings.json.
4. Tests in tests/Riva.Api.Tests/Data/BookingDbContextTests.cs against SQLite (":memory:", EnsureCreated since migrations are RIVA-3): room identity persistence, unique room name rejection, full booking field round-trip, UTC round-trip for start/end/created/cancelled with raw TEXT asserted offset-free and local-kind input normalised, required FK rejection for unknown room, room delete blocked while bookings exist, room delete allowed when none, PRAGMA foreign_keys on.
5. Tests in tests/Riva.Api.Tests/Data/DatabaseConfigurationTests.cs: default Data Source comes from configuration (riva.db), configured override wins (WebApplicationFactory + in-memory config), missing config falls back to the gitignored default.
6. Verify: dotnet build Riva.slnx (0 warnings), dotnet test Riva.slnx, cd web && npm run typecheck && npm test, plus git check-ignore evidence for the default db path.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implemented the persisted model layer (base commit f9f5aa2).

What exists now:
- src/Riva.Api/Models/Room.cs, Booking.cs: identity PKs; Room.Name required and unique; Booking carries RoomId (required FK), BookerName (required, 140 chars per RIVA-2), StartAt, EndAt, CreatedAt (defaults to DateTime.UtcNow on construction) and nullable CancelledAt.
- src/Riva.Api/Data/UtcDateTimeConverter.cs + BookingDbContext.cs: DateTime is stored in SQLite TEXT form via a value converter applied pre-convention to both DateTime and DateTime? properties; it normalises Local/Unspecified to UTC on write and stamps DateTimeKind.Utc on materialisation. Room.Name has a unique index; Booking.Room is required with OnDelete(DeleteBehavior.Restrict); BookerName is limited to 140 so the RIVA-2 check constraint has a matching model declaration. No Room.Bookings collection navigation: the model stays minimal and queries go Booking -> Room, which also avoids navigation cycles for RIVA-5 serialisation.
- src/Riva.Api/Data/DatabaseConfiguration.cs + Program.cs + appsettings.json: AddDbContext<BookingDbContext> with UseSqlite on ConnectionStrings:Bookings; appsettings ships "Data Source=riva.db" and the resolver falls back to that same default when the setting is missing or blank. `git check-ignore -v src/Riva.Api/riva.db riva.db` reports .gitignore:89 *.db for both, and the app content root is src/Riva.Api, so the file lands there.
- No migration, no EnsureCreated at startup, no seed: those are RIVA-3, so starting the app still creates no database file.

Evidence (all from a clean run): dotnet build Riva.slnx 0 warnings; dotnet test Riva.slnx 16 passed (1 pre-existing health test, 10 BookingDbContextTests, 5 DatabaseConfigurationTests); web typecheck + 2 vitest + build green; live smoke on :5081 returned /api/health 200 {"status":"ok"}, / 200, /assets/index.js 200, and no *.db file was created.

Generated DDL from the model (evidence for AC1/AC4): Rooms(Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL) plus CREATE UNIQUE INDEX IX_Rooms_Name; Bookings.RoomId INTEGER NOT NULL with CONSTRAINT FK_Bookings_Rooms_RoomId FOREIGN KEY (RoomId) REFERENCES Rooms(Id) ON DELETE RESTRICT; every instant column TEXT NOT NULL except CancelledAt TEXT NULL.

Tests use SQLite ":memory:" with EnsureCreated because migrations arrive in RIVA-3; RIVA-4 replaces that with the migrated temp-file fixture. The delete-restrict and unknown-room tests assert DbUpdateException wrapping SqliteException with SQLITE_CONSTRAINT/FOREIGN KEY, so enforcement comes from the database rather than EF tracker bookkeeping.

Correction to the note above (raised by the independent review): a relative `Data Source=riva.db` is resolved by Microsoft.Data.Sqlite against the process working directory, not the ASP.NET content root. `dotnet run --project src/Riva.Api` sets the working directory to the project directory, so the file lands in src/Riva.Api in practice; running a published binary from elsewhere puts it there instead. Both locations are covered by .gitignore:89 *.db, and no file is created yet because nothing migrates at startup (RIVA-3).

Post-review hardening (round 2): the default-configuration test now asserts the shipped appsettings.json value is what configures ConnectionStrings:Bookings (previously only the fallback was exercised); CreatedAt.Kind is asserted Utc; the raw SQLite TEXT for CancelledAt is checked to be offset-free alongside StartAt/EndAt; the Local-kind test is renamed to Local_kind_is_normalised_to_utc_before_storage and the UtcDateTimeConverter doc comment records that DateTimeKind.Unspecified is treated as local time and that rejecting zone-less input belongs to the API layer (RIVA-6).

Independent review (two rounds, fresh general-purpose subagent each round, base commit f9f5aa2, no self-review):
- Round 1: 5/5 ACs PASS, 0 blocking findings. Reviewer independently dumped the model DDL, confirmed the value converter applies to the nullable CancelledAt property, confirmed the delete test hits SQLite's FOREIGN KEY error (no Room navigation, so EF issues a bare DELETE), and mutation-tested the suite: removing the converter/index/restrict makes the corresponding tests fail (Kind became Unspecified, Local input stored as wall clock, duplicate room name accepted, room delete cascaded its bookings).
- Round 2 (after hardening the default-configuration test, CreatedAt.Kind, CancelledAt raw TEXT, test rename, converter doc): 5/5 ACs PASS, 0 blocking findings, no regressions. Reviewer mutation-tested the new assertions (mutated appsettings value, identity read converter and identity write converter all fail the intended tests) and verified the relative-Data-Source/CWD correction against Microsoft.NET.Sdk.Web.ProjectSystem.targets.
- Gates observed by the reviewer: dotnet build 0 warnings / 0 errors, dotnet test 16 passed, web typecheck clean, web tests 2 passed; live run /api/health 200 with no *.db created.

Non-blocking observations carried forward (deliberately not changed after the review cap):
- Local_kind_is_normalised_to_utc_before_storage cannot distinguish local from UTC on a UTC host, so it only bites on a non-UTC developer machine (this host is America/Winnipeg). A UTC CI runner (RIVA-21) would weaken it; pinning a zone there would restore the signal.
- CancelledAt is only exercised with Kind Utc; the nullable property's Local/Unspecified path relies on the pre-convention converter (probe confirmed the converter is attached, low risk).
- CreatedAt's DateTime.UtcNow default is implied rather than asserted by a test.
- DatabaseConfigurationTests intentionally pins the shipped appsettings value, so a developer shell exporting ConnectionStrings__Bookings would fail that test.
- The read side of the converter stamps Utc unconditionally, so rows written by anything other than this converter would be mislabelled; the converter is the only writer, and RIVA-2/RIVA-3 should keep it that way.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Added the persisted model RIVA-1 needs and every later ticket builds on, with no schema migration, seeding or endpoints (those stay in RIVA-2/RIVA-3).

Changed:
- `src/Riva.Api/Models/Room.cs` – `Id` identity plus required, unique `Name`.
- `src/Riva.Api/Models/Booking.cs` – required `RoomId`/`Room`, `BookerName`, `StartAt`, `EndAt`, `CreatedAt` (UTC on construction) and nullable `CancelledAt`; cancellation keeps the row.
- `src/Riva.Api/Data/UtcDateTimeConverter.cs` – DateTime is stored as offset-free SQLite TEXT, non-UTC kinds are normalised to UTC on write, and materialised values are stamped `DateTimeKind.Utc`.
- `src/Riva.Api/Data/BookingDbContext.cs` – pre-convention converter for `DateTime`/`DateTime?`, unique index on `Rooms.Name`, required `Bookings.RoomId` FK with `OnDelete(DeleteBehavior.Restrict)`, 140-char booker name limit matching RIVA-2.
- `src/Riva.Api/Data/DatabaseConfiguration.cs`, `Program.cs`, `appsettings.json` – `AddDbContext<BookingDbContext>` with `UseSqlite` on `ConnectionStrings:Bookings`, defaulting to `Data Source=riva.db` (covered by `.gitignore`'s `*.db`). No migrate/EnsureCreated at startup, so running the app still creates no database file.
- Tests: `tests/Riva.Api.Tests/Data/BookingDbContextTests.cs` (SQLite `:memory:` + `EnsureCreated` until RIVA-4's migrated fixture) covering room identity/uniqueness, full booking round-trip, UTC round-trip with raw TEXT asserted offset-free, local-kind normalisation, nullable cancellation, unknown-room FK rejection, delete-restrict both ways and `PRAGMA foreign_keys`; `tests/Riva.Api.Tests/Data/DatabaseConfigurationTests.cs` covering the appsettings default, a configuration override winning, and missing/blank fallback.

Verification: `dotnet build Riva.slnx` 0 warnings/0 errors, `dotnet test Riva.slnx` 16 passed (1 pre-existing health, 10 model, 5 configuration), `web npm run typecheck` clean, `web npm test` 2 passed, `web npm run build` green, live `dotnet run` smoke returned /api/health 200, / 200, /assets/index.js 200 and created no `*.db`.

Review: two independent subagent rounds, each 5/5 ACs PASS with 0 blocking findings (round 2 mutation-tested the new assertions).

Risks/follow-ups: the local-kind test is timezone-sensitive (only bites on a non-UTC host, so pin a zone when RIVA-21 adds CI); `CancelledAt` Local/Unspecified input and `CreatedAt`'s default are untested (low risk, converter verified attached); the converter must stay the only writer of these columns so the read side's unconditional UTC stamp stays truthful.
<!-- SECTION:FINAL_SUMMARY:END -->

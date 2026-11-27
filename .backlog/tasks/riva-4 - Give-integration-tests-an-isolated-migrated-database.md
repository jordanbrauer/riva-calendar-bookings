---
id: RIVA-4
title: Give integration tests an isolated migrated database
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T01:48:00Z'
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
<!-- SECTION:NOTES:END -->

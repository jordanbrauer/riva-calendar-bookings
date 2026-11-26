---
id: RIVA-4
title: Give integration tests an isolated migrated database
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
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
Concurrency and constraint behaviour is invisible with an in-memory provider, and a shared file makes test classes interfere with each other's row counts. A real temp-file database migrated with the production migrations keeps assertions honest while staying isolated.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 Each integration test class MUST run against its own temp-file SQLite database created from the real migrations.
- [ ] #2 Tests MUST be able to assert on persisted rows through a DbContext scoped to that same database.
- [ ] #3 Disposing the fixture MUST delete the database file and its -wal and -shm sidecars.
- [ ] #4 Running the test suite MUST NOT create or modify the development database.
- [ ] #5 No test MUST depend on execution order or on data written by another test.
<!-- AC:END -->

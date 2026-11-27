---
id: RIVA-8
title: Enforce the overlap rule under concurrent requests
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T01:26:00Z'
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
- [ ] #1 Two overlapping create requests issued concurrently MUST yield exactly one 201 and one 409.
- [ ] #2 Exactly one active booking row MUST exist for that interval once the concurrent pair completes.
- [ ] #3 Concurrent requests MUST NOT surface database busy or constraint failures as 500 responses.
- [ ] #4 The losing request MUST receive a conflict response, whichever order the two requests are processed in.
- [ ] #5 An integration test MUST issue both requests in parallel over HTTP and assert the status codes and the persisted row count.
<!-- AC:END -->

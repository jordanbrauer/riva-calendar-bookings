---
id: RIVA-3
title: Add the InitialCreate migration and seed three rooms
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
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
- [ ] #1 The migration MUST apply cleanly to a nonexistent database and MUST be applied automatically when the application starts.
- [ ] #2 Exactly three rooms with stable identities and names MUST exist after startup.
- [ ] #3 Restarting the application or reapplying migrations MUST NOT duplicate rooms.
- [ ] #4 The generated migration SQL MUST contain the check constraints and indexes defined by the schema.
- [ ] #5 The seeded rooms MUST be listed as sample data in the repository documentation.
<!-- AC:END -->

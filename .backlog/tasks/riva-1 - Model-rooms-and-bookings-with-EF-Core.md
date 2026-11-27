---
id: RIVA-1
title: Model rooms and bookings with EF Core
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T01:26:00Z'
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
- [ ] #1 A Room entity MUST persist an identity and a unique display name.
- [ ] #2 A Booking entity MUST persist its room reference, booker name, start, end, creation timestamp, and an optional cancellation timestamp.
- [ ] #3 Start and end values MUST round-trip from SQLite as UTC and MUST NOT store local times or offsets.
- [ ] #4 A booking MUST have a required foreign key to its room, and deleting a room that has bookings MUST NOT be permitted.
- [ ] #5 The SQLite connection string MUST come from configuration and MUST default to a gitignored database file path.
<!-- AC:END -->

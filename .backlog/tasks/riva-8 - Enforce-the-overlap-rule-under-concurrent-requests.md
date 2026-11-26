---
id: RIVA-8
title: Enforce the overlap rule under concurrent requests
status: To Do
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-26T23:47:00Z'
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
Two requests arriving together must not both survive a check-then-insert race; that is the assessment's headline scenario, and the one place where a naive implementation passes every other test. The enforcement mechanism is an open design decision for whoever picks this up, to be recorded in the task plan and justified in the README tradeoff section.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 Two overlapping create requests issued concurrently MUST yield exactly one 201 and one 409.
- [ ] #2 Exactly one active booking row MUST exist for that interval once the concurrent pair completes.
- [ ] #3 Concurrent requests MUST NOT surface database busy or constraint failures as 500 responses.
- [ ] #4 The losing request MUST receive a conflict response, whichever order the two requests are processed in.
- [ ] #5 An integration test MUST issue both requests in parallel over HTTP and assert the status codes and the persisted row count.
<!-- AC:END -->

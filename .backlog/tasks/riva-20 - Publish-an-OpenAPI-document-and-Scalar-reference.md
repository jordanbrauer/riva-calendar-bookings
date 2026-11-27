---
id: RIVA-20
title: Publish an OpenAPI document and Scalar reference
status: To Do
assignee: []
created_date: '2026-11-27T00:55:00Z'
labels:
  - backend
  - tooling
milestone: m-1
dependencies:
  - RIVA-5
  - RIVA-6
  - RIVA-7
  - RIVA-9
ordinal: 20000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The API contract currently lives only in controller code and the README prose, so a reviewer reading the repository cannot see the shapes without running the app. .NET 10 can generate the document from the controllers themselves, which keeps the written contract honest instead of drifting.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 The app MUST serve a generated OpenAPI document at /openapi/v1.json, produced from the controllers rather than written by hand.
- [ ] #2 The document MUST include every endpoint with its query and path parameters, request body schema, and response schemas.
- [ ] #3 ProblemDetails and ValidationProblemDetails responses MUST be declared so the 400, 404 and 409 shapes appear in the document.
- [ ] #4 A browsable reference MUST be served at /scalar/v1 from a self-hosted package with no CDN dependency.
- [ ] #5 The solution MUST still build with zero warnings, including the XML documentation and CS1591 interaction.
- [ ] #6 Both URLs MUST work when the app is started with the documented run command.
<!-- AC:END -->

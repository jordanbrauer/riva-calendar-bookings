---
id: RIVA-23
title: Adopt Biome, .editorconfig, and dotnet format
status: To Do
assignee: []
created_date: '2026-11-27T00:55:00Z'
labels:
  - tooling
  - frontend
  - backend
milestone: m-0
dependencies: []
ordinal: 23000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Formatting is currently whatever each editor does, and the analyzer severity settings that CI would depend on are implicit. One formatter per language, configured once at the repository root, removes both problems before feature work adds more files to reformat.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 A root .editorconfig MUST define the C# style and whitespace rules and the explicit analyzer severities the CI gate relies on, including a documented suppression for ASP0027 so the partial Program class stays.
- [ ] #2 Biome MUST be configured at the repository root with experimental Vue support, Tailwind class sorting, and CSS Tailwind directives enabled, and MUST inherit the repository .gitignore.
- [ ] #3 The existing sources MUST be formatted once by the configured tools so the checks pass from a clean tree.
- [ ] #4 dotnet format Riva.slnx --verify-no-changes MUST pass, and Biome ci MUST pass when run from web/.
- [ ] #5 The full build and both test suites MUST still pass after formatting, proving no behaviour changed.
<!-- AC:END -->

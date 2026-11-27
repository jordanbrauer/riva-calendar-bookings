---
id: RIVA-23
title: Adopt Biome, .editorconfig, and dotnet format
status: Done
assignee: []
created_date: '2026-11-27T00:55:00Z'
updated_date: '2026-11-27T02:18:00Z'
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
- [x] #1 A root .editorconfig MUST define the C# style and whitespace rules and the explicit analyzer severities the CI gate relies on, including a documented suppression for ASP0027 so the partial Program class stays.
- [x] #2 Biome MUST be configured at the repository root with experimental Vue support, Tailwind class sorting, and CSS Tailwind directives enabled, and MUST inherit the repository .gitignore.
- [x] #3 The existing sources MUST be formatted once by the configured tools so the checks pass from a clean tree.
- [x] #4 dotnet format Riva.slnx --verify-no-changes MUST pass, and Biome ci MUST pass when run from web/.
- [x] #5 The full build and both test suites MUST still pass after formatting, proving no behaviour changed.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Add root `.editorconfig` with charset/whitespace rules, the C# style rules, and explicit analyzer severities for the CI gate, including a commented `dotnet_diagnostic.ASP0027.severity = none` so the `public partial class Program` WebApplicationFactory hook stays.
2. Add root `biome.json`: git VCS + `useIgnoreFile` (inherits the repository .gitignore), `web/**` scope so Razor/.cshtml and `web/public` assets are never touched, `html.experimentalFullSupportEnabled` + `html.formatter.enabled` for Vue SFCs, `css.parser.tailwindDirectives`, and `lint/nursery/useTailwindSortedClasses` at error severity for Tailwind class order; pin `@biomejs/biome` 2.6.9 exactly as a `web/` devDependency.
3. Normalize the existing sources once: `dotnet format Riva.slnx` and `npx biome check --write .` (plus `--unsafe` for the Tailwind class sort fix), then read the whole diff and confirm it is formatting only.
4. Verify: `dotnet build Riva.slnx` (0 warnings), `dotnet test Riva.slnx`, `cd web && npm run typecheck && npm test && npm run build`, `dotnet format Riva.slnx --verify-no-changes --no-restore`, `cd web && npm run format:check`; plus a live smoke of `/`, `/api/health`, `/assets/index.js`, `/assets/index.css`. (Not `--severity info`: default-suggestion rules such as IDE0042/IDE0300/CA1861 are deliberately below the gate, so that form fails by design.)
5. Document the two gates in AGENTS.md/CONTRIBUTING, then independent review, finalization, one commit.
6. (Correction) The `lint` npm script from step 2 was dropped: `biome check .` would duplicate `format:check`, and the gate CI needs is `biome ci .`. `format` fixes and `format:check` verifies, which covers the ticket.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implemented. Root `.editorconfig` (charset/whitespace baseline, C# style rules, explicit analyzer severities: ASP0027=none with a comment, CA1707=none, CA1861=suggestion, IDE0005=warning, naming rules) and root `biome.json` (`root: true`, `vcs.useIgnoreFile` with `clientKind: git`, `files.includes` scoped to `web/**` minus `web/public/**` and `web/package-lock.json`, `html.experimentalFullSupportEnabled` + `html.formatter.enabled`, `css.parser.tailwindDirectives`, `lint.nursery.useTailwindSortedClasses`, javascript formatter matched to the existing single-quote/no-semicolon style so the first pass did not rewrite every line). `@biomejs/biome` 2.6.9 pinned exactly as a `web/` devDependency with `npm run format` (`biome check --write --unsafe .`) and `npm run format:check` (`biome ci .`). AGENTS.md and CONTRIBUTING.md document both gates and where the rationale lives.

Formatting pass was small and formatting-only: `dotnet format` removed one unused using (`Microsoft.AspNetCore.Hosting` in DatabaseConfigurationTests.cs); Biome reformatted `web/index.html`, `web/tsconfig.json`, and one long `:class` directive in `web/src/App.vue`. Evidence: `dotnet build` 0 warnings; `dotnet test` 39 passed; `npm run typecheck` clean; vitest 2 passed; `npm run build` ok; `dotnet format Riva.slnx --verify-no-changes --no-restore` exit 0; `npm run format:check` exit 0; live smoke `/` 200, `/api/health` 200 `{"status":"ok"}`, `/assets/index.js` 200, `/assets/index.css` 200.

Review round 1 blocking finding fixed. `lint/nursery/useTailwindSortedClasses` had been set to "on", which Biome 2.6.9 resolves to `info` severity, so `biome ci` reported unsorted classes as "Found 1 info" and still exited 0 while the docs claimed enforcement. It is now "error": an unsorted probe SFC makes `biome ci` exit 1 with "Found 1 error", the clean tree exits 0, and `npm run format` still autofixes the order under `--unsafe`. Related: `biome.json` is strict JSON in Biome 2.6.9 (comments only parse in a `biome.jsonc`), so the rationale for the javascript formatter style, the severity choice, and the `web/public/**` exclusion lives in CONTRIBUTING.md/AGENTS.md instead of inline.

Review round 2 finding fixed. CONTRIBUTING over-claimed that the gate fails on any lint finding; Biome's `recommended` preset emits warnings, which `biome ci` reports without failing. The docs now say the gate fails on formatting, import-order, Tailwind class-order, and lint errors, and that lint warnings are advisory. Also corrected: `css.parser.tailwindDirectives` is needed for `@theme`/`@apply` (not for the plain `@import "tailwindcss"` line), the `.editorconfig` header no longer claims nothing in it applies to `web/` (the `[*]` baseline does), and `@biomejs/biome` is pinned exactly to 2.6.9 to match the `$schema` URL in biome.json.

.gitignore inheritance evidence, recorded with a file type Biome actually scans: `web/._probe.json` (ignored only by the root .gitignore's `._*` rule; `git check-ignore` reports `.gitignore:30`) is skipped by `biome ci`, while an identical `web/control-probe.json` is flagged and fails the run. An earlier `web/probe.db` probe was inconclusive because `.db` is not a Biome-supported extension.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Adopted one formatter per stack, configured at the repository root, plus the analyzer severities the future CI gate depends on.

**Changed**
- New root `.editorconfig`: charset/line-ending/indent baseline, C# whitespace and style rules, naming hints, and explicit analyzer severities. `dotnet_diagnostic.ASP0027.severity = none` carries a comment explaining that `public partial class Program` is the `WebApplicationFactory<Program>` hook and stays; `IDE0005` is a warning so unused usings fail the gate; `CA1861`/`CA1707` are pinned below it with reasons.
- New root `biome.json`: `root: true`, git VCS with `useIgnoreFile` (inherits the repository `.gitignore`), `files.includes` scoped to `web/**` (minus `web/public/**` and the npm-managed lockfile) so Biome never parses Razor or static assets, `html.experimentalFullSupportEnabled` + `html.formatter.enabled` for Vue SFCs, `css.parser.tailwindDirectives`, and `lint/nursery/useTailwindSortedClasses` raised from the default `info` to `error` so unsorted classes fail the gate instead of being mentioned. The javascript formatter is set to the style the sources already used (single quotes, no semicolons, trailing commas, 100 columns).
- `web/package.json`: `@biomejs/biome` 2.6.9 pinned exactly as a devDependency plus `format` (`biome check --write --unsafe .`) and `format:check` (`biome ci .`); lockfile updated (formatter/linter tooling only, no runtime dependency changes).
- One-time formatting pass: one unused `using` removed from `tests/Riva.Api.Tests/Data/DatabaseConfigurationTests.cs`, `web/index.html`, `web/tsconfig.json`, and one long `:class` directive in `web/src/App.vue` reformatted. No behaviour changes.
- `AGENTS.md` and `CONTRIBUTING.md` document the two gates, the ASP0027 suppression, the `error` severity and `--unsafe` autofix requirement, and why the Biome rationale lives in the docs (`biome.json` is strict JSON).

**Verification**
- `dotnet build Riva.slnx`: 0 warnings, 0 errors (TreatWarningsAsErrors).
- `dotnet test Riva.slnx`: 39 passed, 0 failed.
- `cd web && npm run typecheck && npm test && npm run build`: clean, 2 tests passed, production build emitted to `wwwroot`.
- Gates: `dotnet format Riva.slnx --verify-no-changes --no-restore` exit 0; `cd web && npm run format:check` (`biome ci .`) exit 0 over 11 files.
- Live smoke: `/` 200, `/api/health` 200 `{"status":"ok"}`, `/assets/index.js` 200, `/assets/index.css` 200.
- Rule effectiveness probed, not assumed: unsorted Tailwind classes now fail `biome ci` (exit 1) and are fixed by `npm run format`; a `.vue` `<template>` is reformatted; `@theme` fails to parse with `tailwindDirectives` off; a file ignored only by the root `.gitignore` (`._*`) is skipped while an identical non-ignored file is flagged; injecting an unused using or bad indentation makes `dotnet format --verify-no-changes` exit 2.

**Risks / follow-ups**
- The gate runs at `dotnet format`'s default severity, so suggestion-level diagnostics (IDE0042, IDE0300, IDE0290, CA1861) stay advisory by design; `--severity info` is not clean and must not be used by RIVA-21.
- `biome ci` fails on lint errors but only reports lint warnings (Biome's `recommended` preset emits warnings); RIVA-21 should run the documented commands as written.
- Two review rounds were run; round 2's single blocking finding (over-claiming lint enforcement in CONTRIBUTING) was fixed with the reviewer's own suggested wording and re-verified by the gates, without a third review round because of the two-round cap.
<!-- SECTION:FINAL_SUMMARY:END -->

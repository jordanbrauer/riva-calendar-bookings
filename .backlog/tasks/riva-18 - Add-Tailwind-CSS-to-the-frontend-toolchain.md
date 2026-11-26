---
id: RIVA-18
title: Add Tailwind CSS to the frontend toolchain
status: Done
assignee: []
created_date: '2026-11-26T23:51:00Z'
updated_date: '2026-11-26T23:52:00Z'
labels:
  - frontend
  - tooling
milestone: m-2
dependencies: []
type: chore
ordinal: 18000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Styling decisions were being made ad hoc with hand-written CSS in web/src/style.css, so every later UI task would invent its own spacing, colour, and type scale. A utility-first library gives the booking screens one shared visual vocabulary and a documented convention, instead of a bespoke design system maintained by hand.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 The Tailwind Vite plugin MUST be registered in web/vite.config.ts so the production build emits utility CSS generated from the Vue templates.
- [x] #2 A single Tailwind entry stylesheet MUST replace the hand-written component CSS and MUST be imported exactly once from web/src/main.ts.
- [x] #3 The existing shell MUST be expressed with Tailwind utility classes and MUST NOT depend on bespoke stylesheet rules.
- [x] #4 Type checking, the frontend test suite, and the production build MUST pass unchanged after the migration.
- [x] #5 AGENTS.md and CONTRIBUTING.md MUST record the styling rule so later UI work follows it.
- [x] #6 Styles MUST be produced in both serving paths: the Vite dev server and the built assets served by Razor.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Install tailwindcss and @tailwindcss/vite as dev dependencies (v4, CSS-first config).
2. Register the tailwindcss() plugin alongside vue() in web/vite.config.ts.
3. Replace the hand-written rules in web/src/style.css with the single Tailwind import.
4. Re-express App.vue with utility classes, keeping the existing api-status test hook and copy.
5. Verify typecheck, tests, and build; confirm generated CSS contains utilities.
6. Serve built assets through dotnet run and confirm /assets/index.css carries them.
7. Record the styling rule in AGENTS.md and CONTRIBUTING.md.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Installed tailwindcss 4.3.5 and @tailwindcss/vite 4.3.5 as dev dependencies (peer range covers Vite 8). Registered tailwindcss() next to vue() in web/vite.config.ts. web/src/style.css now contains only the Tailwind import, replacing the previous :root/body rules. App.vue re-expressed with utilities (max-w-3xl, min-h-screen, text-3xl, slate/emerald palette, dark: variants) while keeping the data-testid and copy the existing test asserts on.

Verification evidence: build emits assets/index.css at 7.70 kB (was 0.27 kB) containing the exact utilities used in the template plus generated dark-mode variants, which only happens when Tailwind scans them from source; Vite dev server served the transformed stylesheet (tailwindcss v4.3.5 header, min-h-screen present); the built asset served through Razor returned 200 with the same content at /assets/index.css on http://localhost:5080. dotnet build 0 warnings, xunit 1 passed, vue-tsc clean, Vitest 1 passed.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Added Tailwind CSS v4 to the frontend toolchain so later UI tasks share one styling vocabulary instead of hand-written CSS. The @tailwindcss/vite plugin is registered alongside the Vue plugin, web/src/style.css is now the single Tailwind entry point imported once from main.ts, and the existing shell was migrated to utility classes (including dark-mode variants). Styling conventions were documented in AGENTS.md and CONTRIBUTING.md, with README updated to mention the styling approach.

Verified on both serving paths: Vite dev server serves the compiled stylesheet, and the built asset served by Razor returns the utilities at /assets/index.css. dotnet build (0 warnings), dotnet test (1 passed), vue-tsc typecheck, npm test (1 passed), and npm run build all pass.

Risk: Tailwind v4 is CSS-first, so there is no tailwind.config.js; theme extensions belong in the entry stylesheet via @theme. Utilities are only generated for literal class names present in source, which the docs now call out.
<!-- SECTION:FINAL_SUMMARY:END -->

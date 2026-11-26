---
id: RIVA-19
title: Add Heroicons for UI iconography
status: Done
assignee: []
created_date: '2026-11-26T23:58:00Z'
updated_date: '2026-11-26T23:58:00Z'
labels:
  - frontend
  - tooling
milestone: m-2
dependencies: []
type: chore
ordinal: 19000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Icons were the last gap in the UI toolkit: without a shared source, each screen would hand-roll inline SVG with drifting stroke widths and viewBox sizes. Heroicons is Tailwind Labs' set, inherits colour through currentColor so it composes with utility classes, and is imported per icon so the bundle only carries the glyphs actually used.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 Heroicons MUST be a runtime dependency of the web app and icons MUST be imported individually from a specific size and style path rather than through a full-set import.
- [x] #2 At least one icon MUST render in the running UI and MUST be sized and coloured with Tailwind utilities rather than bespoke CSS.
- [x] #3 The production bundle MUST NOT include icon components the application does not import.
- [x] #4 Type checking, the frontend test suite including a DOM assertion that the icon renders, and the production build MUST pass.
- [x] #5 AGENTS.md and CONTRIBUTING.md MUST record the icon convention: per-icon imports, size and colour utilities, and accessibility for decorative versus icon-only controls.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Install @heroicons/vue as a runtime dependency.
2. Use two icons in the existing status shell (success vs unreachable) with Tailwind size/colour utilities.
3. Extend the component test with a DOM assertion that the icon renders.
4. Verify typecheck, tests, and build; confirm the bundle omits unimported icons.
5. Document the icon convention in AGENTS.md and CONTRIBUTING.md.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Installed @heroicons/vue 2.2.0 as a runtime dependency (peer supports vue >= 3; project is on 3.5). Imported CheckCircleIcon and ExclamationTriangleIcon from @heroicons/vue/24/outline for the health status line in App.vue, sized with size-5 and coloured with text-emerald-600/text-amber-600 plus dark variants. Added a second component test asserting the rendered SVG has aria-hidden="true" and the size-5 utility.

Verification: typecheck clean, Vitest 2/2 passed, production build ok, dotnet build 0 warnings, xunit 1 passed, app serves / with 200 and the built bundle.

Tree-shaking: bundle went from 65.54 kB (64.12 kB before icons; 63.84 kB before Tailwind work) — i.e. +1.42 kB for two outline glyphs. Grepping the minified bundle for icon names is inconclusive because Vite drops them, so the size delta is the evidence; a full-set import would add hundreds of kB.

Docs: AGENTS.md and CONTRIBUTING.md now state the per-icon import rule, Tailwind sizing/colour, and the aria-hidden vs sr-only accessibility split.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Added Heroicons as the single icon source for the UI. Icons are imported per glyph from a specific style path, inherit colour via currentColor, and are sized/coloured with Tailwind utilities, so the bundle only carries the two glyphs in use. The placeholder status line now renders a check or warning icon with dark-mode variants, and the component test asserts the icon renders with its accessibility attribute and size utility. Conventions recorded in AGENTS.md and CONTRIBUTING.md.

Verified: vue-tsc clean, Vitest 2 passed, vite build 65.54 kB JS (+1.42 kB over the icon-free build), dotnet build 0 warnings, dotnet test 1 passed, app serves 200 and the built bundle.
<!-- SECTION:FINAL_SUMMARY:END -->

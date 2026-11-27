---
id: RIVA-25
title: Render one consistent colour scheme in light and dark preferences
status: Done
assignee: []
created_date: '2026-11-27T14:11:00Z'
updated_date: '2026-11-27T14:21:00Z'
labels:
  - frontend
milestone: m-3
dependencies:
  - RIVA-22
type: bug
ordinal: 25000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Found during the RIVA-17 manual walkthrough: with the OS in dark mode the page mixes both palettes. Every component carries dark: variants (13 in App.vue, 30 in BookingForm.vue, and so on), but the page-level scheme was never wired: the Razor body and the App root have no background, so dark panels float on a white page; the h1 darkens its text to near-white on that white page; and no color-scheme is declared anywhere, so native date/time/select controls are painted with the browser's light chrome while the CSS gives them dark backgrounds. The owner chose to support both schemes properly, following the system preference, rather than removing one palette.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 With a dark preference, the page background and every surface MUST render in the dark palette with no light page or panel visible behind them.
- [x] #2 With a light preference, the same UI MUST render entirely in the light palette with no dark surfaces visible.
- [x] #3 Native date, time and select controls MUST follow the effective scheme so their text and picker chrome stay legible against the control background.
- [x] #4 Headings, body text, form labels, field errors, conflict messages and notices MUST keep sufficient contrast in both schemes.
- [x] #5 A test MUST pin the scheme declaration and the page-level background so removing either fails the suite.
- [x] #6 The existing frontend tests MUST still pass and the API contract MUST NOT change.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Declare one scheme pair in the SPA entry stylesheet: web/src/style.css @layer base gains `:root { color-scheme: light dark }` so the document supports both palettes, the browser follows the OS preference (no toggle, no storage), and native date/time/select controls inherit a scheme matching the surface the utilities give them (AC3).
2. Paint the page background from the same entry stylesheet: `body { @apply bg-slate-50 text-slate-900 }` plus a `prefers-color-scheme: dark` block applying slate-950/slate-100. The Razor shell links this file in <head>, so the first paint already has the effective palette and a dark-preference browser never flashes a white page while Vue mounts (AC1, AC2). Rejected alternative: page-background utilities on _Layout.cshtml's <body>, because a build showed Tailwind only scans web/ (a class present only in the Razor layout emitted no CSS), so that placement needs an `@source` line and silently regresses without it - the same silent-no-CSS failure this ticket is about.
3. Audit every surface for a dark counterpart and every text/surface pair for contrast in both schemes, and fill what is missing: no surface lacked one, but the day picker's `hover:bg-slate-50` became invisible once the page itself turned slate-50, so it moves to `hover:bg-slate-100` (AC1, AC2, AC4).
4. Add web/src/scheme.test.ts: it imports ./style.css?inline and asserts on the CSS Tailwind compiles through the same Vite plugin the build uses - `color-scheme: light dark` on :root outside any preference query, a body rule with the light page background, the dark `prefers-color-scheme` body rule, and both palette variables defined in the theme layer. Removing or relocating either declaration fails the suite, and unlike a source snapshot it proves the utilities generate CSS. (`test.css = true` in vite.config.ts is what makes the import resolve to the compiled stylesheet.) (AC5)
5. Verify: dotnet build/test and the format gate, web typecheck/test/format:check/build, then inspect the generated src/Riva.Api/wwwroot/assets/index.css for the scheme declaration and both page-background rules, mutate the stylesheet to prove the new test fails, and smoke the running app (/, /api/health, /assets/index.css). Record that final visual confirmation in a browser belongs to the owner, since the repo has no browser automation (AC6 and the evidence for the rest).
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Diagnosis confirmed before changing anything: no color-scheme declaration existed anywhere in the repo, and the page had no background. Verified that a Tailwind class written only in the Razor shell emits no CSS: adding class="bg-teal-700" to _Layout.cshtml's body and running npm run build left the string absent from src/Riva.Api/wwwroot/assets/index.css, because the content scan is rooted at web/. That is why the page chrome went into web/src/style.css instead of the Razor body (the rejected alternative would need an @source line and regress silently without it), and it is also why App.vue needed no change: the <main> is transparent over the body, and a second background declaration in the Vue tree would only give the palette two places to drift apart.

Change: web/src/style.css gained one @layer base block with `:root { color-scheme: light dark }` (one palette pair, no toggle, no storage, the browser follows the OS preference - the same preference the components' `dark:` variants use) and the page background itself: `body { @apply bg-slate-50 text-slate-900 }` plus a `prefers-color-scheme: dark` block applying slate-950/slate-100. The Razor shell already links this file in <head>, so the first paint carries the effective palette and no white flash is shown before the SPA mounts. web/vite.config.ts sets test.css = true so a test can import the compiled entry stylesheet; nothing else in the test config changed.

Surface and contrast audit (AC1, AC2, AC4): every surface in the app already carried a dark counterpart - the panels, inputs, skeleton, notices, conflict/failure/success blocks, the day picker and the booking list (hover:bg-slate-100 with dark:hover:bg-slate-800, disabled text-slate-300 with dark:disabled:text-slate-600), so BookingList had no missing variant; a scripted scan of every bg-* class in the SFCs found only the scheme-independent brand submit button (bg-sky-600, identical in both schemes) without a `dark:` sibling. The missing piece was the page behind them. WCAG ratios computed from the Tailwind palette for every foreground/surface pair in both schemes: h1 17.06/18.41, page body text 7.24/7.87, form labels 10.35/12.02, input values 17.85/16.30, field errors 6.47/6.45, conflict heading 8.75/12.03 and body 6.84/10.39, notices 9.16-9.23 light and 11.16-11.81 dark, room empty hint 4.76/6.96, booking intervals 17.85/16.30 and bookers 7.58/6.96, today control 10.35/14.48, alert retry 9.07/8.15, cancel glyph on hover 5.91/5.29. All pass AA for normal text. Observed outside this ticket and not changed: the submit button label is white on sky-600, 4.10:1 in both schemes, which is under AA for 14px text; it is not one of the AC4 items and is not scheme-dependent, so it is left for the owner to decide on.

Test (AC5): web/src/scheme.test.ts imports ./style.css?inline, so it asserts the stylesheet Tailwind compiles through the same Vite plugin the build uses, including the utilities scanned out of the SFCs - not a source snapshot. Four assertions: the emitted CSS declares `color-scheme: light dark`; a body rule paints the light page background with --color-slate-50; a `prefers-color-scheme: dark` body rule paints the dark one with --color-slate-950; and the theme layer defines both palette variables, so the page cannot be painted with an undefined variable. Mutation proof, each restored afterwards: deleting the `:root` scheme block fails only "supports both schemes..."; deleting the dark media block fails only "paints the page background for the dark scheme"; deleting the light body rule fails only "paints the page background for the light scheme".

Evidence from the generated build (npm run build): src/Riva.Api/wwwroot/assets/index.css contains `color-scheme:light dark`, `body{background-color:var(--color-slate-50);color:var(--color-slate-900)}` and `@media (prefers-color-scheme:dark){body{background-color:var(--color-slate-950);color:var(--color-slate-100)}}`, and defines --color-slate-950. Live smoke against dotnet run on port 5080: GET / 200 with the shell, GET /api/health 200 {"status":"ok"}, GET /assets/index.css 200 (19110 bytes) carrying all three declarations. jsdom evaluates no media queries and the repo has no browser automation, so how the two palettes actually look is not provable here: final visual confirmation in a real browser belongs to the owner.

Review round 1 (fresh subagent, base 14b6a299): ACCEPT, AC1-AC6 with no blocking findings. It independently reproduced the Tailwind scan claim (a class added only to _Layout.cshtml emitted nothing), recomputed the contrast pairs from the oklch variables (headings 17.05/18.40, body 7.23/7.68, labels 10.34/12.02, field errors 6.42/6.17, conflict 8.77/12.03 and 6.88/10.37, notices 9.19-9.21 light and 11.14-11.82 dark - all AA), ran every gate, and re-ran the three-way mutation check. It marked AC3 UNVERIFIED for the browser half (the declaration is proven, the painted picker chrome is not executable here) and AC1/AC2/AC4 PASS on structure and computed contrast, which is the honest split.

Two non-blocking suggestions were adopted after the review: (1) the scheme assertion now requires `:root` and requires it to sit before the `prefers-color-scheme` block, so moving the declaration into the dark query fails the suite - verified by a fourth mutation, which fails only that test; (2) DayPicker's today button used `hover:bg-slate-50`, which is now exactly the page colour, so its hover state was invisible in light mode; it is `hover:bg-slate-100` (dark counterpart unchanged). Both deltas were re-verified by the full gate set and a live smoke after the change: 117 frontend tests, 179 backend tests, typecheck, biome, build, 0 warnings, format clean, GET / 200, /api/health 200, /assets/index.css 200 carrying the scheme declaration and both body rules.

Not adopted, recorded instead: the test compiles through Vitest's Vite instance rather than the built artifact, so the wwwroot inspection stays a manual gate (tests would otherwise need a build first); and `npm run dev` can still show one unstyled frame because web/index.html reaches the stylesheet only through main.ts - production is unaffected because the Razor shell links the CSS in <head>. Correction to the earlier note: the submit button is white on sky-600 at 4.02:1, and its hover state white on sky-500 is 2.71:1, both below AA for 14px text; pre-existing, scheme-independent, not an AC4 item, left for the owner.

Owner follow-up, not done here: final visual confirmation of both palettes in a real browser (the repo has no browser automation), and a decision on the submit button contrast.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Changed: web/src/style.css now owns the document-level colour scheme - one @layer base block declaring `:root { color-scheme: light dark }` and painting the page itself (`body` slate-50/slate-900, and slate-950/slate-100 under `prefers-color-scheme: dark`). web/vite.config.ts sets `test.css = true` so web/src/scheme.test.ts can import ./style.css?inline and assert on the CSS Tailwind actually compiles. web/src/components/DayPicker.vue moves the today button from `hover:bg-slate-50` to `hover:bg-slate-100`, because the new page background is slate-50 and the hover state had become invisible. Why: every component carried `dark:` variants but the page-level scheme was never wired, so in dark mode dark panels floated on a white page, the h1 was near-white on white, and without a `color-scheme` declaration native date/time/select chrome stayed light against the dark backgrounds the utilities gave them. The page background lives in the entry stylesheet rather than on the Razor <body> because Tailwind only scans web/ (a class written only in _Layout.cshtml emits no CSS), and because the shell links this file in <head>: the first paint already carries the effective palette, so no white flash precedes the SPA mount. App.vue needed no change - its <main> is transparent over the body, and a second background declaration would give the palette two places to drift apart. Verification: 179/179 backend tests, 0 build warnings, dotnet format clean; 117 frontend tests (4 new), typecheck, biome and build clean; the built src/Riva.Api/wwwroot/assets/index.css carries `color-scheme:light dark` and both body rules; a live run answers /, /api/health and /assets/index.css with the same declarations. The pinning test was mutation-checked four ways (scheme removed, scheme moved into the dark query, dark page rule removed, light page rule removed) and each fails only its own test. All contrast pairs the ticket names compute at or above AA in both schemes. Risks: no browser automation exists here, so how the palettes actually look - in particular the painted native picker chrome - still needs the owner's eyes. Observed, not changed: the submit button is white on sky-600 (4.02:1, hover white on sky-500 2.71:1), below AA for 14px text; it is scheme-independent and outside the AC4 list, so it is the owner's call.
<!-- SECTION:FINAL_SUMMARY:END -->

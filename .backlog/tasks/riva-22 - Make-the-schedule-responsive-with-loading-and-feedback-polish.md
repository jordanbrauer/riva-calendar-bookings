---
id: RIVA-22
title: Make the schedule responsive with loading and feedback polish
status: Done
assignee:
  - '@jorb'
created_date: '2026-11-27T00:55:00Z'
updated_date: '2026-11-27T06:50:00Z'
labels:
  - frontend
milestone: m-2
dependencies:
  - RIVA-14
ordinal: 22000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The functional UI is deliberately plain so the concurrency behaviour is the thing under review; this ticket is the follow-up that makes it feel finished. It is last on purpose: polish on top of a stable, tested interaction, never a substitute for it.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 The schedule MUST remain usable at narrow viewport widths with a single-column layout and MUST use a wider multi-column room layout on large screens.
- [x] #2 Requests in flight MUST show a loading treatment that is distinct from both the empty state and the error state.
- [x] #3 Create and cancel outcomes MUST be conveyed by an accessible transient message in addition to any inline text.
- [x] #4 Motion MUST respect prefers-reduced-motion.
- [x] #5 The existing frontend tests MUST still pass and the API contract MUST NOT change.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Responsive shell (AC1): widen `main` to `max-w-7xl` with `p-4 sm:p-6`, render rooms as `grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3`, keep rows/forms wrapping at narrow widths. Evidence: generated `assets/index.css` contains the grid and min-width media queries; Vitest asserts the rendered container classes.
2. Loading treatment (AC2): extract a first-load skeleton (`data-testid="schedule-loading"`, role=status, spinner + pulsing placeholder cards) that is distinct from `room-empty` and from the error alert; keep already-loaded rooms on screen with `aria-busy` plus a "Refreshing the schedule…" status; add `hasLoaded` to `useBookings` so the skeleton only covers the first load. Tests: App first-load, App refresh-in-flight, App cancel-in-flight (existing), BookingList spinner.
3. Transient accessible messages (AC3): new `useNotices` composable (ids, 8s lifetime, explicit dismiss, per-source clearing) + `NoticeStack.vue` (per-message role=status/role=alert, dismiss control with sr-only label); App renders it, BookingForm emits the created booking so App announces it, `useCancellation` pushes each cancel outcome into the same store so overlapping cancels keep both messages. Tests: `useNotices.test.ts` (fake timers for expiry, dismiss, sources), `useCancellation.test.ts` migrated to the notice list plus a two-overlapping-cancels case, App create/cancel/dismiss/day-change cases.
4. Feedback clearing on the next edit (nit): BookingForm clears field errors, conflict, failure and success on the next user edit (`@input`/`@change`); App clears notices when the day changes. Tests: BookingForm edit-clears case, App day-change case.
5. No "No rooms available" flash: BookingForm takes a `loading` prop and shows "Loading rooms…" until the first load settles. Test: BookingForm first-load placeholder.
6. Motion (AC4): all animation via `motion-safe:` utilities with `motion-reduce:` counterparts (spinner, skeleton pulse, transitioning dismiss control); verify the built CSS carries both `prefers-reduced-motion` blocks.
7. Contract untouched (AC5): no changes to `web/src/api.ts`, endpoints or response shapes; run `dotnet build/test`, `npm run typecheck`, `npm test`, `npm run format:check`, `npm run build`, `dotnet format --verify-no-changes`.
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
Implemented the polish in the frontend only; `web/src/api.ts`, the endpoints and every request/response shape are untouched. New `useNotices` store (ids, 8s lifetime, explicit dismiss, per-source clearing) plus `NoticeStack.vue` render each message as its own live region (`status` for a success, `alert` for a failure) with a dismiss control described by the message it clears; the form emits the created booking so the screen can announce it, and `useCancellation` pushes every outcome into the same store, which replaces the single feedback slot that let one overlapping cancel overwrite another (its unit tests were migrated from `feedback` to the notice list and a two-overlapping-cancels case was added). First load now renders a skeleton with a spinner and placeholder cards, a later refresh keeps the loaded day on screen with `aria-busy` and a "Refreshing" status, and per-row cancel/create controls swap in a spinner while in flight. `useBookings` exposes `hasLoaded` so the skeleton only covers the first load and `BookingForm` shows "Loading rooms…" instead of the old "No rooms available" flash. Rooms are laid out `grid-cols-1 md:grid-cols-2 xl:grid-cols-3` inside a `max-w-7xl` shell. All animation is behind `motion-safe:` with `motion-reduce:` counterparts. Form feedback (field errors, conflict, failure, inline success) now clears on the next user edit, and the day picker clears messages about the previous day. The inline form success lost its own `role="status"` because the screen's transient message is now the single announcement channel for it. Verification so far: `dotnet build` 0 warnings, `dotnet test` 152 passed, `npm run typecheck` clean, `npm test` 106 passed, `npm run format:check` clean, `npm run build` clean; built CSS carries `@media (prefers-reduced-motion:no-preference)` (animate-spin/pulse) and `@media (prefers-reduced-motion:reduce)` (animate-none/transition-none) plus `@media (width>=48rem)`/`(width>=80rem)` grid rules; live smoke on :5080 returned 200 for `/`, `/api/health`, `/assets/index.js`, `/assets/index.css`, and create/cancel round-tripped 201 then 204 with the listing empty afterwards.

Independent review round 1 (fresh general-purpose subagent): 5/5 ACs PASS, 0 blocking findings, 13 non-blocking observations. Acted on six of them: (1) a failed load now clears `hasLoaded`, so "Try again" shows the skeleton instead of an empty schedule marked busy — the same class of nit in the retry path; (2) `selectDay` drops the previous day's rows and marks the day unloaded before loading, so two days can never be on screen together and the skeleton (not a stale row set) covers a day change; (3) the BookingForm "Loading rooms…" placeholder is now gated on `rooms.length === 0 && state === 'loading'` so a day change cannot claim the rooms are loading; (4) dismiss controls are named by message kind ("Dismiss booking message"/"Dismiss cancellation message") on top of their per-message description; (5) the default message lifetime is pinned to 8000 ms in the store test rather than compared against the constant; (6) `useBookings` tests now assert `hasLoaded` directly and cover the retry and day-change paths, and `App` tests auto-unmount so each notice timer is disposed with its test. Suite is now 109 frontend tests; build, typecheck, biome, dotnet build/test/format and the built-CSS checks are green.

Independent review round 2 (fresh subagent, cap reached): 5/5 ACs PASS again, 0 blocking findings, and all six round-1 fixes CONFIRMED by mutation testing (removing the `selectDay` reset fails 2 tests, removing the `!hasLoaded` gate fails 1, changing the lifetime constant fails 1, collapsing the dismiss labels fails 1, removing `aria-describedby` fails 1, removing the focus handoff fails 1). It found two behaviours that survived mutation because they lacked a test, and one small regression, so the final tree also: (a) pins the failure-path `hasLoaded` reset with a test that loads, fails a refresh, then retries; (b) pins the form placeholder gate by asserting a day change never says "Loading rooms…"; (c) makes picking the day already on screen a no-op (no reload, no skeleton flash, no message clearing — covered in `useBookings.test.ts` and `App.test.ts`); (d) adds `bookingText.test.ts` for the shared booking phrasing including an offset instant normalised to UTC. Deliberately not changed after review: the per-message `role="status"`/`role="alert"` insertion pattern (the same pattern earlier tickets established and their tests assert; an always-mounted wrapper live region would announce twice), the coarse "clear all form feedback on the next edit" rule (that is the ticket's nit), and the unbounded message list (a cap would have to drop outcomes, which is what this ticket set out to stop). Final gates: `dotnet build` 0 warnings, `dotnet test` 152 passed, `dotnet format --verify-no-changes` clean, `npm run typecheck` clean, `npm test` 113 passed across 13 files, `npm run format:check` clean, `npm run build` clean; live smoke on :5080: `/` 200, `/api/health` `{"status":"ok"}`, `assets/index.js` 200 92,807 B, `assets/index.css` 200 18,709 B, create 201, delete 204, re-list `[]`.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Changed (frontend only, `web/src`):
- Responsive shell: `main` is `max-w-7xl` with `p-4 sm:p-6`; rooms render in `grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3`; booking rows and the day/form controls wrap and long names break instead of overflowing.
- Loading treatments: a first load, a retry after failure and a day change render a skeleton (`data-testid="schedule-loading"`, role=status, spinner + pulsing placeholder cards) that cannot be mistaken for the empty state or the error alert; a refresh of the day already loaded keeps the rows with `aria-busy` and a "Refreshing the schedule…" status; create and cancel controls swap in a spinner while their request is in flight. `useBookings` gained `hasLoaded` (the listing for the day on screen has arrived) and drops the previous day's rows on a day change, so two days are never mixed; a form `loading` prop replaces the old "No rooms available" flash with "Loading rooms…".
- Transient, accessible feedback: new `useNotices` store (per-message ids, explicit 8 s lifetime, dismiss, per-source clearing) + `NoticeStack.vue` where each message is its own live region (role=status for success, role=alert for failure) with a dismiss control named by message kind and described by its own text; dismissing moves focus to the screen instead of the document body. Create outcomes are announced by the screen (the form emits the created booking and keeps its inline text), cancel outcomes go into the same store, so two overlapping cancels both report instead of one overwriting the other.
- Nits closed: form feedback (field errors, conflict, failure, inline success) clears on the next edit; a day change clears messages about the previous day; picking the day already on screen is a no-op.
- Motion: every animation is `motion-safe:` with a `motion-reduce:` counterpart (spinner, skeleton pulse, transitioning controls).

Why: the ticket asks for polish on top of a stable, tested interaction, so no request/response shape, endpoint, status handling or backend file changed (`git diff` over `src`, `tests`, `web/src/api.ts`, package files and configs is empty).

Verification: `dotnet build Riva.slnx` 0 warnings; `dotnet test Riva.slnx` 152 passed; `dotnet format --verify-no-changes` clean; `npm run typecheck` clean; `npm test` 113 passed (13 files, up from 85); `npm run format:check` clean; `npm run build` clean. Built CSS carries `@media (prefers-reduced-motion:no-preference)` for `motion-safe:animate-spin`/`animate-pulse`, `@media (prefers-reduced-motion:reduce)` for `motion-reduce:animate-none`/`transition-none` (no unconditional animation utility), and `@media (width>=48rem)` / `(width>=80rem)` for `md:grid-cols-2` / `xl:grid-cols-3`. Live smoke on :5080 served `/`, `/api/health`, `assets/index.js` and `assets/index.css` with 200 and round-tripped create 201 → delete 204 → empty listing. Two independent reviews (5/5 ACs PASS, 0 blocking findings); the round-2 mutation checks confirmed every review fix is pinned by a test.

Risks/follow-ups: no browser automation exists in this repo, so the responsive claim rests on the rendered utility classes plus the built media queries rather than a screenshot at a viewport width; notices are unbounded (a cap would drop outcomes); on a load error the form select still says "No rooms available" because the rooms response is discarded with the failed listing.
<!-- SECTION:FINAL_SUMMARY:END -->

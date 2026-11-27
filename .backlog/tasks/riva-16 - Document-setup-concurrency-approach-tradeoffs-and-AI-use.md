---
id: RIVA-16
title: Document setup, concurrency approach, tradeoffs, and AI use
status: Done
assignee: []
created_date: '2026-11-26T23:44:00Z'
updated_date: '2026-11-27T16:43:00Z'
labels:
  - docs
milestone: m-3
dependencies:
  - RIVA-15
ordinal: 16000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
The submission is judged partly on its write-up: setup and test commands, sample data, why the concurrency mechanism works, and what would be improved. That reasoning cannot be recovered from the code alone.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 The README MUST document prerequisites, setup, run, and test commands that work from a clean clone.
- [x] #2 It MUST describe the seeded rooms as sample data and list every API endpoint with its success and failure status codes and error codes.
- [x] #3 It MUST document the OpenAPI document and Scalar reference URLs.
- [x] #4 It MUST explain the concurrency approach and why exactly one of two simultaneous requests succeeds.
- [x] #5 It MUST state the tradeoffs of the chosen approach, including each demo-only decision, with a note on how that decision would be handled in a scalable production environment.
- [x] #6 It MUST list the production improvements left out of scope, including room capacity and location metadata, admin management of rooms, and authenticated users.
- [x] #7 It MUST disclose which AI tools were used and for what.
<!-- AC:END -->

## Implementation Plan

<!-- SECTION:PLAN:BEGIN -->
1. Read the controllers, contracts, validation, DbContext, migration, fixture, concurrency tests and CI to collect the facts the README must state (endpoints, statuses, codes, concurrency mechanism, limits).
2. Verify every command and URL by running them: dotnet build/test, web install/typecheck/test/build, the documented `dotnet run` path, and a live curl pass over every endpoint, success and failure status and `code` value.
3. Rewrite README.md with the seven ACs as sections: prerequisites/setup/run/test, sample data + endpoint/code table, OpenAPI + Scalar URLs, concurrency approach and why exactly one wins, tradeoffs with the scalable-production analogue per demo-only decision, out-of-scope production work, AI disclosure (drafted but owner-owned).
4. Self-verify: build, tests, typecheck, frontend tests, format gates, npm run build, live smoke of / and /assets/index.js.
5. Fresh general-purpose subagent review scoped to factual accuracy; fix blocking factual errors and re-review (cap two rounds).
<!-- SECTION:PLAN:END -->

## Implementation Notes

<!-- SECTION:NOTES:BEGIN -->
README rewritten against AC1-AC7 and left UNCOMMITTED with the ticket In Progress, per the owner's override (steps 6 and 7 reserved for the owner).

What README.md now contains, in order: intro pointing at the concurrency and tradeoff sections; Prerequisites (.NET SDK 10 via global.json, Node 22 / Vite 8 + Vitest floors, no SQLite install, ~/.dotnet PATH note); Setup (npm install or npm ci, optional dotnet tool restore); Run (the documented `npm run build` then `dotnet run --project src/Riva.Api` path serving wwwroot, why the build is not optional, HMR loop on :5173, startup migrations creating src/Riva.Api/riva.db, ConnectionStrings__Bookings and Database__BusyTimeoutMilliseconds, a four-line curl smoke); Test (build/test/typecheck/Vitest counts, both format gates, per-class throwaway migrated SQLite fixture, CI step list); Sample data (three HasData rooms with ids, no seeded bookings); API (endpoint table with every success/failure status and code, request body, field rules, half-open interval rule, RFC 7807 body example, full code list including the code-less framework 400s and 415, soft-cancel semantics, schema CHECKs plus partial unique index); OpenAPI and Scalar URLs; Concurrency (seven numbered steps from SQLite's single writer through BEGIN IMMEDIATE, the blocked second request, its 409, order-independence, the unique-index backstop, atomic cancel, the 503 path, plus the test and live evidence); Tradeoffs (eleven-row table, each demo decision with its production analogue); Deliberately out of scope / what I would improve next; AI use (owner-owned); Layout and conventions.

Verified by running, on this tree: `dotnet build Riva.slnx` 0 warnings; `dotnet test Riva.slnx` 179 passed (bare `dotnet test` too); `dotnet format Riva.slnx --verify-no-changes --no-restore` clean; `cd web && npm run typecheck`, `npm test` 113 passed / 13 files, `npm run format:check`, `npm run build` clean; `npm ci` reinstalls from the lockfile; `npm run dev` serves :5173 and proxies /api. Live against `npm run build` plus `dotnet run --project src/Riva.Api` on :5080: `/`, `/api/health`, `/api/rooms`, `/api/bookings?date=`, `/assets/index.js`, `/assets/index.css`, `/openapi/v1.json` (exactly 4 paths) and `/scalar/v1` all 200; create 201 with `Location: /api/bookings/1`; adjacent 201; overlap 409 `booking_conflict` naming the stored booking; unknown room 404 `room_not_found`; end==start, cross-day and offset-less instants 400 `validation_failed`; missing date 400 without `code`; malformed and empty JSON 400 without `code`; text/plain 415 without `code`; DELETE 204, repeat 409 `already_cancelled`, unknown 404 `booking_not_found`; the cancelled slot re-booked 201; first run created `src/Riva.Api/riva.db` and logged "Applied 1 pending database migration(s)."; 5/5 live concurrent curl pairs gave one 201 and one 409 with one stored row; 503 `database_busy` with `Retry-After: 1` and nothing persisted was reproduced by holding `BEGIN IMMEDIATE` from sqlite3 while running with `Database__BusyTimeoutMilliseconds=0` and `Default Timeout=1`. All servers stopped and every created `riva.db*` removed.

Independent review, factual-accuracy scope only (owner's override), fresh `general-purpose` subagents with no author context. Round 1: 7/7 ACs PASS except AC7 marked UNVERIFIED because the tool/model names are a deliberate owner placeholder; 0 blocking findings; 6 non-blocking factual nits, all six fixed (added the 415 and the third code-less framework refusal, corrected the Node floor to Vite/Vitest engines, added favicon.svg to the build output, "in the tickets' notes" since RIVA-18/19 record no review, "each concurrency outcome" since RIVA-8 shows Serializable to ReadCommitted is not a meaningful mutation, and the missing Layout paths). Round 2 (fresh subagent, delta only): all 11 re-checked claims PASS, 0 blocking findings; its remaining nit (Node 23 is outside Vitest's range) was folded into the prerequisites line. Two-round cap not exceeded.

OWNER-OWNED passages to confirm or rewrite before this is final:

1. The entire "## AI use" section, including the `<!-- OWNER-OWNED: rewrite this section ... -->` comment and the `<owner to confirm: the harness and model(s) used ...>` placeholder. The tool/model names are not recoverable from the repo: all 31 commits are authored by jordanbrauer with no AI co-author trailer, and the .backlog notes record the agent workflow and review verdicts but no model names.
2. Whether to keep that section's closing paragraph ("Verification was not delegated to the prose ...").
3. First-person framing that is the owner's voice, not mine: the "The hard part of the task ..." intro, the heading "Deliberately out of scope / what I would improve next", and the "What the agents did / did not do" sentences.
4. The tradeoff table's framing of every choice as "deliberate", and the ordering of the out-of-scope list; both are judgement calls.
5. The length of the AI section (currently one background paragraph, the placeholder line, one scope paragraph and one verification sentence).

Deliberately not done: no acceptance criteria checked, no final summary, no status change, no commit. Working tree holds README.md and this ticket file only; `wwwroot` build output is gitignored.

Owner edited the AI-use section (Pi + deepseek-flash) and the first-person framing, then handed back for finalization. Orchestrator verification before closing: the README routes every workflow through a make target and those targets exist in the Makefile (setup, run, dev, test, check, format, format-check); the endpoint table and the error-code vocabulary match the source exactly (validation_failed, room_not_found, booking_not_found, booking_conflict, already_cancelled, database_busy — identical sets); the OpenAPI and Scalar URLs are documented and were served live in RIVA-20; the concurrency section matches BookingsController.cs:193 (BeginTransactionAsync(IsolationLevel.Serializable)) and DatabaseConfiguration.DefaultBusyTimeoutMilliseconds = 5_000; the tradeoff table carries eleven demo-only decisions each with a production analogue; the out-of-scope list names room capacity/location/admin and authenticated users; the disclosure names Pi and deepseek-flash. Formatting: prose wrapped at 80 columns with tables aligned.
<!-- SECTION:NOTES:END -->

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
Rewrote README.md as the submission document: prerequisites, a make-target task table, setup, run/dev, test, seeded sample data, the full API contract (endpoints, statuses, error codes, RFC 7807 body), OpenAPI/Scalar, a seven-step explanation of why exactly one of two simultaneous requests wins, an eleven-row tradeoff table with the production analogue for every demo-only decision, an out-of-scope list, the AI-use disclosure, and the repository layout. All reviewer commands are make targets. Verified against the tree: make targets exist and were exercised in RIVA-26 (setup, run, dev, test, check), the documented error codes are exactly the ones the controllers emit, the concurrency claims match BookingsController.cs and DatabaseConfiguration (5 s busy timeout), and the OpenAPI/Scalar URLs are the ones RIVA-20 serves.
<!-- SECTION:FINAL_SUMMARY:END -->
